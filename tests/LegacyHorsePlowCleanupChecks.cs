using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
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
        var plow = new EntityPlayer { Code = new("horseplow:horseplow"), EntityId = 11 };
        var unrelated = new EntityPlayer { Code = new("game:chest"), EntityId = 12 };
        var plowItem = Item("horseplow:creature-horseplow");
        var ropeItem = Item("game:rope");
        var entities = new ConcurrentDictionary<long, Entity>([
            new(11, plow), new(12, unrelated), new(13, plowItem), new(14, ropeItem)
        ]);
        var world = Proxy.Create<IServerWorldAccessor>((m, a) => m.Name switch {
            "get_LoadedEntities" => entities,
            "DespawnEntity" => Despawn((Entity)a![0]!),
            _ => null
        });
        var cloths = (ClothManager)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ClothManager));
        AccessTools.Field(typeof(ClothManager), "clothSystems").SetValue(cloths, new Dictionary<int, ClothSystem>());
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name switch {
            "IsModEnabled" => false,
            "GetModSystem" when m.IsGenericMethod && m.GetGenericArguments()[0] == typeof(ClothManager) => cloths,
            _ => null
        });
        var logger = Proxy.Create<ILogger>((_, _) => null);
        var api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_ChatCommands" => commands, "get_ModLoader" => loader, "get_Logger" => logger,
            _ => null
        });
        Lang.AvailableLanguages["en"] = Proxy.Create<ITranslationService>((m, a) =>
            m.Name switch { "HasTranslation" => true, "Get" => a![0], _ => null });
        var cleanup = typeof(SeraphCivilizationPatches.SeraphCivilizationPatchesSystem).Assembly
            .GetType("SeraphCivilizationPatches.LegacyHorsePlowCleanup", true)!;
        AccessTools.Method(cleanup, "Install")!.Invoke(null, [api]);
        Check(handler != null, "legacy Horse Plow cleanup command registers on servers without Horse Plow");
        var args = new TextCommandCallingArgs { LanguageCode = "en", Caller = new Caller() };
        result = handler!(args);
        Check(plow.Alive == false && plowItem.Alive == false && unrelated.Alive && ropeItem.Alive,
            "cleanup removes only saved Horse Plow entities and unusable plow item drops");
        Check(result?.Status == EnumCommandStatus.Success
            && result.StatusMessage == "vsscpmod:horseplow-cleanup-result",
            "cleanup returns a localized removal summary");
        Console.WriteLine($"Legacy Horse Plow cleanup: {checks} checks passed.");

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
