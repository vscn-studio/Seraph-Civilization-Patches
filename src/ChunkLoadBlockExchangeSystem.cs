using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace SeraphCivilizationPatches;

public sealed class ChunkLoadBlockExchangeSystem : ModSystem, IDisposable
{
    private const string HarmonyId = "vsscpmod.chunk-load-exchange";
    private Harmony? harmony;

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

    public override void StartServerSide(ICoreServerAPI api)
    {
        if (harmony != null) return;
        try
        {
            const string typeName = "Vintagestory.Common.BlockAccessorMapChunkLoading";
            var type = AccessTools.TypeByName(typeName) ?? throw new TypeLoadException(typeName);
            var commit = AccessTools.DeclaredMethod(type, "FastCommit", Type.EmptyTypes)
                ?? throw new MissingMethodException(typeName, "FastCommit");
            var setter = AccessTools.PropertySetter(typeof(BlockEntity), nameof(BlockEntity.Block));
            if (PatchProcessor.GetOriginalInstructions(commit).Any(i => i.Calls(setter))) return;

            harmony = new Harmony(HarmonyId);
            harmony.Patch(commit, transpiler: new HarmonyMethod(typeof(ChunkLoadBlockExchangeSystem), nameof(SyncExchanges)));
            api.Logger.Notification("[vsscpmod] Chunk loading keeps block entities in sync with snow cover changes.");
        }
        catch (Exception ex)
        {
            Uninstall();
            api.Logger.Warning("[vsscpmod] Chunk load exchange fix unavailable. {0}", ex.GetBaseException().Message);
        }
    }

    private static IEnumerable<CodeInstruction> SyncExchanges(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var code = instructions.ToList();
        var locals = original.GetMethodBody()!.LocalVariables;
        int chunk = locals.Single(l => l.LocalType == typeof(IWorldChunk)).LocalIndex;
        int entry = locals.Single(l => l.LocalType == typeof(KeyValuePair<BlockPos, BlockUpdate>)).LocalIndex;

        // The solid write and the following lookup must use the same ID, before fluid processing.
        var write = AccessTools.PropertySetter(typeof(IChunkBlocks), "Item");
        var lookup = AccessTools.PropertyGetter(typeof(IList<Block>), "Item");
        int store = code.FindIndex(i => i.Calls(write));
        int read = code.FindIndex(store + 1, i => i.Calls(lookup));
        if (store <= 0 || read <= store || code.Count(i => i.Calls(write)) != 1 ||
            !code[store - 1].IsLdloc() || !code[read - 1].IsLdloc() ||
            code[store - 1].LocalIndex() != code[read - 1].LocalIndex())
            throw new InvalidOperationException("Unexpected solid block write in FastCommit.");

        code.InsertRange(read + 1, [
            new CodeInstruction(OpCodes.Dup),
            CodeInstruction.LoadLocal(chunk),
            CodeInstruction.LoadLocal(entry),
            CodeInstruction.Call(typeof(ChunkLoadBlockExchangeSystem), nameof(SyncEntity))
        ]);
        return code;
    }

    // Match 1.23.0-pre.4. The chunk is still loading, so avoid OnExchanged and its live-world notifications.
    private static void SyncEntity(Block block, IWorldChunk chunk, KeyValuePair<BlockPos, BlockUpdate> entry)
    {
        if (entry.Value.ExchangeOnly && chunk.GetLocalBlockEntityAtBlockPos(entry.Key) is { } entity)
            entity.Block = block;
    }

    private void Uninstall()
    {
        harmony?.UnpatchAll(HarmonyId);
        harmony = null;
    }

    public override void Dispose()
    {
        Uninstall();
        base.Dispose();
    }
}
