using System.Runtime.CompilerServices;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.Client.NoObf;
using Vintagestory.Common;
using Vintagestory.GameContent;

internal static class PlayerChunkChecks
{
    private sealed class Renderer(Entity entity, ICoreClientAPI api) : EntityRenderer(entity, api)
    {
        public bool Disposed;
        public override void Dispose() => Disposed = true;
    }

    private sealed class RemotePlayer : EntityPlayer
    {
        public bool TagRemoved;

        public RemotePlayer(ClientMain game)
        {
            World = game;
            EntityId = 42;
            Alive = true;
            Properties = new EntityProperties { Client = new EntityClientProperties([], null) { RendererName = "probe" } };
            var events = Proxy.Create<IClientEventAPI>((m, _) =>
            {
                if (m.Name == "UnregisterRenderer") TagRemoved = true;
                return null;
            });
            var api = Proxy.Create<ICoreClientAPI>((m, _) => m.Name == "get_Event" ? events : null);
            var tag = new EntityBehaviorNameTag(this);
            AccessTools.Field(typeof(EntityBehaviorNameTag), "capi").SetValue(tag, api);
            Properties.Client.Behaviors.Add(tag);
        }
    }

    private static T Shell<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
    }

    public static void Run()
    {
        var previous = ClientMain.ClassRegistry;
        try
        {
            ClientMain.ClassRegistry = new ClassRegistry();
            ClientMain.ClassRegistry.RegisterEntityRendererType("probe", typeof(Renderer));
            CrossBoundary(false);
            var logger = Proxy.Create<ILogger>((m, args) =>
            {
                if (m.Name == "Warning") throw new Exception(string.Format((string)args![0]!, (object[])args[1]!));
                return null;
            });
            var api = Proxy.Create<ICoreClientAPI>((m, _) => m.Name == "get_Logger" ? logger : null);
            using (var patch = new ClientPlayerChunkSystem())
            {
                Check(patch.ShouldLoad(EnumAppSide.Client) && !patch.ShouldLoad(EnumAppSide.Server), "player chunk fix is client only");
                patch.StartClientSide(api);
                CrossBoundary(true);
                CrossBoundary(true, false);
            }
            CrossBoundary(false);
        }
        finally { ClientMain.ClassRegistry = previous; }
    }

    // Use the game's spawn, periodic chunk update and unload code without a window or GPU.
    private static void CrossBoundary(bool patched, bool registered = true)
    {
        var game = Shell<ClientMain>();
        game.LoadedEntities = [];
        game.PlayersByUid = [];
        game.player = Shell<ClientPlayer>();
        var data = ClientWorldPlayerData.CreateNew();
        data.EntityPlayer = new EntityPlayer { EntityId = 1 };
        AccessTools.Field(typeof(ClientPlayer), "worlddata").SetValue(game.player, data);
        var renderers = new Dictionary<long, EntityRenderer>();
        AccessTools.Field(typeof(ClientMain), "EntityRenderers").SetValue(game, renderers);
        var map = game.WorldMap = Shell<ClientWorldMap>();
        map.index3dMulX = map.index3dMulZ = 1024;
        map.RelaxedBlockAccess = new BlockAccessorRelaxed(map, game, false, false);
        var chunks = new Dictionary<long, ClientChunk>();
        AccessTools.Field(typeof(ClientWorldMap), "chunks").SetValue(map, chunks);
        AccessTools.Field(typeof(ClientWorldMap), "chunksLock").SetValue(map, new object());
        var system = Shell<ClientSystemEntities>();
        var unload = Shell<SystemUnloadChunks>();
        var field = AccessTools.Field(typeof(ClientSystem), "game");
        field.SetValue(system, game);
        field.SetValue(unload, game);
        void Unload(ClientChunk chunk) => AccessTools.Method(typeof(SystemUnloadChunks), "UnloadChunk").Invoke(unload, [chunk]);

        var player = new RemotePlayer(game);
        game.LoadedEntities.Add(player.EntityId, player);
        player.Pos.SetPos(63, 140, 100);
        var first = player.InChunkIndex3d = map.ChunkIndex3D(player.Pos);
        var old = chunks[first] = (ClientChunk)Activator.CreateInstance(typeof(ClientChunk), true)!;
        // entityFromPacket adds the player only when the first chunk is available.
        if (registered) old.AddEntity(player);
        AccessTools.Method(typeof(ClientSystemEntities), "OnEntitySpawnOrLoaded").Invoke(system, [player, registered]);
        var renderer = (Renderer)renderers[player.EntityId];
        if (patched)
            Check(player.InChunkIndex3d == (registered ? first : 0), "only an existing chunk membership is restored");
        player.Pos.X++;
        var second = map.ChunkIndex3D(player.Pos);
        var current = chunks[second] = (ClientChunk)Activator.CreateInstance(typeof(ClientChunk), true)!;
        AccessTools.Method(typeof(ClientSystemEntities), "UpdateEvery1000ms").Invoke(system, [1f]);
        Check(current.EntitiesCount == 1 && ReferenceEquals(current.Entities[0], player), "native periodic update registers the moving player");
        if (!patched)
        {
            Check(old.EntitiesCount == 1, "vanilla leaves the living player in both chunks");
            Unload(old);
            Check(player.Alive && renderer.Disposed && player.TagRemoved && !game.LoadedEntities.ContainsKey(player.EntityId),
                "vanilla unload removes the living player's renderer, name tag and entity");
            return;
        }
        Check(old.EntitiesCount == 0, "crossing before the first tick leaves no stale player in the original chunk");
        Unload(old);
        Check(!renderer.Disposed && !player.TagRemoved && game.GetEntityById(player.EntityId) == player,
            "old chunk unload preserves the player, renderer and name tag");
        old.AddEntity(player);
        Unload(old);
        Check(old.EntitiesCount == 0 && !renderer.Disposed && !player.TagRemoved, "a duplicate entry cannot despawn the current player");
        old.AddEntity(new RemotePlayer(game));
        Unload(old);
        Check(old.EntitiesCount == 0 && !renderer.Disposed && game.GetEntityById(player.EntityId) == player,
            "a stale player instance cannot remove a new instance with the same ID");
        Unload(current);
        Check(renderer.Disposed && player.TagRemoved && game.GetEntityById(player.EntityId) == null,
            "unloading the actual player chunk still removes the player, renderer and tag");
    }
}
