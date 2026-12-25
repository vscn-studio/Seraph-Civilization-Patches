using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace SeraphCivilizationPatches;

/// <summary>Commercially 0.1.1 assumes a textured block has been rendered before leaving the world.</summary>
public sealed class CommerciallyMeshCacheSystem : ModSystem
{
    private ICoreClientAPI? client;

    // VS 1.22 disposes systems in ascending order. Commercially runs at 1.01.
    public override double ExecuteOrder() => 1.0;
    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

    public override void StartClientSide(ICoreClientAPI api)
    {
        if (api.ModLoader.IsModEnabled("commercially") && api.ModLoader.GetMod("commercially")?.Info.Version == "0.1.1")
            client = api;
    }

    public override void Dispose()
    {
        if (client == null) return;
        // Supply only a missing dictionary. Commercially still releases the meshes and removes the key.
        ObjectCacheUtil.GetOrCreate(client, "textureSwappableMeshes", static () => new Dictionary<string, MeshData>());
        client = null;
    }
}
