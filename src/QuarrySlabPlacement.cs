using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

/// <summary>Keep Stone Quarry's rock selection, reinforcement checks and slab serializer.
/// Delay removal of the selected rocks until the complete slab has a place to stand.</summary>
internal sealed class QuarrySlabPlacement(IWorldAccessor world, IServerPlayer player)
{
    private const string HarmonyId = "vsscpmod.quarry-placement";
    private static readonly Harmony harmony = new(HarmonyId);
    [ThreadStatic] private static QuarrySlabPlacement? current;
    private readonly Dictionary<BlockPos, int> rocks = [];
    private static readonly Cuboidf[] cellBox = [new(0, 0, 0, 1, 1, 1)];

    internal static void Install(ICoreServerAPI api)
    {
        try
        {
            var plug = AccessTools.TypeByName("StoneQuarry.BEPlugAndFeather");
            var finish = AccessTools.Method(plug, "BreakAll", [typeof(IWorldAccessor), typeof(IServerPlayer)]);
            var collect = AccessTools.GetDeclaredMethods(plug).Single(m => m.Name.Contains("GetRocksInside"));
            harmony.Patch(collect, transpiler: Hook(nameof(DeferRemoval)));
            harmony.Patch(finish, prefix: Hook(nameof(Begin)), transpiler: Hook(nameof(ReplaceDrop)),
                finalizer: Hook(nameof(End)));
        }
        catch (Exception e)
        {
            Uninstall();
            api.Logger.Warning("[vsscpmod] Cannot patch Stone Quarry slab placement: {0}", e.GetBaseException().Message);
        }
    }

    internal static void Uninstall() => harmony.UnpatchAll(HarmonyId);
    private static HarmonyMethod Hook(string name) => new(typeof(QuarrySlabPlacement), name);

    private static void Begin(IWorldAccessor __0, IServerPlayer __1, out QuarrySlabPlacement? __state)
    {
        __state = current;
        current = new(__0, __1);
    }

    private static void End(QuarrySlabPlacement? __state) => current = __state;

    // Replace only the two writes in BreakAll's local rock collector. No global
    // SetBlock or item spawn hooks, including on the separate plug drops.
    private static IEnumerable<CodeInstruction> DeferRemoval(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        Replace(code, AccessTools.Method(typeof(IBlockAccessor), nameof(IBlockAccessor.SetBlock),
            [typeof(int), typeof(BlockPos)]), nameof(RecordRock));
        Replace(code, AccessTools.Method(typeof(IBlockAccessor), nameof(IBlockAccessor.TriggerNeighbourBlockUpdate)),
            nameof(DeferUpdate));
        return code;
    }

    private static IEnumerable<CodeInstruction> ReplaceDrop(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        Replace(code, AccessTools.Method(typeof(IWorldAccessor), nameof(IWorldAccessor.SpawnItemEntity),
            [typeof(ItemStack), typeof(Vec3d), typeof(Vec3d)]), nameof(PlaceSlab));
        Replace(code, AccessTools.Method(typeof(IBlockAccessor), nameof(IBlockAccessor.BreakBlock)), nameof(FinishPlug));
        return code;
    }

    private static void Replace(List<CodeInstruction> code, MethodInfo original, string replacement)
    {
        var call = code.Single(i => i.Calls(original));
        call.opcode = OpCodes.Call;
        call.operand = AccessTools.Method(typeof(QuarrySlabPlacement), replacement);
    }

    private static void RecordRock(IBlockAccessor blocks, int id, BlockPos pos)
    {
        if (current == null || id != 0) blocks.SetBlock(id, pos);
        else current.rocks[pos.Copy()] = blocks.GetBlock(pos).Id;
    }

    private static void DeferUpdate(IBlockAccessor blocks, BlockPos pos)
    {
        if (current == null || !current.rocks.ContainsKey(pos)) blocks.TriggerNeighbourBlockUpdate(pos);
    }

    private static Entity? PlaceSlab(IWorldAccessor world, ItemStack stack, Vec3d center, Vec3d velocity)
    {
        if (current == null || !QuarryShipCargoBehavior.IsSlab(stack))
            return world.SpawnItemEntity(stack, center, velocity);
        current.TryPlace(stack, center);
        return null;
    }

    private static void FinishPlug(IBlockAccessor blocks, BlockPos pos, IPlayer player, float multiplier)
    {
        // An unfinished cut can be retried by striking the plug again.
        if (current is { rocks.Count: > 0 })
            QuarryCarryOnCompatibilitySystem.Error((IServerPlayer)player, "quarry-slab-no-space");
        else blocks.BreakBlock(pos, player, multiplier);
    }

    private void TryPlace(ItemStack stack, Vec3d center)
    {
        if (rocks.Count == 0) return;
        var blocks = world.BlockAccessor;
        var slab = stack.Block;
        var pos = Candidates(center).FirstOrDefault(p => Fits(slab, p));
        if (pos == null || rocks.Any(pair => blocks.GetBlock(pair.Key).Id != pair.Value)) return;

        var selection = new BlockSelection { Position = pos, Face = BlockFacing.UP, HitPosition = new(.5, 0, .5) };
        foreach (var rock in rocks.Keys) blocks.SetBlock(0, rock);
        // Use the exact orientation checked above. BlockStoneSlab.DoPlaceBlock
        // restores both the inventory and the render preset from the original stack.
        if (!slab.DoPlaceBlock(world, player, selection, stack))
        {
            foreach (var rock in rocks) blocks.SetBlock(rock.Value, rock.Key);
            return;
        }
        blocks.GetBlockEntity(pos)?.MarkDirty(true);
        foreach (var rock in rocks.Keys) blocks.TriggerNeighbourBlockUpdate(rock);
        rocks.Clear();
    }

    private IEnumerable<BlockPos> Candidates(Vec3d center)
    {
        // Prefer the cut itself, then nearby ground for thin or uneven cuts.
        var floor = rocks.Keys.Min(p => p.Y);
        var origin = new BlockPos((int)Math.Floor(center.X), floor, (int)Math.Floor(center.Z), rocks.Keys.First().dimension);
        foreach (var p in rocks.Keys.OrderBy(p => p.HorDistanceSqTo(origin.X, origin.Z))) yield return p;
        for (int radius = 0; radius <= 4; radius++)
        for (int x = -radius; x <= radius; x++)
        for (int z = -radius; z <= radius; z++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(z)) != radius) continue;
            for (int y = -2; y <= 3; y++)
            {
                var pos = origin.AddCopy(x, y, z);
                if (!rocks.ContainsKey(pos)) yield return pos;
            }
        }
    }

    internal static List<BlockPos> Cells(Block block, BlockPos controller)
    {
        var cells = new List<BlockPos>();
        if (block.GetBehavior<BlockBehaviorMultiblock>() is { } multi)
            multi.IterateOverEach(controller, pos => { cells.Add(pos.Copy()); return true; });
        else cells.Add(controller.Copy());
        return cells;
    }

    internal static bool HasSupport(IBlockAccessor blocks, BlockPos below)
        => blocks.GetBlock(below).GetCollisionBoxes(blocks, below)
            ?.Any(box => box.Y2 >= .999f && box.X1 <= .5f && box.X2 >= .5f && box.Z1 <= .5f && box.Z2 >= .5f) == true;

    private bool Fits(Block slab, BlockPos pos)
    {
        var blocks = world.BlockAccessor;
        foreach (var cell in Cells(slab, pos))
        {
            if (blocks.GetChunkAtBlockPos(cell) == null
                || (!rocks.ContainsKey(cell) && blocks.GetBlock(cell).Id != 0)) return false;
            if (cell.Y == pos.Y)
            {
                var below = cell.DownCopy();
                if (rocks.ContainsKey(below) || blocks.GetChunkAtBlockPos(below) == null
                    || !HasSupport(blocks, below)) return false;
            }
            if (world.Claims.TestAccess(player, cell, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted
                || world.GetIntersectingEntities(cell, cellBox, e => e.IsInteractable).Length != 0) return false;
        }
        return true;
    }
}
