using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

public sealed class HorseHitchBehavior(Entity horse) : EntityBehavior(horse)
{
    internal const string Blanket = "BlanketAP";
    public override string PropertyName() => "VsscpmodHorseHitch";
    private static bool Adult(Entity h) => h.Code?.Path is "horse-adult-male-ferus" or "horse-adult-female-ferus";
    public override void AfterInitialized(bool onFirstSpawn)
    {
        if (entity.Api is ICoreClientAPI)
            entity.WatchedAttributes.RegisterModifiedListener(HorseCartBehavior.CartId, entity.MarkShapeModified);
    }

    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        if (entity.Api is ICoreClientAPI)
            entity.WatchedAttributes.UnregisterListener(entity.MarkShapeModified);
    }

    public override void OnTesselation(ref Shape entityShape, string shapePathForLogging,
        ref bool shapeIsCloned, ref string[] willDeleteElements)
    {
        if (entity.Api is ICoreClientAPI && entity.WatchedAttributes.GetLong(HorseCartBehavior.CartId) != 0)
            willDeleteElements = [.. willDeleteElements ?? [], "CarriageShaft"];
    }

    internal static ItemSlot? BlanketSlot(Entity h)
    {
        var gear = h.GetBehavior<EntityBehaviorAttachable>();
        if (gear?.Inventory == null || h.GetBehavior<EntityBehaviorSelectionBoxes>() == null) return null;
        return gear.GetSlotConfigFromAPName(Blanket);
    }

    internal static bool? HasShaft(Entity horse)
    {
        var slot = BlanketSlot(horse);
        if (slot == null) return null;
        return slot.Itemstack?.Collectible.Code is { Domain: "vsscpmod", Path: "carriageshaft" };
    }

    public override void OnInteract(EntityAgent byEntity, ItemSlot itemslot, Vec3d hitPosition, EnumInteractMode mode, ref EnumHandling handled)
    {
        if (mode != EnumInteractMode.Interact || byEntity is not EntityPlayer p || !Adult(entity)) return;
        long attached = entity.WatchedAttributes.GetLong(HorseCartBehavior.CartId);
        long dragged = HorseCartBehavior.DraggedCart(p);
        if (HorseCartBehavior.SelectedPoint(entity, p.Player?.CurrentEntitySelection) != Blanket)
        {
            if (dragged != 0 && HorseCartBehavior.Gesture(p, itemslot)) handled = EnumHandling.PreventSubsequent;
            return;
        }
        if (attached == 0 && (dragged == 0 || !HorseCartBehavior.Gesture(p, itemslot))) return;
        handled = EnumHandling.PreventSubsequent;
        if (entity.World.Side != EnumAppSide.Server || !HorseCartBehavior.Gesture(p, itemslot) || !HorseCartBehavior.CanUse(entity, p)) return;
        if (attached != 0)
        {
            if (dragged != 0 || !p.Controls.ShiftKey) return;
            var cart = entity.World.GetEntityById(attached);
            if (cart == null || HorseCartBehavior.LinkedHorse(cart) != entity) entity.WatchedAttributes.RemoveAttribute(HorseCartBehavior.CartId);
            else cart.GetBehavior<HorseCartBehavior>()?.DetachAtHorse(entity, p);
        }
        else if (!p.Controls.ShiftKey) entity.World.GetEntityById(dragged)?.GetBehavior<HorseCartBehavior>()?.Attach(entity, p);
    }

    public override WorldInteraction[]? GetInteractionHelp(IClientWorldAccessor world, EntitySelection es, IClientPlayer player, ref EnumHandling handled)
    {
        if (!Adult(entity) || HorseCartBehavior.SelectedPoint(entity, es) != Blanket) return null;
        bool hitched = entity.WatchedAttributes.GetLong(HorseCartBehavior.CartId) != 0;
        if (!hitched && player.Entity.WatchedAttributes.GetLong(HorseCartBehavior.DragId) == 0) return null;
        handled = EnumHandling.PreventSubsequent;
        return [new() { ActionLangCode = hitched ? "vsscpmod:horse-cart-unhitch" : "vsscpmod:horse-cart-hitch",
            MouseButton = EnumMouseButton.Right, HotKeyCodes = hitched ? ["ctrl", "shift"] : ["ctrl"], RequireFreeHand = true }];
    }
}

internal sealed class HorseHitchSlot(InventoryBase inventory, string[] codes, Entity horse) : ItemSlotWearable(inventory, codes)
{
    private bool Reserved => horse.WatchedAttributes.GetLong(HorseCartBehavior.CartId) != 0;
    public override bool CanTake() => !Reserved && base.CanTake();
    public override bool CanHold(ItemSlot source) => !Reserved && base.CanHold(source);
    public override bool CanTakeFrom(ItemSlot source, EnumMergePriority priority = EnumMergePriority.AutoMerge) =>
        !Reserved && base.CanTakeFrom(source, priority);
    public override int GetRemainingSlotSpace(ItemStack stack) => Reserved ? 0 : base.GetRemainingSlotSpace(stack);
}
