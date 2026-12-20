using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace SeraphCivilizationPatches;

internal sealed class CatchLivestockCompatibility(EnumAppSide side) : IDisposable
{
    private readonly Harmony harmony = new("vsscpmod.catch-livestock." + side);
    private static FieldInfo? entityId;

    public static CatchLivestockCompatibility? TryCreate(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled("catchlivestock") || !api.ModLoader.IsModEnabled("equusferus")) return null;
        var patch = new CatchLivestockCompatibility(api.Side);
        try
        {
            if (api.Side == EnumAppSide.Client)
            {
                patch.harmony.Patch(AccessTools.Method("CatchLivestock.MouseHandler:OnMouseDown"),
                    prefix: new HarmonyMethod(typeof(CatchLivestockCompatibility), nameof(MouseDown)));
                patch.harmony.Patch(AccessTools.Method("CatchLivestock.InputHandler:OnCatchHotkey"),
                    prefix: new HarmonyMethod(typeof(CatchLivestockCompatibility), nameof(Hotkey)));
            }
            else
            {
                var request = AccessTools.Method("CatchLivestock.Network:OnCatchRequest");
                entityId = request?.GetParameters().ElementAtOrDefault(1)?.ParameterType.GetField("EntityId");
                if (entityId?.FieldType != typeof(long)) throw new MissingFieldException("CatchLivestockRequestPacket.EntityId");
                patch.harmony.Patch(request, prefix: new HarmonyMethod(typeof(CatchLivestockCompatibility), nameof(Request)));
            }
            return patch;
        }
        catch (Exception ex)
        {
            patch.Dispose();
            api.Logger.Warning("[vsscpmod] Catch Livestock / Equus compatibility unavailable: {0}", ex.GetBaseException().Message);
            return null;
        }
    }

    private static bool AdultHorse(Entity? target) =>
        target?.Code is { Domain: "equusferus", Path: var path } &&
        (path.StartsWith("horse-adult-", StringComparison.Ordinal) ||
         path.StartsWith("wildhorse-adult-", StringComparison.Ordinal) ||
         path.StartsWith("unhandledhorse-adult-", StringComparison.Ordinal));

    // Let the game dispatch the original click to Jaunt without changing any prior Handled state.
    private static bool MouseDown(MouseEvent __0, ICoreClientAPI ___capi) =>
        __0.Button != EnumMouseButton.Right || !AdultHorse(___capi?.World?.Player?.CurrentEntitySelection?.Entity);

    private static bool Hotkey(ICoreClientAPI ___capi, ref bool __result)
    {
        if (!AdultHorse(___capi?.World?.Player?.CurrentEntitySelection?.Entity)) return true;
        __result = false;
        return false;
    }

    private static bool Request(IServerPlayer __0, object? __1) =>
        __1 == null || entityId?.GetValue(__1) is not long id || !AdultHorse(__0?.Entity?.World?.GetEntityById(id));

    public void Dispose()
    {
        harmony.UnpatchAll(harmony.Id);
        if (side == EnumAppSide.Server) entityId = null;
    }
}
