using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

static class JauntArmorChecks
{
    public static void Run(string dll)
    {
        var armorType = Assembly.LoadFrom(Path.GetFullPath(dll)).GetType("Jaunt.Behaviors.EntityBehaviorJauntArmor", true)!;
        var fix = typeof(SeraphCivilizationPatchesSystem).Assembly.GetType("SeraphCivilizationPatches.JauntArmorCompatibility", true)!;
        var create = AccessTools.Method(fix, "TryCreate");
        bool enabled = false;
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name == "IsModEnabled" && (string?)a![0] == "jaunt" && enabled);
        var registry = Proxy.Create<IClassRegistryAPI>((_, _) => null);
        var logger = Proxy.Create<ILogger>((m, a) => {
            if (m.Name == "Warning") Console.WriteLine((string)a![0]!, (object[])a[1]!);
            return null;
        });
        ICoreAPI Api(EnumAppSide side)
        {
            var world = Proxy.Create<IWorldAccessor>((m, _) => m.Name == "get_Side" ? side : null);
            return Proxy.Create<ICoreAPI>((m, _) => m.Name switch {
                "get_World" => world, "get_Side" => side, "get_ModLoader" => loader,
                "get_Logger" => logger, "get_ClassRegistry" => registry, _ => null
            });
        }
        var client = Api(EnumAppSide.Client);
        var server = Api(EnumAppSide.Server);
        if (create.Invoke(null, [client]) != null) throw new Exception("Disabled Jaunt was patched.");

        (EntityBehavior Armor, InventoryGeneric Slots) Mount(ICoreAPI api)
        {
            var mount = new EntityAgent { Api = api, World = api.World };
            AccessTools.Property(typeof(Entity), "Properties").SetValue(mount, new EntityProperties {
                Client = new([], new()) { Behaviors = [] }, Server = new([], new()) { Behaviors = [] }
            });
            var accessories = new EntityBehaviorRideableAccessories(mount);
            var slots = new InventoryGeneric(6, "wearables-test", api);
            AccessTools.Field(typeof(EntityBehaviorAttachable), "inv").SetValue(accessories, slots);
            mount.AddBehavior(accessories);
            slots[0].Itemstack = new ItemStack(new Item { Attributes = null });
            return ((EntityBehavior)Activator.CreateInstance(armorType, mount)!, slots);
        }
        float Hit(EntityBehavior armor, EnumDamageType type = EnumDamageType.BluntAttack)
        {
            float damage = 8;
            armor.OnEntityReceiveDamage(new DamageSource { SourceEntity = new EntityAgent(), Type = type }, ref damage);
            return damage;
        }
        var original = Mount(client);
        try
        {
            Hit(original.Armor);
            throw new Exception("Expected unpatched Jaunt to fail on missing Attributes.");
        }
        catch (NullReferenceException ex) when (ex.TargetSite?.DeclaringType == armorType)
        {
            Console.WriteLine("PASS: reproduced Jaunt armor null reference before patching.");
        }

        enabled = true;
        using var host = (IDisposable?)create.Invoke(null, [server]) ?? throw new Exception("Jaunt server patch failed.");
        using var local = (IDisposable?)create.Invoke(null, [client]) ?? throw new Exception("Jaunt client patch failed.");
        foreach (var api in new[] { client, server })
        {
            var (armor, slots) = Mount(api);
            slots[1].Itemstack = new ItemStack();
            slots[2].Itemstack = new ItemStack(new Item { Attributes = new JsonObject(new JObject()) });
            ((ItemSlot[])AccessTools.Field(typeof(InventoryGeneric), "slots").GetValue(slots)!)[3] = null!;
            if (Hit(armor) != 8 || slots.IsDirty) throw new Exception("Invalid equipment changed damage or inventory.");
            var item = new Item { Durability = 100, Attributes = new JsonObject(new JObject {
                ["isMountArmor"] = true, ["damageReduction"] = 0.5f
            }) };
            var stack = slots[5].Itemstack = new ItemStack(item);
            if (Hit(armor, EnumDamageType.Heal) != 8 || slots.IsDirty) throw new Exception("Healing consumed armor.");
            if (Hit(armor) != 4 || item.GetRemainingDurability(stack) != 96 || !slots.DirtySlots.SetEquals([5]))
                throw new Exception("Valid armor after incomplete slots must retain damage, durability and slot tracking.");
            slots[5].Itemstack = null;
            slots.DirtySlots.Clear();
            if (Hit(armor) != 8 || slots.IsDirty) throw new Exception("Removed armor still affects damage.");
            Console.WriteLine($"PASS: {api.Side} Jaunt skips incomplete slots and applies valid armor.");
            if (api.Side == EnumAppSide.Client) local.Dispose();
        }
        host.Dispose();
        if (Harmony.HasAnyPatches("vsscpmod.jaunt-armor")) throw new Exception("Jaunt armor patch leaked after disposal.");
    }
}
