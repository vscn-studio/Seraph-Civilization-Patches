using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using static PlacementChecks;

static class PackInteractionChecks
{
    public static void Run(string mods)
    {
        Assembly Load(string name)
        {
            using var archive = ZipFile.OpenRead(Directory.GetFiles(mods, name + "-*.zip").Single());
            using var file = archive.GetEntry(name + ".dll")!.Open();
            using var bytes = new MemoryStream();
            file.CopyTo(bytes);
            bytes.Position = 0;
            return AssemblyLoadContext.Default.LoadFromStream(bytes);
        }
        Carcasses(Load("Butchering"));
        var library = Load("CarryOnLib");
        Ships(mods, library, Load("CarryOn"));
    }

    private sealed class Knife : ItemKnife
    {
        public override float GetKnifeHarvestingSpeed(ItemSlot slot) => 1;
    }

    private static void Carcasses(Assembly mod)
    {
        var env = new PlacementChecks();
        var system = mod.GetType("Butchering.src.system.ButcheringSystem", true)!;
        env.Butchering = Activator.CreateInstance(system);
        var config = system.GetField("Config")!;
        config.SetValue(env.Butchering, Activator.CreateInstance(config.FieldType));
        env.Butcherable = mod.GetType("Butchering.src.common.entitybehavior.EntityBehaviorButcherable", true);
        var field = new Harmony("vsscpmod.tests.butchering");
        mod.GetType("Butchering.src.system.HarvestablePatch")!.GetMethod("Patch")!.Invoke(null, [field]);
        using var owner = (IDisposable)AccessTools.Method(Patch("GroundCarcassCompatibility"), "TryCreate").Invoke(null, [env.Api])!;
        using var placement = (IDisposable)AccessTools.Method(Patch("PlacementCompatibility"), "Install").Invoke(null, null)!;
        var carcass = (Item)Activator.CreateInstance(mod.GetType("Butchering.src.common.item.ItemButcherable", true)!)!;
        carcass.Code = new("butchering:deadchicken-female-1-dead");
        carcass.VariantStrict["state"] = "dead";
        carcass.ItemId = 3;
        env.Storable(carcass, "SingleCenter");
        var bone = new Item { Code = new("game:bone"), ItemId = 4, MaxStackSize = 64 };
        env.Items.Add(bone.Id, bone);
        env.SetApi(bone);
        var animal = new EntityAgent { Api = env.Api, World = env.World, Code = new("game:chicken-hen"), Alive = false };
        var json = JsonObject.FromJson("""{"code":"harvestable","duration":3,"drops":[{"type":"item","code":"game:bone","quantity":{"avg":10,"var":0}}]}""");
        var properties = new EntityProperties { Server = new([json], new()) };
        AccessTools.Property(typeof(Entity), "Properties").SetValue(animal, properties);
        var harvest = new EntityBehaviorHarvestable(animal);
        harvest.Initialize(properties, json);
        animal.AddBehavior(harvest);
        var pickup = (EntityBehavior)Activator.CreateInstance(env.Butcherable!, animal)!;
        pickup.Initialize(properties, JsonObject.FromJson("""{"item":"butchering:deadchicken-female-1-dead"}"""));
        var handling = EnumHandling.PassThrough;
        pickup.OnInteract(env.Player.Entity, env.Hand, new Vec3d(), EnumInteractMode.Interact, ref handling);
        var stack = env.Drops.Single();
        env.Drops.Clear();
        Check(stack.Attributes.GetTreeAttribute("vsscpmodHarvest")?.GetFloat("duration") == 3 &&
            stack.Attributes.HasAttribute("AnimalDrops"), "Butchering pickup preserves original drops and duration");
        stack.Attributes.SetItemstack("harvestableinventory-0", new(bone, 2));
        var legacy = stack.Clone();
        legacy.Attributes.RemoveAttribute("vsscpmodHarvest");
        env.Hand.Itemstack = stack;
        Check(env.Ground.CreateStorage(env.World, env.Selection, env.Player) && env.Hand.Empty, "picked up animal goes into real ground storage");
        var hit = env.Selection.Clone();
        hit.Position = env.Pile!.Pos;
        var knife = new Knife { ItemId = 5, Code = new("game:knife-flint"), Tool = EnumTool.Knife, Durability = 100 };
        env.Storable(knife, "WallHalves");
        env.Hand.Itemstack = new(knife);
        var lookup = AccessTools.Method(typeof(ItemKnife), "getIHarvestable");
        IHarvestable? Target() => (IHarvestable?)lookup.Invoke(null, [env.Player.Entity, hit, null, null]);
        foreach (string state in new[] { "bledout", "skinned", "rotten" })
        {
            carcass.VariantStrict["state"] = state;
            Check(Target() == null, state + " is excluded");
        }
        carcass.VariantStrict["state"] = "dead";
        var target = Target()!;
        env.Allowed = false;
        Check(!target.IsHarvestable(env.Hand, env.Player.Entity), "claimed carcass cannot be harvested");
        env.Allowed = true;
        var hand = EnumHandHandling.NotHandled;
        knife.OnHeldInteractStart(env.Hand, env.Player.Entity, hit, null!, true, ref hand);
        Check(hand == EnumHandHandling.PreventDefault && target.IsHarvestable(env.Hand, env.Player.Entity), "knife takes priority over putting down the knife");
        knife.OnHeldInteractStop(1, env.Hand, env.Player.Entity, hit, null!);
        Check(env.Pile != null && env.Drops.Count == 0 && knife.GetRemainingDurability(env.Hand.Itemstack!) == 100, "short knife use costs nothing");
        knife.OnHeldInteractStop(3, env.Hand, env.Player.Entity, hit, null!);
        target.SetHarvested(env.Player);
        Check(env.Pile == null && env.Drops.Select(x => x.StackSize).SequenceEqual([5, 2]) &&
            knife.GetRemainingDurability(env.Hand.Itemstack!) == 97, "field rate, extra inventory and durability applied just once");
        env.Hand.Itemstack = legacy;
        Check(env.Ground.CreateStorage(env.World, env.Selection, env.Player), "place a pre-patch carcass");
        env.Hand.Itemstack = new(knife);
        knife.OnHeldInteractStop(5, env.Hand, env.Player.Entity, hit, null!);
        Check(env.Pile == null && env.Drops.Select(x => x.StackSize).SequenceEqual([5, 2, 5, 2]), "legacy saved drops still work");
        field.UnpatchAll(field.Id);
    }

    private sealed class Boat : EntityAgent
    {
        internal Boat(PlacementChecks env, EntityProperties properties)
        {
            Properties = properties;
            Code = properties.Code;
            Api = env.Api;
            World = env.World;
        }
        public override string GetName() => "test ship";
    }

    private static void Ships(string mods, Assembly library, Assembly carry)
    {
        using var zip = ZipFile.OpenRead(Directory.GetFiles(mods, "Shipwright*.zip").Single());
        var env = new PlacementChecks();
        using var owner = (IDisposable)AccessTools.Method(Patch("QuarryShipCompatibility"), "TryCreate").Invoke(null, [env.Api])!;
        var crate = new BlockCrate { BlockId = 40, Code = new("game:crate"), Attributes = JsonObject.FromJson("{}"),
            Props = new CrateProperties { DefaultType = "wood-oak", Properties = new() { ["*"] = new() { QuantitySlots = 20 } } } };
        env.SetApi(crate);
        env.Blocks[crate.Id] = crate;
        var behavior = new CollectibleBehaviorBoatableCrate(crate);
        behavior.OnLoaded(env.Api);
        crate.CollectibleBehaviors = [behavior];
        crate.BlockBehaviors = [(BlockBehavior)Activator.CreateInstance(carry.GetType("CarryOn.Common.Behaviors.BlockBehaviorCarryable", true)!, crate)!];
        var item = new Item { ItemId = 41, MaxStackSize = 64, Code = new("game:firewood") };
        env.Items[item.Id] = item;
        env.SetApi(item);
        var handler = carry.GetType("CarryOn.Common.Behaviors.EntityBehaviorAttachableCarryable", true)!;
        var manager = AccessTools.Field(handler, "carryManager");
        object? carried = null;
        object? Manage(MethodInfo m, object?[]? args)
        {
            if (m.Name == "RemoveCarried") carried = null;
            if (m.Name == "SetCarried") carried = args![1];
            return m.Name == "GetCarried" ? carried : null;
        }
        manager.SetValue(null, typeof(Proxy).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Single(m => m.Name == "Create").MakeGenericMethod(manager.FieldType).Invoke(null, [(System.Func<MethodInfo, object?[]?, object?>)Manage]));
        var carriedType = library.GetType("CarryOn.API.Common.Models.CarriedBlock", true)!;
        object Hands(bool filled)
        {
            var tree = new TreeAttribute();
            tree.SetString("type", "wood-oak");
            var inventory = tree.GetOrAddTreeAttribute("inventory");
            inventory.SetInt("qslots", 20);
            var slots = inventory.GetOrAddTreeAttribute("slots");
            if (filled) slots.SetItemstack("6", new ItemStack(item, 13));
            var ctor = carriedType.GetConstructors().Single(c => c.GetParameters().Length == 3);
            return ctor.Invoke([Enum.ToObject(ctor.GetParameters()[0].ParameterType, 0), new ItemStack(crate), tree]);
        }
        foreach (var name in new[] { "faering", "catboat", "drakkar" })
        {
            using var reader = new StreamReader(zip.GetEntry("assets/shipwright/entities/nonliving/" + name + ".json")!.Open());
            var json = JsonObject.FromJson(reader.ReadToEnd());
            var settings = json["behaviorConfigs"]["rideableaccessories"];
            var props = new EntityProperties { Code = new("shipwright:boat-" + name + "-oak"),
                Client = new(json["client"]["behaviors"].AsArray()!, new() { ["rideableaccessories"] = settings }),
                Server = new(json["server"]["behaviors"].AsArray()!, new() { ["rideableaccessories"] = settings }) };
            env.Types.Add(props);
            for (int n = 0; n < 2; n++) AccessTools.Method(Patch("ShipCrateCompatibility"), "CompleteBehaviors").Invoke(null, [env.Api]);
            foreach (var side in new EntitySidedProperties[] { props.Client, props.Server })
                Check(side.BehaviorsAsJsonObj.Count(b => b["code"].AsString() == "carryon:attachablecarryable") == 1, name + " loads Carry On once");
            var boat = new Boat(env, props);
            var cargo = new EntityBehaviorRideableAccessories(boat);
            boat.AddBehavior(cargo);
            cargo.Initialize(props, settings);
            int index = Enumerable.Range(0, cargo.Inventory.Count).First(i => ((ItemSlotWearable)cargo.Inventory[i]).canHoldWearableCodes.Contains("crate"));
            var handlerInstance = Activator.CreateInstance(handler, boat);
            bool Transfer(string operation)
            {
                object?[] args = [boat, index, env.Player, env.Api, null];
                bool ok = (bool)handler.GetMethod(operation)!.Invoke(handlerInstance, args)!;
                return ok;
            }
            var slot = cargo.Inventory[index];
            foreach (bool full in new[] { true, false })
            {
                carried = Hands(full);
                var original = carried;
                cargo.Inventory.PutLocked = true;
                Check(!Transfer("TryAttach") && carried == original && slot.Empty, name + " failed attachment retains carried crate");
                cargo.Inventory.PutLocked = false;
                Check(Transfer("TryAttach") && carried == null && !slot.Empty, name + " attaches carried crate, filled=" + full);
                void Deposit(bool bulk)
                {
                    env.Player.Entity.Controls.ShiftKey = true;
                    env.Player.Entity.Controls.CtrlKey = bulk;
                    env.Player.Entity.Controls.Sprint = bulk;
                    var handled = EnumHandling.PassThrough;
                    behavior.OnInteract(slot, index + 1, boat, env.Player.Entity, new Vec3d(), EnumInteractMode.Interact, ref handled, cargo.storeInv);
                    Check(handled == EnumHandling.PreventDefault, name + " crate interaction consumes click");
                }
                env.Hand.Itemstack = new(item, 5);
                Deposit(false);
                Check(env.Hand.StackSize == 4, name + " accepts a single item");
                cargo.storeInv();
                using var saved = new MemoryStream();
                boat.WatchedAttributes.ToBytes(new BinaryWriter(saved));
                saved.Position = 0;
                boat.WatchedAttributes.FromBytes(new BinaryReader(saved));
                cargo.FromBytes(false);
                Deposit(true);
                var contents = behavior.GetContents(slot.Itemstack!, env.World);
                Check(env.Hand.Empty && contents.Length == 20 && contents.Sum(x => x?.StackSize ?? 0) == (full ? 18 : 5), name + " accepts bulk deposit with Ctrl bound to sprint");
                env.Hand.Itemstack = new ItemStack(new Item { ItemId = 42, Code = new("game:flint") });
                Deposit(false);
                Check(env.Hand.StackSize == 1, name + " preserves single-item crate restrictions");
                env.Hand.Itemstack = null;
                env.Player.Entity.Controls.ShiftKey = false;
                var result = EnumHandling.PassThrough;
                behavior.OnInteract(slot, index + 1, boat, env.Player.Entity, new Vec3d(), EnumInteractMode.Interact, ref result, cargo.storeInv);
                Check(env.Drops.Single().StackSize == 1 && env.Drops.Single().Id == item.Id, name + " withdrawal returns one stored item");
                env.Drops.Clear();
                Check(Transfer("TryDetach") && slot.Empty && carried != null, name + " detaches to hands");
                var data = (ITreeAttribute)carriedType.GetProperty("BlockEntityData")!.GetValue(carried)!;
                var inv = data.GetTreeAttribute("inventory");
                Check(inv.GetInt("qslots") == 20 && inv.GetTreeAttribute("slots").Values.Sum(v => (v.GetValue() as ItemStack)?.StackSize ?? 0) == (full ? 17 : 4), name + " preserves items and capacity on unload");
            }
        }
    }
}
