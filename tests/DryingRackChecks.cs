using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

static class DryingRackChecks
{
    private static bool burning;
    private static bool RoomAt(ref Room __result)
    {
        __result = new Room { Location = new Cuboidi(1, 2, 3, 1, 2, 3), PosInRoom = [1] };
        return false;
    }

    private static bool Fires(ref int __1, ref int __result)
    {
        __1 = 1;
        __result = burning ? 1 : 0;
        return false;
    }

    public static void Run(string mods)
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
            Console.WriteLine("PASS: " + message);
        }
        Assembly Load(string pattern)
        {
            using var zip = ZipFile.OpenRead(Directory.GetFiles(mods, pattern).Single());
            using var dll = zip.Entries.Single(e => e.Name.EndsWith(".dll")).Open();
            using var bytes = new MemoryStream();
            dll.CopyTo(bytes);
            return Assembly.Load(bytes.ToArray());
        }
        var rackType = Load("Cottage*Industry*.zip").GetType("CottageIndustry.BEDryingRack", true)!;
        var slabType = Load("Rustic*Cookery*.zip").GetType("RusticCookery.ItemMeatSlab", true)!;
        var rack = (BlockEntityContainer)Activator.CreateInstance(rackType)!;
        var items = new List<Item>();
        Item Slab(string meat, string state)
        {
            var item = (Item)Activator.CreateInstance(slabType)!;
            item.Code = new AssetLocation("rusticcookery", $"meatslab-{meat}-{state}");
            item.ItemId = items.Count + 1;
            item.VariantStrict.Add("meat", meat);
            item.VariantStrict.Add("state", state);
            item.Attributes = JsonObject.FromJson("""{"nutritionPropsWhenInMeal":{"foodcategory":"Protein"}}""");
            item.TransitionableProps = [new TransitionableProperties {
                Type = EnumTransitionType.Perish, FreshHours = NatFloat.createUniform(state == "raw" ? 36 : 960, 0),
                TransitionHours = NatFloat.createUniform(24, 0)
            }];
            items.Add(item);
            return item;
        }
        var red = Slab("redmeat", "raw");
        var bush = Slab("bushmeat", "raw");
        var smokedRed = Slab("redmeat", "smoked");
        var smokedBush = Slab("bushmeat", "smoked");
        var fish = new Item { Code = new("game:fish-smoked"), ItemId = 5 };
        items.Add(fish);
        var enabled = new HashSet<string> { "cottageindustry" };
        var rooms = new RoomRegistry();
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name switch {
            "IsModEnabled" => enabled.Contains((string)a![0]!),
            "GetModSystem" when m.ReturnType == typeof(RoomRegistry) => rooms, _ => null
        });
        var log = Proxy.Create<ILogger>((m, a) => {
            if (m.Name == "Warning") throw new Exception(string.Format((string)a![0]!, (object[])a[1]!));
            return null;
        });
        double hours = 20;
        var calendar = Proxy.Create<IGameCalendar>((m, _) => m.Name == "get_TotalHours" ? hours : null);
        var random = new Random(1);
        var accessor = Proxy.Create<IBlockAccessor>((_, _) => null);
        ICoreServerAPI api = null!;
        var world = Proxy.Create<IServerWorldAccessor>((m, a) => m.Name switch {
            "get_Api" => api, "get_Side" => EnumAppSide.Server, "get_Calendar" => calendar,
            "get_Rand" => random, "get_BlockAccessor" => accessor,
            "GetItem" => items.Find(i => Equals(i.Code, a![0])), _ => null
        });
        api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_ModLoader" => loader, "get_Side" => EnumAppSide.Server,
            "get_Logger" => log, _ => null
        });
        rack.Api = api;
        rack.Pos = new BlockPos(1, 2, 3, 0);
        var type = typeof(SeraphCivilizationPatchesSystem).Assembly.GetType("SeraphCivilizationPatches.DryingRackCompatibility", true)!;
        IDisposable? Install() => (IDisposable?)type.GetMethod("TryCreate")!.Invoke(null, [api]);
        Check(Install() == null, "No hook without either smoking mod");
        enabled.Add("primitivesurvival");
        using (var primitiveOnly = Install()) Check(primitiveOnly != null, "Primitive Survival can run independently");
        enabled.Remove("primitivesurvival");
        enabled.Add("rusticcookery");
        var form = AccessTools.Method(rackType, "SmokedForm");
        ItemStack? Smoke(Item item) => (ItemStack?)form.Invoke(rack, [new ItemStack(item)]);
        Check(Smoke(red) == null, "Unpatched rack falls back to the generic label");
        using var patch = Install() ?? throw new Exception("Missing rack patch");
        enabled.Add("primitivesurvival");
        var client = Proxy.Create<ICoreAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_ModLoader" => loader, "get_Side" => EnumAppSide.Client,
            "get_Logger" => log, _ => null
        });
        using var clientPatch = (IDisposable)type.GetMethod("TryCreate")!.Invoke(null, [client])!;
        Item Food(string code, bool protein = false)
        {
            var item = new Item { Code = new AssetLocation(code), ItemId = items.Count + 1 };
            if (protein) item.Attributes = JsonObject.FromJson("""{"nutritionPropsWhenInMeal":{"foodcategory":"Protein"}}""");
            item.TransitionableProps = [new TransitionableProperties { Type = EnumTransitionType.Perish }];
            item.OnLoadedNative(api);
            items.Add(item);
            return item;
        }
        var environment = new Harmony("tests.drying-rack");
        environment.Patch(AccessTools.Method(typeof(RoomRegistry), "GetRoomForPosition"),
            prefix: new HarmonyMethod(typeof(DryingRackChecks), nameof(RoomAt)));
        environment.Patch(AccessTools.Method(rackType, "Fires"), prefix: new HarmonyMethod(typeof(DryingRackChecks), nameof(Fires)));
        try
        {
            var accepts = AccessTools.Method(rackType, "Accepts");
            bool Accepts(Item item) => (bool)accepts.Invoke(null, [world, new ItemStack(item)])!;
            Check(Accepts(red) && Accepts(bush) && !Accepts(smokedRed), "Only raw slabs can enter the rack");
            var smoked = AccessTools.Method(rackType, "IsSmoked");
            bool IsSmoked(ItemStack stack) => (bool)smoked.Invoke(null, [stack])!;
            var batch = new List<(Item Raw, Item Smoked, int Count)>();
            using var rustic = ZipFile.OpenRead(Directory.GetFiles(mods, "Rustic*Cookery*.zip").Single());
            using var reader = new StreamReader(rustic.GetEntry("assets/rusticcookery/itemtypes/smokedfish.json")!.Open());
            var variants = JObject.Parse(reader.ReadToEnd())["allowedVariants"]!.Values<string>()
                .SelectMany(code => new[] { code!.Replace("*", "adult"), code.Replace("*", "juvenile") }).Distinct();
            foreach (string code in variants)
                batch.Add((Food("game:" + code.Replace("smokedfish-", "fishraw-")), Food("rusticcookery:" + code), 1));
            int wholeFish = batch.Count;
            Check(wholeFish > 0 && !Accepts(Food("game:fishraw-unknown-adult")) &&
                !Accepts(Food("other:fishraw-reef-angel-bicolor-adult")), "Only registered matching whole fish enter");
            var portions = new Dictionary<string, Item>();
            foreach (var meat in new[] { "redmeat", "bushmeat", "poultry", "fish" })
            {
                var bundle = Food($"primitivesurvival:trussedmeat-{meat}-raw");
                Check(!Accepts(bundle), $"Missing {meat} output does not strand a bundle");
                var portion = Food($"primitivesurvival:smokedmeat-{meat}-raw", true);
                portions.Add(meat, portion);
                batch.Add((bundle, portion, 4));
            }
            var poultry = Food("game:poultry-raw", true);
            batch.Add((poultry, portions["poultry"], 1));
            batch.Add((Food("primitivesurvival:fishfillet-raw", true), portions["fish"], 1));
            foreach (var meat in new[] { "redmeat", "bushmeat", "poultry" })
                batch.Add((Food($"game:{meat}-cured", true), Food($"primitivesurvival:curedsmokedmeat-{meat}-raw", true), 1));
            var normalRed = Food("game:redmeat-raw", true);
            Check(Smoke(normalRed)?.Item == portions["redmeat"], "Loose meat can use Primitive Survival when other outputs are absent");
            var butcherRed = Food("butchering:smoked-none-redmeat");
            normalRed.Attributes = JsonObject.FromJson("""{"transformsWhenSmoked":"butchering:smoked-none-redmeat"}""");
            Check(Smoke(normalRed)?.Item == butcherRed, "Butchering's explicit transform wins");
            var testClientItem = Food("game:fishraw-reef-angel-bicolor-adult");
            testClientItem.OnLoadedNative(client);
            rack.Api = client;
            Check(Accepts(testClientItem) && Smoke(testClientItem) == null, "Client predicts placement without creating the output");
            rack.Api = api;
            clientPatch.Dispose();
            Check(batch.All(b => Accepts(b.Raw) && !Accepts(b.Smoked)), "Inputs accepted and finished items excluded after client disposal");
            var tick = AccessTools.Method(rackType, "CheckAir");
            var inv = rack.Inventory;
            inv.Api = api;
            ItemStack Stack(int slot) => inv[slot].Itemstack ?? throw new Exception($"Missing stack {slot}");
            inv[0].Itemstack = new ItemStack(red, 2);
            inv[1].Itemstack = new ItemStack(bush);
            inv[2].Itemstack = new ItemStack(Food("primitivesurvival:crabmeat-raw", true));
            inv[3].Itemstack = new ItemStack(Food("primitivesurvival:snakemeat-raw", true));
            for (int i = 0; i < batch.Count; i++) inv[i + 16].Itemstack = new ItemStack(batch[i].Raw);
            Stack(1).Attributes.SetInt("pieces", 3);
            Stack(1).Attributes.SetFloat("smokeProgress", 0.4f);
            red.UpdateAndGetTransitionState(world, new DummySlot(Stack(0)), EnumTransitionType.Perish);
            tick.Invoke(rack, null);
            hours++;
            tick.Invoke(rack, null);
            Check(Stack(0).Attributes.GetDouble("cottageindustry:smokehours") == 0, "No smoking without fire");
            burning = true;
            for (int i = 0; i < 7; i++) { hours++; tick.Invoke(rack, null); }
            Check(Stack(0).Item == red && Stack(0).Attributes.GetDouble("cottageindustry:smokehours") == 21,
                "Original smoke threshold remains in effect");
            hours++;
            tick.Invoke(rack, null);
            var result = Stack(0);
            Check(result.Item == smokedRed && result.StackSize == 2 && !result.Attributes.HasAttribute("pieces") &&
                !result.Attributes.HasAttribute("cottageindustry:smoked") && !result.Attributes.HasAttribute("cottageindustry:smokehours"),
                "Red slab converts to native smoked output without generic markers");
            Check(Stack(1).Item == smokedBush && Stack(1).Attributes.GetInt("pieces") == 3 &&
                !Stack(1).Attributes.HasAttribute("smokeProgress"), "Bushmeat keeps remaining portions");
            for (int i = 0; i < batch.Count; i++)
            {
                var (raw, output, count) = batch[i];
                var stack = Stack(i + 16);
                if (stack.Item != output || stack.StackSize != count || !IsSmoked(stack) ||
                    stack.Attributes.HasAttribute("cottageindustry:smoked") || stack.Attributes.HasAttribute("cottageindustry:smokehours"))
                    throw new Exception($"Unexpected conversion {raw.Code} -> {stack.StackSize}x {stack.Item.Code}");
            }
            Console.WriteLine($"PASS: {wholeFish} whole fish variants, four bundles, poultry, fish fillet and cured meats convert at the smoke threshold");
            foreach (int i in new[] { 2, 3 })
            {
                var stack = Stack(i);
                var freshness = stack.Item.UpdateAndGetTransitionState(world, new DummySlot(stack), EnumTransitionType.Perish);
                Check(stack.Attributes.GetBool("cottageindustry:smoked") && Math.Abs(freshness.FreshHours - 36 * 1.4) < 0.01,
                    $"{stack.Item.Code} retains the rack's generic shelf-life bonus");
            }
            hours++;
            tick.Invoke(rack, null);
            Check(batch.Select((b, i) => Stack(i + 16).StackSize == b.Count &&
                !Stack(i + 16).Attributes.HasAttribute("cottageindustry:smokehours")).All(ok => ok), "No double smoking");
            var state = smokedRed.UpdateAndGetTransitionState(world, new DummySlot(result), EnumTransitionType.Perish);
            Check(state.FreshHours == 960 && state.TransitionedHours > 0, "Smoked shelf life with inherited age");
            var slice = AccessTools.Method(slabType.Assembly.GetType("RusticCookery.SlabSlicing", true), "CreatePiece");
            foreach (var (index, meat) in new[] { (0, "redmeat"), (1, "bushmeat") })
            {
                var piece = new Item { Code = new AssetLocation("game", meat + "-smoked"), ItemId = items.Count + 1 };
                items.Add(piece);
                Check(((ItemStack?)slice.Invoke(null, [api, inv[index]]))?.Item == piece,
                    $"Rustic Cookery slices the finished slab into smoked {meat}");
            }
            Check(Smoke(smokedRed) == null && Smoke(new Item { Code = new("other:meatslab-redmeat-raw") }) == null &&
                Smoke(new Item { Code = new("game:fish-raw") })?.Item == fish, "Other items and vanilla fish retain existing behavior");
            var player = (TestServerPlayer)RuntimeHelpers.GetUninitializedObject(typeof(TestServerPlayer));
            var hand = new DummySlot();
            ItemStack? taken = null;
            player.InventoryManager = Proxy.Create<IPlayerInventoryManager>((m, a) => m.Name switch {
                "get_ActiveHotbarSlot" => hand, "TryGiveItemstack" => (taken = (ItemStack)a![0]!) != null, _ => null
            });
            var interact = AccessTools.Method(rackType, "OnInteract");
            bool Pickup() => (bool)interact.Invoke(rack, [player, 1])!;
            int bundleSlot = 16 + wholeFish;
            inv[8].Itemstack = Stack(bundleSlot);
            inv[bundleSlot].Itemstack = null;
            for (int i = 0; i < 4; i++)
            {
                taken = null;
                if (!Pickup() || taken?.Item != portions["redmeat"] || taken.StackSize != 1)
                    throw new Exception($"Failed to collect bundle portion {i + 1}");
            }
            Check(inv[8].Empty && !Pickup(), "Exactly four portions can be collected per bundle");
            inv[8].Itemstack = new ItemStack(red);
            Stack(8).Attributes.SetBool("cottageindustry:smoked", true);
            Pickup();
            Check(taken?.Item == smokedRed && inv[8].Empty, "Pickup repairs a previously labeled slab once");
            inv[8].Itemstack = new ItemStack(poultry);
            Stack(8).Attributes.SetBool("cottageindustry:smoked", true);
            Pickup();
            Check(taken?.Item == portions["poultry"] && inv[8].Empty, "Pickup converts previously labeled poultry");
            inv[8].Itemstack = new ItemStack(poultry);
            Stack(8).Attributes.SetDouble("cottageindustry:smokehours", 23);
            Pickup();
            Check(taken?.Item == poultry && taken.Attributes.GetDouble("cottageindustry:smokehours") == 23,
                "Unfinished poultry retains its original progress on pickup");
            items.Remove(smokedRed);
            Check(Smoke(red) == null, "Missing smoked variant preserves the original fallback");
        }
        finally { environment.UnpatchAll(environment.Id); }
    }
}
