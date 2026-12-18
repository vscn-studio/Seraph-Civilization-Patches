using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace SeraphCivilizationPatches;

public sealed class ScaffoldingCompatibilitySystem : ModSystem
{
    private ICoreClientAPI? client;

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

    public override void StartClientSide(ICoreClientAPI api)
    {
        if (client != null || !api.ModLoader.IsModEnabled("scaffolding")
            || api.ModLoader.GetMod("scaffolding")?.Info.Version != "1.4.1") return;

        client = api;
        api.Event.BlockTexturesLoaded += KeepScaffoldingLoaded;
        api.Event.ReloadShapes += KeepScaffoldingLoaded;
    }

    private void KeepScaffoldingLoaded()
    {
        // In Optimize RAM mode the game reloads a base shape on demand but reads
        // overlays directly, even after unloading their elements. All 16 variants
        // share this frame, deck and base. ReloadShapes replaces the cache.
        if (client == null) return;
        foreach (string part in new[] { "plain", "top3", "bot" })
            client.TesselatorManager.GetCachedShape(new AssetLocation($"scaffolding:block/scaffolding/{part}"))?.KeepLoaded();
    }

    public override void Dispose()
    {
        if (client != null)
        {
            client.Event.BlockTexturesLoaded -= KeepScaffoldingLoaded;
            client.Event.ReloadShapes -= KeepScaffoldingLoaded;
            client = null;
        }
        base.Dispose();
    }
}
