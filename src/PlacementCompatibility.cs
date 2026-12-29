using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed class PlacementCompatibility : IDisposable
{
    private static readonly Harmony harmony = new("vsscpmod.placement");
    private static readonly HashSet<PlacementCompatibility> owners = [];

    internal static PlacementCompatibility Install()
    {
        if (owners.Count == 0)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockGroundStorage), nameof(BlockGroundStorage.CreateStorage)),
                prefix: new(typeof(PlacementCompatibility), nameof(BeforePile)),
                postfix: new(typeof(PlacementCompatibility), nameof(AfterPile)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockEntityGroundStorage), nameof(BlockEntityGroundStorage.TryPutItem)),
                transpiler: new(typeof(PlacementCompatibility), nameof(CheckStackTransfer)));
        }
        var owner = new PlacementCompatibility();
        owners.Add(owner);
        return owner;
    }

    public void Dispose()
    {
        if (owners.Remove(this) && owners.Count == 0) harmony.UnpatchAll(harmony.Id);
    }

    private sealed record Target(BlockPos Pos, int Previous);
    private static bool BeforePile(BlockGroundStorage __instance, IWorldAccessor world, BlockSelection blockSel,
        IPlayer player, out Target? __state)
    {
        __state = null;
        if (__instance.Code is not { Domain: "game", Path: "groundstorage" }) return true;
        var pos = blockSel.Face == null ? blockSel.Position.Copy() : blockSel.Position.AddCopy(blockSel.Face);
        var blocks = world.BlockAccessor;
        if (pos.Y < 0 || pos.Y >= blocks.MapSizeY) return false;
        var previous = blocks.GetBlock(pos);
        if (player.InventoryManager.ActiveHotbarSlot.Itemstack?.Collectible
                .GetBehavior<CollectibleBehaviorGroundStorable>()?.StorageProps == null ||
            !player.Entity.Controls.ShiftKey || previous.Id == __instance.Id || blocks.GetBlockEntity(pos) != null ||
            previous.Replaceable < 6000 && !previous.IsReplacableBy(__instance))
        {
            Resync(world, player, pos);
            return false;
        }
        __state = new(pos, previous.Id);
        return true;
    }

    private static void AfterPile(BlockGroundStorage __instance, IWorldAccessor world, IPlayer player,
        Target? __state, ref bool __result)
    {
        if (__state == null) return;
        var blocks = world.BlockAccessor;
        var pos = __state.Pos;
        if (__result)
        {
            var entity = blocks.GetBlockEntity(pos);
            if (entity is BlockEntityGroundStorage pile)
            {
                // Stacking and Messy12 only transfer on the server. The client's
                // temporary empty inventory is expected until the first sync.
                if (!pile.Inventory.Empty)
                {
                    if (world.Side == EnumAppSide.Server) pile.MarkDirty(true);
                    return;
                }
                if (world.Side == EnumAppSide.Client && pile.clientsideFirstPlacement &&
                    pile.StorageProps?.Layout is EnumGroundStorageLayout.Stacking or EnumGroundStorageLayout.Messy12) return;
            }
            __result = false;
            int current = blocks.GetBlock(pos).Id;
            if ((current == __instance.Id && entity is null or BlockEntityGroundStorage) ||
                (current == 0 && entity == null && __state.Previous != 0))
            {
                blocks.SetBlock(__state.Previous, pos);
                blocks.TriggerNeighbourBlockUpdate(pos);
            }
        }
        Resync(world, player, pos);
    }

    private static void Resync(IWorldAccessor world, IPlayer player, BlockPos pos)
    {
        if (world.Side != EnumAppSide.Server) return;
        player.InventoryManager.ActiveHotbarSlot.MarkDirty();
        world.BlockAccessor.MarkBlockDirty(pos);
    }

    // TryPutItem dereferences the empty destination in its audit log on a rejected transfer.
    private static IEnumerable<CodeInstruction> CheckStackTransfer(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var transfer = AccessTools.Method(typeof(ItemSlot), nameof(ItemSlot.TryPutInto),
            [typeof(IWorldAccessor), typeof(ItemSlot), typeof(int)]);
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (!instruction.Calls(transfer)) continue;
            var moved = generator.DefineLabel();
            yield return new(OpCodes.Dup);
            yield return new(OpCodes.Ldc_I4_0);
            yield return new(OpCodes.Bgt, moved);
            yield return new(OpCodes.Pop);
            yield return new(OpCodes.Ldc_I4_0);
            yield return new(OpCodes.Ret);
            yield return new CodeInstruction(OpCodes.Nop).WithLabels(moved);
        }
    }
}
