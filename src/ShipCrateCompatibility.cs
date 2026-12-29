using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal static class ShipCrateCompatibility
{
    private const string CarryCode = "carryon:attachablecarryable";

    // Shipwright 1.5.1 includes Faering crate points but omits that boat from
    // its Carry On patch. Check the final definitions on both sides of a save.
    internal static void CompleteBehaviors(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled("carryon") || !api.ModLoader.IsModEnabled("shipwright") ||
            api.ClassRegistry.GetEntityBehaviorClass(CarryCode) == null) return;
        foreach (var type in api.World.EntityTypes)
        {
            if (type.Code is not { Domain: "shipwright" } code || !code.Path.StartsWith("boat-", StringComparison.Ordinal)) continue;
            AddIfMissing(type.Client);
            AddIfMissing(type.Server);
        }
    }

    private static void AddIfMissing(EntitySidedProperties? side)
    {
        if (side?.BehaviorsAsJsonObj is not { } behaviors ||
            behaviors.Any(b => b["code"].AsString() == CarryCode)) return;
        var slots = behaviors.FirstOrDefault(b => b["code"].AsString() == "rideableaccessories")?["wearableSlots"].AsArray();
        if (slots?.Any(s => s["forCategoryCodes"].AsArray<string>()?.Contains("crate") == true) != true) return;
        side.BehaviorsAsJsonObj = [.. behaviors, JsonObject.FromJson("""{"code":"carryon:attachablecarryable"}""")];
    }

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CollectibleBehaviorBoatableCrate), nameof(CollectibleBehaviorBoatableCrate.OnInteract)),
            prefix: new(typeof(ShipCrateCompatibility), nameof(BeforeInteract)),
            transpiler: new(typeof(ShipCrateCompatibility), nameof(UseInteractionKeys)));
    }

    // Carry On converts only occupied block slots. HeldBag instead expects
    // slot-0 through slot-(capacity-1), including explicit empty entries.
    internal static void CompleteSlots(ItemStack stack)
    {
        if (stack.Block is not BlockCrate crate || stack.Attributes.GetTreeAttribute("backpack") is not { } bag) return;
        var slots = bag.GetOrAddTreeAttribute("slots");
        int count = crate.Props[stack.Attributes.GetString("type", crate.Props.DefaultType)].QuantitySlots;
        for (int i = 0; i < count; i++)
        {
            string key = "slot-" + i;
            if (!slots.HasAttribute(key)) slots[key] = new ItemstackAttribute(null);
        }
    }

    private static bool BeforeInteract(CollectibleBehaviorBoatableCrate __instance, ItemSlot bagSlot, ref int slotIndex,
        Entity onEntity, EntityAgent byEntity, EnumInteractMode mode, ref EnumHandling handled)
    {
        if (!QuarryShipCargoBehavior.IsShip(onEntity)) return true;
        if (mode != EnumInteractMode.Interact || byEntity is not EntityPlayer { Player: { } player } ||
            bagSlot.Itemstack is not { Block: BlockCrate } stack) return false;
        // A Ctrl click with empty hands belongs to attachment removal.
        bool depositing = byEntity.Controls.ShiftKey;
        CompleteSlots(stack);
        if (depositing && player.InventoryManager.ActiveHotbarSlot.Empty || !depositing && __instance.IsEmpty(stack)) return false;
        handled = EnumHandling.PreventDefault;
        // Vanilla passes a selection-box index here and an inventory index on
        // detach. They differ on ships. Rebuild the short-lived crate view from
        // this stack so a replacement crate never inherits the previous slots.
        slotIndex = bagSlot.Inventory.GetSlotId(bagSlot);
        if (slotIndex < 0) return false;
        ObjectCacheUtil.Delete(onEntity.Api, "att-cont-workspace-" + slotIndex + "-" + onEntity.EntityId + "-" + stack.Id);
        return true;
    }

    private static IEnumerable<CodeInstruction> UseInteractionKeys(IEnumerable<CodeInstruction> instructions)
    {
        var sprint = AccessTools.PropertyGetter(typeof(EntityControls), nameof(EntityControls.Sprint));
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (!instruction.Calls(sprint)) continue;
            yield return new(OpCodes.Ldarg_3);
            yield return new(OpCodes.Ldarg_S, (byte)4);
            yield return new(OpCodes.Call, AccessTools.Method(typeof(ShipCrateCompatibility), nameof(SkipInteraction)));
        }
    }

    // Sprint often shares Ctrl. It must not swallow Shift+Ctrl bulk deposits.
    private static bool SkipInteraction(bool sprint, Entity ship, EntityAgent actor) =>
        sprint && !(actor.Controls.ShiftKey && QuarryShipCargoBehavior.IsShip(ship));
}
