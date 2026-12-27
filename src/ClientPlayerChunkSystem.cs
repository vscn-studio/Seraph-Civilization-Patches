using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace SeraphCivilizationPatches;

public sealed class ClientPlayerChunkSystem : ModSystem, IDisposable
{
    private const string HarmonyId = "vsscpmod.client-player-chunks";
    private Harmony? harmony;

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

    public override void StartClientSide(ICoreClientAPI api)
    {
        if (harmony != null) return;
        try
        {
            var entities = AccessTools.TypeByName("Vintagestory.Client.NoObf.ClientSystemEntities");
            var unload = AccessTools.TypeByName("Vintagestory.Client.NoObf.SystemUnloadChunks");
            var chunk = AccessTools.TypeByName("Vintagestory.Client.NoObf.ClientChunk");
            if (entities == null || unload == null || chunk == null) throw new TypeLoadException("Client chunk systems");
            var spawnMethod = AccessTools.DeclaredMethod(entities, "OnEntitySpawnOrLoaded", [typeof(Entity), typeof(bool)])
                ?? throw new MissingMethodException(entities.FullName, "OnEntitySpawnOrLoaded");
            var unloadMethod = AccessTools.DeclaredMethod(unload, "UnloadChunk", [chunk])
                ?? throw new MissingMethodException(unload.FullName, "UnloadChunk");
            harmony = new Harmony(HarmonyId);
            harmony.Patch(spawnMethod,
                prefix: new HarmonyMethod(typeof(ClientPlayerChunkSystem), nameof(RememberChunk)),
                postfix: new HarmonyMethod(typeof(ClientPlayerChunkSystem), nameof(RestoreChunk)));
            harmony.Patch(unloadMethod, prefix: new HarmonyMethod(typeof(ClientPlayerChunkSystem), nameof(PruneStalePlayers)));
            api.Logger.Notification("[vsscpmod] Client player chunk tracking enabled.");
        }
        catch (Exception ex)
        {
            Uninstall();
            api.Logger.Warning("[vsscpmod] Client player chunk tracking unavailable. {0}", ex.GetBaseException().Message);
        }
    }

    private static void RememberChunk(Entity __0, out long __state) => __state = __0.InChunkIndex3d;

    // entityFromPacket may already have added the player. A zero index makes the next
    // UpdateEntityChunk remove from chunk 0 instead of the one the player just left.
    private static void RestoreChunk(Entity __0, long __state)
    {
        if (__state == 0 || __0 is not EntityPlayer { InChunkIndex3d: 0 } player) return;
        if (Contains(player.World.BlockAccessor.GetChunk(__state), player))
            player.InChunkIndex3d = __state;
    }

    private static bool Contains(IWorldChunk? chunk, EntityPlayer player) =>
        chunk is { EntitiesCount: > 0 } && Array.IndexOf(chunk.Entities, player, 0, chunk.EntitiesCount) >= 0;

    // UnloadChunk removes the renderer and loaded entity by ID. A leftover entry can
    // therefore also despawn a replacement player that re-entered with the same ID.
    private static void PruneStalePlayers(IWorldChunk __0, IClientWorldAccessor ___game)
    {
        for (int i = __0.EntitiesCount - 1; i >= 0; i--)
        {
            if (__0.Entities[i] is not EntityPlayer player) continue;
            var live = ___game.GetEntityById(player.EntityId);
            if (live is not EntityPlayer) continue;
            if (ReferenceEquals(live, player))
            {
                var owner = ___game.BlockAccessor.GetChunk(player.InChunkIndex3d);
                if (ReferenceEquals(owner, __0) || !Contains(owner, player)) continue;
            }
            __0.RemoveEntity(player.EntityId);
        }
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
