using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

static class RusticCookeryChecks
{
    private sealed class Cook : EntityPlayer
    {
        public override ItemSlot LeftHandItemSlot { get; set; } = new DummySlot(new ItemStack(new Item { Code = new("game:tongs-wood") }));
    }

    public static void Run(string mods)
    {
        using var rustic = ZipFile.OpenRead(Directory.GetFiles(mods, "Rustic*Cookery*.zip").Single());
        using var stone = ZipFile.OpenRead(Directory.GetFiles(mods, "Stone*Bake*Oven*.zip").Single());
        static Assembly Load(ZipArchive zip)
        {
            using var source = zip.Entries.Single(e => e.Name.EndsWith(".dll")).Open();
            using var bytes = new MemoryStream();
            source.CopyTo(bytes);
            return Assembly.Load(bytes.ToArray());
        }
        var rc = Load(rustic);
        var oven = Load(stone);
        Type Rustic(string name) => rc.GetType("RusticCookery." + name, true)!;
        object Stone(string name) => Activator.CreateInstance(oven.GetType("StoneBakeOven." + name, true)!)!;
        void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            Console.WriteLine("PASS: " + message);
        }

        var top = (Block)Stone("BlockOvenCookingTop");
        var behavior = (BlockBehavior)Activator.CreateInstance(Rustic("BlockBehaviorBraising"), top)!;
        top.CollectibleBehaviors = [behavior];
        top.BlockBehaviors = [behavior];
        var stove = (BlockEntityContainer)Stone("BlockEntityOvenCookingTop");
        var baker = (BlockEntityContainer)Stone("BlockEntityOvenBakingTop");
        var pos = new BlockPos(1, 2, 3, 0);
        var blocks = new List<Block>();
        var slab = (Item)Activator.CreateInstance(Rustic("ItemMeatSlab"))!;
        slab.Code = new("rusticcookery:meatslab-redmeat-raw");
        slab.ItemId = 1;
        var side = new Item { Code = new("game:carrot"), ItemId = 2 };
        var fat = new Item { Code = new("game:fat"), ItemId = 3 };
        var liquid = new Item { Code = new("game:waterportion"), ItemId = 4 };
        Item[] items = [slab, side, fat, liquid];
        var hand = new DummySlot(null);
        ItemStack? taken = null;
        var inventory = Proxy.Create<IPlayerInventoryManager>((m, args) => m.Name switch
        {
            "get_ActiveHotbarSlot" => hand,
            "TryGiveItemstack" => (taken = (ItemStack)args![0]!) != null,
            _ => null
        });
        var cook = new Cook();
        var player = (TestServerPlayer)RuntimeHelpers.GetUninitializedObject(typeof(TestServerPlayer));
        player.InventoryManager = inventory;
        player.Entity = cook;
        var claims = Proxy.Create<ILandClaimAPI>((m, _) => m.Name == "TryAccess");
        var accessor = Proxy.Create<IBlockAccessor>((m, _) => m.Name switch { "GetBlockEntity" => stove, "GetBlock" => top, _ => null });
        var logger = Proxy.Create<ILogger>((m, a) => {
            if (m.Name == "Warning") throw new Exception(string.Format((string)a![0]!, (object[])a[1]!));
            return null;
        });
        var loader = Proxy.Create<IModLoader>((m, _) => m.Name == "IsModEnabled");
        var cache = new Dictionary<string, object>();
        var calendar = Proxy.Create<IGameCalendar>((_, _) => null);
        var assets = Proxy.Create<IAssetManager>((m, a) => {
            if (m.Name != "TryGet" || a![0] is not AssetLocation loc ||
                rustic.GetEntry($"assets/{loc.Domain}/{loc.Path}") is not { } entry) return null;
            using var file = new StreamReader(entry.Open());
            string json = file.ReadToEnd();
            return Proxy.Create<IAsset>((method, _) => method.Name == "ToObject"
                ? Newtonsoft.Json.JsonConvert.DeserializeObject(json, method.GetGenericArguments()[0]) : null);
        });
        long millis = 1000;
        ICoreAPI api = null!;
        var world = Proxy.Create<IWorldAccessor>((m, a) => m.Name switch
        {
            "get_BlockAccessor" => accessor, "get_Claims" => claims, "get_Calendar" => calendar,
            "get_Api" => api, "get_Side" => EnumAppSide.Server, "get_ElapsedMilliseconds" => millis,
            "GetBlock" => blocks.Find(b => a![0] is int id ? b.BlockId == id : Equals(b.Code, a[0])),
            "GetItem" => items.FirstOrDefault(i => a![0] is int id ? i.ItemId == id : Equals(i.Code, a[0])),
            _ => null
        });
        api = Proxy.Create<ICoreAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_Side" => EnumAppSide.Server, "get_ObjectCache" => cache,
            "get_ModLoader" => loader, "get_Logger" => logger, "get_Assets" => assets, _ => null
        });
        Block Block(string type, string code)
        {
            var b = (Block)Activator.CreateInstance(Rustic(type))!;
            b.Code = new("rusticcookery", code);
            b.BlockId = blocks.Count + 1;
            b.Attributes = JsonObject.FromJson("{}");
            AccessTools.Field(typeof(CollectibleObject), "api").SetValue(b, api);
            blocks.Add(b);
            return b;
        }
        var dish = Block("BlockRoastingDish", "roastingdish-red-fired");
        var braise = Block("BlockBraise", "braise");
        using var reader = new StreamReader(rustic.GetEntry("assets/rusticcookery/blocktypes/roast.json")!.Open());
        var recipe = JObject.Parse(reader.ReadToEnd());
        foreach (var stage in new[] { "raw", "partbaked", "perfect", "charred" })
        {
            var b = Block("BlockRoast", "roast-" + stage);
            b.Attributes = new JsonObject(new JObject { ["bakingProperties"] = recipe["attributes"]!["bakingPropertiesByType"]!["*-" + stage] });
            b.CombustibleProps = recipe["combustibleProps"]!.ToObject<CombustibleProperties>();
        }
        foreach (var station in new[] { stove, baker })
        {
            station.Api = api;
            station.Pos = pos;
            station.Inventory.Api = api;
        }
        var owner = typeof(SeraphCivilizationPatchesSystem).Assembly.GetType("SeraphCivilizationPatches.RusticCookeryCompatibility")!;
        ((InventorySmelting)stove.Inventory).pos = pos;
        using var patch = (IDisposable?)owner.GetMethod("TryCreate")!.Invoke(null, [api]);
        Check(patch != null, "actual mod methods patched");
        bool Interact() => top.OnBlockInteractStart(world, player, new BlockSelection { Position = pos });
        hand.Itemstack = new ItemStack(dish, 2);
        Check(Interact() && hand.StackSize == 1 && stove.Inventory[1].StackSize == 1, "right click places one dish");
        var raw = (ItemStack)AccessTools.Method(braise.GetType(), "Create").Invoke(null, [world, stove.Inventory[1].Itemstack, new ItemStack(fat), true])!;
        stove.Inventory[1].Itemstack = raw;
        hand.Itemstack = new ItemStack(slab);
        Check(Interact() && hand.Empty && raw.Attributes.GetBool("roastPrep"), "tongs add one whole slab");
        braise.SetTemperature(world, raw, 180);
        for (int i = 0; i < 180; i++)
        {
            millis += 1000;
            AccessTools.Method(stove.GetType(), "canSmeltInput").Invoke(stove, null);
        }
        Check((bool)AccessTools.Method(braise.GetType(), "MeatBrowned").Invoke(null, [raw])!, "stove heat advances searing");
        AccessTools.Method(braise.GetType(), "AddVeg").Invoke(null, [raw, new ItemStack(side)]);
        AccessTools.Method(Rustic("BlockRoast"), "SetLiquid").Invoke(null, [raw, new ItemStack(liquid)]);
        Check(Interact() && stove.Inventory[1].Empty && taken?.Collectible.Code.Path == "roast-raw", "taking dish creates a bakeable roast");
        var ingredientData = taken!.Attributes["contents"].ToString();
        var tryPut = AccessTools.Method(baker.GetType(), "TryPut");
        hand.Itemstack = taken;
        var roast = Rustic("BlockRoast");
        var roastContents = AccessTools.Method(taken.Block.GetType(), "GetContents").Invoke(taken.Block, [world, taken]);
        AccessTools.Method(roast, "SetLiquid").Invoke(null, [taken, null]);
        AccessTools.Method(roast, "UpdateBakeable").Invoke(null, [taken, roastContents]);
        Check(!taken.Attributes.GetBool("bakeable"), "missing braising liquid leaves roast unbakeable");
        Check(!(bool)tryPut.Invoke(baker, [hand])!, "unprepared dish rejected");
        AccessTools.Method(roast, "SetLiquid").Invoke(null, [taken, new ItemStack(liquid)]);
        AccessTools.Method(roast, "UpdateBakeable").Invoke(null, [taken, roastContents]);
        Check(taken.Attributes.GetBool("bakeable"), "side and liquid make roast bakeable");
        Check((bool)tryPut.Invoke(baker, [hand])! && hand.Empty, "baking compartment accepts the prepared dish");
        AccessTools.Field(baker.GetType(), "ovenTemperature").SetValue(baker, 220f);
        var heat = AccessTools.Method(baker.GetType(), "HeatInput");
        for (int i = 0; i < 1000 && baker.Inventory[0].Itemstack!.Collectible.Code.Path != "roast-perfect"; i++)
            heat.Invoke(baker, [5f]);
        var baked = baker.Inventory[0].Itemstack!;
        Check(baked.Collectible.Code.Path == "roast-perfect" && baked.Attributes["contents"].ToString() == ingredientData
            && baked.Attributes.GetString("dish") == dish.Code.ToString() && baked.Attributes.GetItemstack("liquid") != null
            && baked.Attributes.GetItemstack("fatStack") != null && (int)AccessTools.Method(Rustic("BlockRoast"), "GetPortions").Invoke(null, [baked])! == 6,
            "baking reaches perfect with contents, liquid, fat, original dish and six portions");
    }
}
