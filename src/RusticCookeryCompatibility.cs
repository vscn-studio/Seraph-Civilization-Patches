using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed class RusticCookeryCompatibility : IDisposable
{
    private const string HarmonyId = "vsscpmod.rustic-cooking-top";
    private static readonly Harmony Harmony = new(HarmonyId);
    private static readonly object Sync = new();
    private static Type? cookingTop;
    private static Type? braising;
    private static int owners;
    private bool disposed;

    public static RusticCookeryCompatibility? TryCreate(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled("rusticcookery") || !api.ModLoader.IsModEnabled("stonebakeoven")) return null;
        lock (Sync)
        {
            if (owners == 0)
            {
                try
                {
                    cookingTop = AccessTools.TypeByName("StoneBakeOven.BlockEntityOvenCookingTop")
                        ?? throw new TypeLoadException("StoneBakeOven.BlockEntityOvenCookingTop");
                    braising = AccessTools.TypeByName("RusticCookery.BlockBehaviorBraising")
                        ?? throw new TypeLoadException("RusticCookery.BlockBehaviorBraising");
                    var adapt = new HarmonyMethod(typeof(RusticCookeryCompatibility), nameof(AdaptFirepitAccess));
                    Harmony.Patch(AccessTools.DeclaredMethod(braising, nameof(BlockBehavior.OnBlockInteractStart)), transpiler: adapt);
                    Harmony.Patch(AccessTools.DeclaredMethod(braising, nameof(BlockBehavior.GetPlacedBlockInteractionHelp)), transpiler: adapt);
                    Harmony.Patch(AccessTools.Method("RusticCookery.BEBehaviorBraisingSound:OnClientTick"), transpiler: adapt);
                    Harmony.Patch(AccessTools.Method("StoneBakeOven.BlockOvenCookingTop:OnBlockInteractStart"),
                        prefix: new HarmonyMethod(typeof(RusticCookeryCompatibility), nameof(Interact)));
                }
                catch (Exception ex)
                {
                    Harmony.UnpatchAll(HarmonyId);
                    api.Logger.Warning("[vsscpmod] Rustic Cookery / Stone Bake Oven compatibility unavailable: {0}", ex.GetBaseException().Message);
                    return null;
                }
            }
            owners++;
            return new RusticCookeryCompatibility();
        }
    }

    // Both stations have an InventorySmelting with input 1 and output 2.
    // Retarget just the station access in the upstream interaction, hints and client sound/mesh tick.
    private static IEnumerable<CodeInstruction> AdaptFirepitAccess(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator, MethodBase original)
    {
        var locals = original.GetMethodBody()!.LocalVariables.Where(l => l.LocalType == typeof(BlockEntityFirepit))
            .ToDictionary(l => l.LocalIndex, _ => generator.DeclareLocal(typeof(BlockEntityContainer)));
        foreach (var code in instructions)
        {
            if ((code.IsLdloc() || code.IsStloc()) && locals.TryGetValue(code.LocalIndex(), out var slot))
            {
                code.opcode = code.IsLdloc() ? OpCodes.Ldloc : OpCodes.Stloc;
                code.operand = slot;
            }
            else
            {
                string? replacement = null;
                if (code.opcode == OpCodes.Isinst && Equals(code.operand, typeof(BlockEntityFirepit)))
                    replacement = nameof(Station);
                else if (code.operand is MethodInfo method && method.DeclaringType == typeof(BlockEntityFirepit))
                    replacement = method.Name switch
                    {
                        "get_inputSlot" => nameof(Input),
                        "get_outputSlot" => nameof(Output),
                        "get_inputStack" => nameof(InputStack),
                        _ => throw new NotSupportedException(method.ToString())
                    };
                else if (code.operand is MethodInfo changed && changed.DeclaringType == braising && changed.Name == "Changed")
                    replacement = nameof(Changed);
                if (replacement != null)
                {
                    code.opcode = OpCodes.Call;
                    code.operand = AccessTools.DeclaredMethod(typeof(RusticCookeryCompatibility), replacement);
                }
            }
            yield return code;
        }
    }

    private static BlockEntityContainer? Station(BlockEntity? entity) =>
        entity is BlockEntityFirepit || cookingTop!.IsInstanceOfType(entity) ? (BlockEntityContainer?)entity : null;
    private static ItemSlot Input(BlockEntityContainer station) => station.Inventory[1];
    private static ItemSlot Output(BlockEntityContainer station) => station.Inventory[2];
    private static ItemStack? InputStack(BlockEntityContainer station) => Input(station).Itemstack;

    private static void Changed(ItemSlot hand, ItemSlot input, BlockEntityContainer station)
    {
        hand.MarkDirty();
        input.MarkDirty();
        station.MarkDirty(true);
    }

    // The oven overrides OnBlockInteractStart without dispatching its block behaviors.
    private static bool Interact(Block __instance, IWorldAccessor world, IPlayer byPlayer, BlockSelection bs, ref bool __result)
    {
        var behavior = __instance.GetBehavior(braising!, false);
        if (behavior == null) return true;
        if (!world.Claims.TryAccess(byPlayer, bs.Position, EnumBlockAccessFlags.Use))
        {
            __result = false;
            return false;
        }
        var handling = EnumHandling.PassThrough;
        bool result = behavior.OnBlockInteractStart(world, byPlayer, bs, ref handling);
        if (handling == EnumHandling.PassThrough) return true;
        __result = result;
        return false;
    }

    public void Dispose()
    {
        lock (Sync)
        {
            if (disposed) return;
            disposed = true;
            if (--owners != 0) return;
            Harmony.UnpatchAll(HarmonyId);
            braising = cookingTop = null;
        }
    }
}

public sealed class CookingTopDishMesh(BlockEntity blockEntity) : BlockEntityBehavior(blockEntity)
{
    public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tessThreadTesselator)
    {
        var stack = ((BlockEntityContainer)Blockentity).Inventory[1].Itemstack;
        if (stack?.Collectible.Code.Domain == "rusticcookery" && stack.Collectible is IInFirepitMeshSupplier supplier)
        {
            var model = EnumFirepitModel.Normal;
            var mesh = supplier.GetMeshWhenInFirepit(stack, Api.World, Pos, ref model);
            // The supplied dish sits at 5/16 on a firepit. The stone cooktop floor is at 10/16.
            if (mesh != null) mesher.AddMeshData(mesh.Translate(0, 5f / 16, 0));
        }
        return false;
    }
}
