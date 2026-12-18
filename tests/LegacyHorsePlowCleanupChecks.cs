using System.Collections.Concurrent;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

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
        var world = Proxy.Create<IServerWorldAccessor>((m, a) => m.Name switch {
            "get_LoadedEntities" => entities,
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
            return null;
        });
        bool available = true;
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name switch {
            "IsModEnabled" => false,
            "GetModSystem" when available && m.IsGenericMethod && m.GetGenericArguments()[0] == typeof(ClothManager) => cloths,
            _ => null
        });
        var logger = Proxy.Create<ILogger>((_, _) => null);
        var api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_ChatCommands" => commands, "get_ModLoader" => loader, "get_Logger" => logger,
            _ => null
        });
        AccessTools.Field(typeof(ClothManager), "sapi").SetValue(cloths, api);
        AccessTools.Field(typeof(ClothManager), "clothSystemChannel").SetValue(cloths, channel);
        Lang.AvailableLanguages["en"] = Proxy.Create<ITranslationService>((m, a) =>
            m.Name switch { "HasTranslation" => true, "Get" => a![0], _ => null });
        var cleanup = typeof(SeraphCivilizationPatches.SeraphCivilizationPatchesSystem).Assembly
            .GetType("SeraphCivilizationPatches.LegacyHorsePlowCleanup", true)!;
        AccessTools.Method(cleanup, "Install")!.Invoke(null, [api]);
        Check(handler != null, "legacy Horse Plow cleanup command registers on servers without Horse Plow");
        var args = new TextCommandCallingArgs { LanguageCode = "en", Caller = new Caller() };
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
        var orphan = serverRopes[2];
        orphan.FirstPoint.restoreReferences(horse);
        Check(!entities.ContainsKey(11) && orphan.LastPoint.PinnedToEntity == null
            && orphan.LastPoint.pinnedToEntityId == 11, "reloaded visual rope survives its missing plow");
        handler(args);
        Check(removed.Order().SequenceEqual([1, 2, 3, 7]) && !orphan.PinnedAnywhere && horse.Alive,
            "cleanup releases both ends and removes rotated primary and detached secondary draft ropes");
        Check(serverRopes.Keys.Order().SequenceEqual([4, 5, 6, 8]) && clientRopes.Keys.Order().SequenceEqual([4, 5, 6, 8]),
            "client receives removals while stretched leads, different visual ropes and fence ties survive");
        handler(args);
        Check(removed.Count == 4, "repeating cleanup does not broadcast any more removals");
        Console.WriteLine($"Legacy Horse Plow cleanup: {checks} checks passed.");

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
