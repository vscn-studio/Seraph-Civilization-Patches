using System.Collections.Concurrent;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Vintagestory.Server;

static class LegacyHorsePlowCleanupChecks
{
    public static void Run()
    {
        int checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new Exception("FAIL: " + message);
            checks++;
            Console.WriteLine("PASS: " + message);
        }

        TextCommandResult? result = null;
        OnCommandDelegate? handler = null;
        IChatCommand command = null!;
        command = Proxy.Create<IChatCommand>((m, a) => {
            if (m.Name == "HandleWith") handler = (OnCommandDelegate)a![0]!;
            return m.ReturnType == typeof(IChatCommand) ? command : null;
        });
        var commands = Proxy.Create<IChatCommandApi>((m, _) => m.Name == "GetOrCreate" ? command : null);
        var plow = new EntityAgent { Code = new("horseplow:horseplow"), EntityId = 11 };
        var horse = new EntityAgent { Code = new("equusferus:horse"), EntityId = 15 };
        var unrelated = new EntityPlayer { Code = new("game:chest"), EntityId = 12 };
        var plowItem = Item("horseplow:creature-horseplow");
        var ropeItem = Item("game:rope");
        var entities = new ConcurrentDictionary<long, Entity>([
            new(11, plow), new(12, unrelated), new(13, plowItem), new(14, ropeItem), new(15, horse)
        ]);
        var blocks = Proxy.Create<IBlockAccessor>((_, _) => null);
        var world = Proxy.Create<IServerWorldAccessor>((m, a) => m.Name switch {
            "get_LoadedEntities" => entities,
            "get_BlockAccessor" => blocks,
            "DespawnEntity" => Despawn((Entity)a![0]!),
            _ => null
        });
        var cloths = new ClothManager();
        var client = new ClothManager();
        var systems = AccessTools.Field(typeof(ClothManager), "clothSystems");
        var serverRopes = (Dictionary<int, ClothSystem>)systems.GetValue(cloths)!;
        var clientRopes = (Dictionary<int, ClothSystem>)systems.GetValue(client)!;
        var removed = new List<int>();
        var channel = Proxy.Create<IServerNetworkChannel>((m, a) => {
            if (m.Name == "BroadcastPacket" && a![0] is UnregisterClothSystemPacket packet)
            {
                removed.AddRange(packet.ClothIds);
                AccessTools.Method(typeof(ClothManager), "onUnregPacketClient").Invoke(client, [packet]);
            }
            if (m.Name == "BroadcastPacket" && a![0] is ClothSystemPacket registration)
                foreach (var rope in registration.ClothSystems) clientRopes[rope.ClothId] = rope;
            return null;
        });
        bool available = true, horsePlowEnabled = false;
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name switch {
            "IsModEnabled" => horsePlowEnabled,
            "GetModSystem" when available && m.IsGenericMethod && m.GetGenericArguments()[0] == typeof(ClothManager) => cloths,
            _ => null
        });
        var logger = Proxy.Create<ILogger>((_, _) => null);
        var save = new SaveGame { CreatedGameVersion = "1.22.3", LastSavedGameVersion = "1.22.3" };
        var regions = new Dictionary<long, IMapRegion>();
        var manager = Proxy.Create<IWorldManagerAPI>((m, _) => m.Name switch {
            "get_AllLoadedMapRegions" => regions, "get_SaveGame" => save, "get_RegionSize" => 512, _ => null
        });
        var phase = EnumServerRunPhase.GameReady;
        var server = Proxy.Create<IServerAPI>((m, _) => m.Name == "get_CurrentRunPhase" ? phase : null);
        MapRegionLoadedDelegate? regionLoaded = null;
        var events = Proxy.Create<IServerEventAPI>((m, a) => {
            if (m.Name == "add_MapRegionLoaded") regionLoaded += (MapRegionLoadedDelegate)a![0]!;
            if (m.Name == "remove_MapRegionLoaded") regionLoaded -= (MapRegionLoadedDelegate)a![0]!;
            return null;
        });
        var api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_ChatCommands" => commands, "get_ModLoader" => loader, "get_Logger" => logger,
            "get_WorldManager" => manager, "get_Server" => server, "get_Event" => events,
            _ => null
        });
        AccessTools.Field(typeof(ClothManager), "api").SetValue(cloths, api);
        AccessTools.Field(typeof(ClothManager), "sapi").SetValue(cloths, api);
        AccessTools.Field(typeof(ClothManager), "clothSystemChannel").SetValue(cloths, channel);
        Lang.AvailableLanguages["en"] = Proxy.Create<ITranslationService>((m, a) =>
            m.Name switch { "HasTranslation" => true, "Get" => a![0], _ => null });
        var cleanup = typeof(SeraphCivilizationPatches.SeraphCivilizationPatchesSystem).Assembly
            .GetType("SeraphCivilizationPatches.LegacyHorsePlowCleanup", true)!;
        var install = AccessTools.Method(cleanup, "Install")!;
        var instance = install.Invoke(null, [api]);
        Check(handler != null, "legacy Horse Plow cleanup command registers on servers without Horse Plow");
        var args = new TextCommandCallingArgs { LanguageCode = "en", Caller = new Caller() };
        var stale = Region(DraftRope(2, 0.41f));
        regionLoaded?.Invoke(new Vec2i(), stale);
        Check(!stale.DirtyForSaving, "world data stays untouched until an administrator runs cleanup");
        available = false;
        Check(handler!(args).Status == EnumCommandStatus.Error && plow.Alive && plowItem.Alive,
            "missing cloth data stops cleanup before destroying plow references");
        available = true;
        var linked = DraftRope(1, 0.41f);
        linked.FirstPoint.NoAttachTransform = false;
        var stored = DraftRope(7, 0.9f);
        stored.LastPoint.UnPin();
        plow.WatchedAttributes.SetInt("horsePlowLeftRopeClothId", 7);
        var reused = DraftRope(8, 0.9f);
        reused.CanPull = reused.CanRip = true;
        reused.LastPoint.UnPin();
        plow.WatchedAttributes.SetInt("horsePlowRightSecondaryRopeClothId", 8);
        LoadRopes(linked, stored, reused);
        result = handler(args);
        Check(plow.Alive == false && plowItem.Alive == false && unrelated.Alive && ropeItem.Alive,
            "cleanup removes only saved Horse Plow entities and unusable plow item drops");
        Check(result?.Status == EnumCommandStatus.Success
            && result.StatusMessage == "vsscpmod:horseplow-cleanup-result",
            "cleanup returns a localized removal summary");
        Check(removed.Order().SequenceEqual([1, 7]) && serverRopes.ContainsKey(8),
            "saved entity and cloth IDs work without live references and skip a reused lead ID");

        // Simulate a map region reloaded after the mod and its plow entity disappeared.
        var primary = DraftRope(2, 0.41f);
        primary.LastPoint.Pos.X += 500;
        var secondary = DraftRope(3, -1.34f);
        secondary.LastPoint.UnPin();
        var ordinary = DraftRope(4, 0.41f);
        ordinary.CanPull = ordinary.CanRip = true;
        ordinary.LastPoint.Pos.X += 500;
        var otherVisual = DraftRope(5, 0.9f);
        var fence = DraftRope(6, 0.41f);
        fence.LastPoint.PinTo(new BlockPos(10, 2, 3, 0), fence.LastPoint.pinnedToOffset);
        LoadRopes(primary, secondary, ordinary, otherVisual, fence);
        var mixed = Region(primary, ordinary, otherVisual, fence);
        var onlyPlows = Region(secondary, DraftRope(9, -0.41f));
        var normal = Region(ordinary);
        regions[1] = mixed;
        regions[2] = onlyPlows;
        regions[3] = normal;
        var orphan = serverRopes[2];
        orphan.FirstPoint.restoreReferences(horse);
        Check(!entities.ContainsKey(11) && orphan.LastPoint.PinnedToEntity == null
            && orphan.LastPoint.pinnedToEntityId == 11, "reloaded visual rope survives its missing plow");
        handler(args);
        Check(removed.Order().SequenceEqual([1, 2, 3, 7]) && !orphan.PinnedAnywhere && horse.Alive,
            "cleanup releases both ends and removes rotated primary and detached secondary draft ropes");
        Check(serverRopes.Keys.Order().SequenceEqual([4, 5, 6, 8]) && clientRopes.Keys.Order().SequenceEqual([4, 5, 6, 8]),
            "client receives removals while stretched leads, different visual ropes and fence ties survive");
        Check(mixed.DirtyForSaving && onlyPlows.DirtyForSaving && !normal.DirtyForSaving,
            "only regions containing old plow records are marked for saving");
        var reloaded = ServerMapRegion.FromBytes(mixed.ToBytes());
        Check(reloaded.GetModdata<List<ClothSystem>>("clothSystems").Select(c => c.ClothId).SequenceEqual([4, 5, 6])
            && reloaded.GetModdata("othermod").SequenceEqual(new byte[] { 42 })
            && onlyPlows.GetModdata("clothSystems") == null,
            "saved regions keep other ropes and mod data while removing even inactive plow copies");
        mixed.DirtyForSaving = onlyPlows.DirtyForSaving = false;
        handler(args);
        Check(removed.Count == 4 && !mixed.DirtyForSaving && !onlyPlows.DirtyForSaving,
            "repeating cleanup does not rewrite regions or broadcast any more removals");
        var unreadable = Region();
        byte[] truncated = [0x0a, 0x7f, 0x08];
        unreadable.SetModdata("clothSystems", truncated);
        unreadable.DirtyForSaving = false;
        regions[4] = unreadable;
        Check(handler(args).Status == EnumCommandStatus.Error && !unreadable.DirtyForSaving
            && unreadable.GetModdata("clothSystems").SequenceEqual(truncated),
            "unreadable region data is reported and left intact");

        ((IDisposable)instance!).Dispose();
        Check(regionLoaded == null, "unloading the mod releases the region listener");
        save = SerializerUtil.Deserialize<SaveGame>(SerializerUtil.Serialize(save));
        using var restarted = (IDisposable)install.Invoke(null, [api])!;
        serverRopes.Clear();
        var load = AccessTools.Method(typeof(ClothManager), "Event_MapRegionLoaded");
        load.Invoke(cloths, [new Vec2i(), reloaded]);
        regionLoaded!(new Vec2i(), reloaded);
        Check(serverRopes.Keys.Order().SequenceEqual([4, 5, 6]), "native region reload restores only the retained ropes");
        phase = EnumServerRunPhase.RunGame;
        load.Invoke(cloths, [new Vec2i(), stale]);
        Check(serverRopes.ContainsKey(2) && clientRopes.ContainsKey(2),
            "the game can restore and broadcast a removed rope from a late region copy");
        regionLoaded(new Vec2i(), stale);
        Check(!serverRopes.ContainsKey(2) && !clientRopes.ContainsKey(2)
            && stale.GetModdata("clothSystems") == null && removed.Last() == 2,
            "cleanup after a restart removes the late copy from live and saved data without another command");
        var collision = Region(DraftRope(4, -1.34f));
        horsePlowEnabled = true;
        regionLoaded(new Vec2i(), collision);
        Check(!collision.DirtyForSaving, "re-enabling Horse Plow prevents automatic removal");
        horsePlowEnabled = false;
        regionLoaded(new Vec2i(), collision);
        Check(collision.DirtyForSaving && serverRopes[4].CanPull && removed.Count == 5,
            "a stale saved ID cannot remove an unrelated live lead");
        AccessTools.Method(typeof(ClothManager), "Event_MapRegionUnloaded").Invoke(cloths, [new Vec2i(), reloaded]);
        var next = ServerMapRegion.FromBytes(reloaded.ToBytes());
        load.Invoke(cloths, [new Vec2i(), next]);
        Check(serverRopes.Keys.Order().SequenceEqual([4, 5, 6]) && !clientRopes.ContainsKey(2),
            "a further native unload, save and reload cannot recreate the plow ropes");
        Console.WriteLine($"Legacy Horse Plow cleanup: {checks} checks passed.");

        ServerMapRegion Region(params ClothSystem[] ropes)
        {
            var region = ServerMapRegion.CreateNew();
            region.SetModdata("clothSystems", SerializerUtil.Serialize(ropes.ToList()));
            region.SetModdata("othermod", new byte[] { 42 });
            region.DirtyForSaving = false;
            return region;
        }

        ClothSystem DraftRope(int id, float lateral)
        {
            var rope = ClothSystem.CreateRope(api, cloths, new Vec3d(), new Vec3d(1.7, 0, 0), null);
            rope.ClothId = id;
            rope.CanPull = rope.CanRip = false;
            rope.FirstPoint.PinTo(horse, new Vec3f(0.3f, 1, 0));
            rope.FirstPoint.NoAttachTransform = true;
            const float yaw = 0.81f;
            rope.LastPoint.PinTo(plow, new Vec3f(lateral * MathF.Sin(yaw) + 1.46f * MathF.Cos(yaw), 0.7f,
                lateral * MathF.Cos(yaw) - 1.46f * MathF.Sin(yaw)));
            return rope;
        }

        void LoadRopes(params ClothSystem[] ropes)
        {
            byte[] data = SerializerUtil.Serialize(ropes.ToList());
            foreach (var target in new[] { serverRopes, clientRopes })
                foreach (var rope in SerializerUtil.Deserialize<List<ClothSystem>>(data))
                    target.Add(rope.ClothId, rope);
        }

        EntityItem Item(string code)
        {
            var item = new Item { Code = new AssetLocation(code), ItemId = code.Contains("horseplow") ? 22 : 23 };
            var collectible = new ItemStack(item);
            var entity = new EntityItem { Code = new("game:item"), EntityId = code.Contains("horseplow") ? 13 : 14 };
            entity.WatchedAttributes.SetItemstack("itemstack", collectible);
            return entity;
        }
        object? Despawn(Entity entity)
        {
            entity.Alive = false;
            entities.TryRemove(entity.EntityId, out _);
            return null;
        }
    }
}
