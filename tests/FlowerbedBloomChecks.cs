using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

static class FlowerbedBloomChecks
{
    private static float temperature;
    private static (int, int, int) sampled;

    // Simulate a local climate while leaving Seasonal Flowers' actual stage calculation in place.
    private static bool Climate(int __0, int __1, int __2, ref float __3, ref bool __result)
    {
        sampled = (__0, __1, __2);
        __3 = temperature;
        __result = float.IsFinite(temperature);
        return false;
    }

    public static void Run(string mods)
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            Console.WriteLine("PASS: " + message);
        }
        Assembly Load(string name)
        {
            foreach (var file in Directory.EnumerateFiles(mods, "*.zip"))
            {
                using var zip = ZipFile.OpenRead(file);
                if (zip.GetEntry(name + ".dll") is not { } dll) continue;
                using var stream = dll.Open();
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                return Assembly.Load(bytes.ToArray());
            }
            throw new FileNotFoundException(name);
        }
        var enabled = new HashSet<string> { "flowerbeds" };
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name == "IsModEnabled" && enabled.Contains((string)a![0]!));
        var log = Proxy.Create<ILogger>((_, _) => null);
        var api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch
        {
            "get_ModLoader" => loader, "get_Side" => EnumAppSide.Server, "get_Logger" => log, _ => null
        });
        var type = typeof(SeraphCivilizationPatchesSystem).Assembly.GetType("SeraphCivilizationPatches.FlowerbedBloomCompatibility", true)!;
        IDisposable? Install() => (IDisposable?)type.GetMethod("TryCreate")!.Invoke(null, [api]);
        Check(Install() == null, "No hooks without Seasonal Flowers");
        enabled.Add("seasonalflowers");
        var beds = Load("flowerbeds");
        var seasons = Load("seasonalflowers");
        Type Seasonal(string name) => seasons.GetType("SeasonalFlowers." + name, true)!;
        var lifeType = Seasonal("FlowerLife");
        var server = lifeType.GetField("Server")!;
        var life = RuntimeHelpers.GetUninitializedObject(lifeType);
        var rules = Activator.CreateInstance(Seasonal("FlowerConfig"))!;
        lifeType.GetField("Config")!.SetValue(life, rules);
        lifeType.GetField("Climate")!.SetValue(life, RuntimeHelpers.GetUninitializedObject(Seasonal("FlowerClimate")));
        AccessTools.Field(lifeType, "table").SetValue(life, new float[][] { [], [5, 15, 30, 0], [5, 22, 30, 0] });
        var harmony = new Harmony("vsscpmod.tests.flowerbeds");
        try
        {
            harmony.Patch(Seasonal("FlowerClimate").GetMethod("TryGet")!, prefix: new HarmonyMethod(typeof(FlowerbedBloomChecks), nameof(Climate)));
            var bed = (BlockEntityContainer)Activator.CreateInstance(beds.GetType("flowerbeds.BlockEntityPlantContainer4x", true)!)!;
            bed.Api = api;
            bed.Pos = new BlockPos(123, 45, 678, 0);
            var count = bed.GetType().GetMethod("GetBeeFeedFlowerCount")!;
            int Feed() => (int)count.Invoke(bed, null)!;
            void Plant(int slot, Block plant, int id, bool feed = true)
            {
                plant.BlockId = id;
                plant.Attributes = JsonObject.FromJson(feed ? "{beeFeed:true}" : "{beeFeed:false}");
                bed.Inventory[slot].Itemstack = new ItemStack(plant);
            }
            Block Flower() => (Block)Activator.CreateInstance(Seasonal("SeasonalBlockFlower"))!;
            Plant(0, Flower(), 1);
            Plant(1, Flower(), 2);
            Plant(2, new Block(), 3);
            Plant(3, Flower(), 1, false);
            Plant(4, Flower(), 1);
            Check(Feed() == 3, "Original flowerbed counts only bee feed in the four plant slots");
            using (var patch = Install())
            {
                Check(patch != null && Feed() == 3, "No seasonal world yet retains original count");
                server.SetValue(null, life);
                temperature = -10;
                Check(Feed() == 3, "Disabled bloom setting preserves winter feed");
                rules.GetType().GetField("OnlyBloomsAsBeeFood")!.SetValue(rules, true);
                Check(Feed() == 1 && sampled == (123, 45, 678), "Winter excludes seasonal plants at the bed position only");
                temperature = 18;
                Check(Feed() == 2, "Only the earlier blooming species and ordinary feed count");
                temperature = 25;
                Check(Feed() == 3, "Both species bloom in warm weather");
                temperature = float.NaN;
                Check(Feed() == 3, "Missing climate uses Seasonal Flowers' fallback");
                temperature = -10;
            }
            Check(Feed() == 3, "Disposal restores Flowerbeds");
        }
        finally
        {
            server.SetValue(null, null);
            harmony.UnpatchAll(harmony.Id);
        }
    }
}
