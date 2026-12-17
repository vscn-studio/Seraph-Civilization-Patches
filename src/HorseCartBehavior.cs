using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

public sealed class HorseCartBehavior(Entity vehicle) : EntityBehavior(vehicle)
{
    internal const string HorseId = "vsscpmodTowHorse";
    internal const string CartId = "vsscpmodTowedCart";
    internal const string DragId = "vsscpmodDraggedCart";
    private EntityPlayer? handler;
    private IServerPlayer? dragPlayer;
    private (long HorseId, string Reason)? lastHitchFailure;
    private const double HandDragSpeed = 3.5; // Blocks per second, independent of separation.
    internal HorseCartBody Body { get; } = new(vehicle);
    private long HitchedHorse => entity.WatchedAttributes.GetLong(HorseId);
    private HorseCartPresentation? presentation;
    private readonly EntityPos sweep = new();
    private Vec3d resolved = new();

    public override void AfterInitialized(bool onFirstSpawn)
    {
        if (entity.Api is not ICoreClientAPI) return;
        entity.WatchedAttributes.RegisterModifiedListener(HorseId, UpdatePresentation);
        UpdatePresentation();
    }

    private void UpdatePresentation()
    {
        if (HitchedHorse == 0) { presentation?.Dispose(); presentation = null; }
        else presentation ??= new HorseCartPresentation((ICoreClientAPI)entity.Api, entity);
    }

    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        EndDrag();
        entity.WatchedAttributes.UnregisterListener(UpdatePresentation);
        presentation?.Dispose();
        presentation = null;
    }

    internal static Entity? LinkedHorse(Entity cart) => cart.World.GetEntityById(cart.WatchedAttributes.GetLong(HorseId));

    public override string PropertyName() => "VsscpmodHorseCart";

    internal static string? SelectedPoint(Entity target, EntitySelection? selection)
    {
        if (selection?.Entity != target) return null;
        var boxes = target.GetBehavior<EntityBehaviorSelectionBoxes>()?.selectionBoxes;
        int i = selection.SelectionBoxIndex - 1;
        return boxes != null && i >= 0 && i < boxes.Length ? boxes[i]?.AttachPoint?.Code : null;
    }

    internal static bool CanUse(Entity target, EntityPlayer player) =>
        player.Alive && target.Alive && player.Pos.Dimension == target.Pos.Dimension &&
        player.Pos.SquareDistanceTo(target.Pos) <= 36 &&
        target.GetBehavior<EntityBehaviorOwnable>()?.IsOwner(player) != false &&
        target.World.Claims.TryAccess(player.Player, target.Pos.AsBlockPos, EnumBlockAccessFlags.Use);

    private static bool EmptyHands(EntityPlayer player) =>
        player.RightHandItemSlot?.Empty != false && player.LeftHandItemSlot?.Empty != false;

    internal static bool Gesture(EntityPlayer p, ItemSlot slot) => p.MountedOn == null && p.Controls.CtrlKey &&
        slot.Empty && EmptyHands(p);

    internal static bool BeforeCartRepulse(EntityBehaviorEllipsoidalRepulseAgents __instance, Entity e, ref bool __result)
    {
        var cart = __instance.entity;
        if (!QuarryShipCargoBehavior.IsCart(cart) || cart.GetBehavior<HorseCartBehavior>() == null) return true;
        // The cart is immovable to agents in Cartwrights. Suppress its outgoing impulse on its puller too.
        bool horse = e.Code?.Domain == "equusferus" && e.GetBehavior<HorseHitchBehavior>() != null;
        bool pulling = e is EntityPlayer p && (p.WatchedAttributes.GetLong(DragId) == cart.EntityId ||
            p.MountedOn?.Entity?.EntityId == cart.WatchedAttributes.GetLong(HorseId));
        if (!horse && !pulling) return true;
        __result = true; // Continue walking the nearby entities.
        return false;
    }

    internal static long DraggedCart(EntityPlayer p)
    {
        long id = p.WatchedAttributes.GetLong(DragId);
        if (id != 0 && p.World.Side == EnumAppSide.Server && p.World.GetEntityById(id)?.GetBehavior<HorseCartBehavior>()?.handler != p)
        {
            p.WatchedAttributes.RemoveAttribute(DragId);
            return 0;
        }
        return id;
    }

    public override void OnInteract(EntityAgent byEntity, ItemSlot itemslot, Vec3d hitPosition, EnumInteractMode mode, ref EnumHandling handled)
    {
        if (mode != EnumInteractMode.Interact || byEntity is not EntityPlayer p || !Gesture(p, itemslot) ||
            SelectedPoint(entity, p.Player?.CurrentEntitySelection) is not ("MainGripAP" or "RiderGripAP")) return;
        handled = EnumHandling.PreventSubsequent;
        if (entity.World.Side != EnumAppSide.Server || !p.Controls.RightMouseDown || !CanUse(entity, p)) return;
        if (HitchedHorse != 0)
        {
            var horse = LinkedHorse(entity);
            if (!p.Controls.ShiftKey || DraggedCart(p) != 0 || horse == null || !CanUse(horse, p)) return;
            Release(horse);
            Notify(p, "horse-cart-released");
            return;
        }
        if (p.Controls.ShiftKey) return;
        if (handler == p) return;
        if (handler != null || entity.GetInterface<IMountable>()?.Controller != null || DraggedCart(p) != 0)
        { Notify(p, "horse-cart-busy"); return; }
        if (p.Player is not IServerPlayer player) return;
        handler = p;
        dragPlayer = player;
        player.InWorldAction += OnDragInput;
        p.Controls.Sprint = false;
        p.WatchedAttributes.SetLong(DragId, entity.EntityId);
        Notify(p, "horse-cart-dragging");
    }

    private void EndDrag()
    {
        if (dragPlayer != null) dragPlayer.InWorldAction -= OnDragInput;
        dragPlayer = null;
        if (handler?.WatchedAttributes.GetLong(DragId) == entity.EntityId) handler.WatchedAttributes.RemoveAttribute(DragId);
        handler = null;
        lastHitchFailure = null;
    }

    private void OnDragInput(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (!on && action is EnumEntityAction.CtrlKey or EnumEntityAction.RightMouseDown) EndDrag();
    }

    internal void Attach(Entity horse, EntityPlayer p)
    {
        if (handler != p || !p.Controls.RightMouseDown || !p.Controls.CtrlKey ||
            HitchedHorse != 0 || horse.WatchedAttributes.GetLong(CartId) != 0 ||
            !CanUse(horse, p) || !CanUse(entity, p) || entity.GetInterface<IMountable>()?.Controller != null) return;
        if (HorseHitchBehavior.HasShaft(horse) != true)
        {
            ReportHitchFailure(horse, p, "horse-cart-need-shaft");
            return;
        }
        if (!Body.TryPlaceForHitch(horse))
        {
            ReportHitchFailure(horse, p, "horse-cart-need-space");
            return;
        }
        EndDrag();
        horse.WatchedAttributes.SetLong(CartId, entity.EntityId);
        entity.WatchedAttributes.SetLong(HorseId, horse.EntityId);
        Notify(p, "horse-cart-hitched");
    }

    private void ReportHitchFailure(Entity horse, EntityPlayer player, string reason)
    {
        if (lastHitchFailure == (horse.EntityId, reason)) return;
        Notify(player, reason);
        lastHitchFailure = (horse.EntityId, reason);
    }

    internal void DetachAtHorse(Entity horse, EntityPlayer p)
    {
        if (HitchedHorse != horse.EntityId || !CanUse(horse, p) || !CanUse(entity, p)) return;
        Release(horse);
        Notify(p, "horse-cart-released");
    }

    private static void Notify(EntityPlayer player, string key)
    {
        if (player.Player is IServerPlayer recipient)
            recipient.SendLocalisedMessage(GlobalConstants.GeneralChatGroup, "vsscpmod:" + key);
    }

    public override void OnGameTick(float dt)
    {
        if (entity.Api is ICoreClientAPI client)
        {
            if (client.World.Player?.Entity is { } local && local.WatchedAttributes.GetLong(DragId) == entity.EntityId &&
                local.Controls.CtrlKey && client.Input.InWorldMouseButton.Right) local.Controls.Sprint = false;
            if (HitchedHorse != 0 && client.World.Player?.Entity.MountedOn?.Entity is { } mount &&
                mount.EntityId == HitchedHorse && mount.WatchedAttributes.GetLong(CartId) == entity.EntityId)
                Body.PlaceCart(mount);
            return;
        }
        if (entity.World.Side != EnumAppSide.Server) return;
        if (handler is { } p)
        {
            if (!p.Controls.CtrlKey || !p.Controls.RightMouseDown || !p.Alive || p.MountedOn != null || !EmptyHands(p) ||
                p.Player is not IServerPlayer { ConnectionState: EnumClientState.Playing } ||
                p.Pos.Dimension != entity.Pos.Dimension || p.Pos.SquareDistanceTo(entity.Pos) > 36 ||
                entity.GetInterface<IMountable>()?.Controller != null) EndDrag();
            else
            {
                double x = p.Pos.X - entity.Pos.X, z = p.Pos.Z - entity.Pos.Z;
                double distance = Math.Sqrt(x*x + z*z);
                p.Controls.Sprint = false;
                if (distance > 1.3)
                {
                    double step = Math.Min(distance - 1.3, HandDragSpeed * Math.Clamp(dt, 0, .1)) / distance;
                    MoveTo(entity.Pos.X + x * step, entity.Pos.Z + z * step, (float)Math.Atan2(x, z));
                }
            }
        }
        if (HitchedHorse == 0) return;
        var horse = entity.World.GetEntityById(HitchedHorse);
        if (horse == null)
        {
            // Chunk load order is independent. Keep the link until both ends are present.
            return;
        }
        if (!horse.Alive || horse.WatchedAttributes.GetLong(CartId) != entity.EntityId ||
            horse.Pos.Dimension != entity.Pos.Dimension ||
            entity.GetInterface<IMountable>()?.Controller != null)
        {
            Release(horse);
            return;
        }
        if (HorseHitchBehavior.HasShaft(horse) == false) { Release(horse); return; }
        Body.PlaceCart(horse);
    }

    // Rest-pose coordinates measured from Equus BlanketAP and the two native MainGripAPs.
    internal const double WideGripForward = 1.25, SlimGripForward = 1.207164, SlimGripX = -.00036946;
    internal const double GripHeight = .7, TugForward = -.029956 - .1 / 16, TugHeight = 1.244163 + .125 / 16;
    // Local pixels of the midpoint between the tug bands, and the rear crossbar.
    internal const float TugX = .1f, TugY = .125f, TugZ = 5.0184f, BarX = 25.1f;
    internal static readonly float ShaftLength = MathF.Sqrt((BarX - TugX) * (BarX - TugX) + TugY * TugY) / 16;

    private void MoveTo(double targetX, double targetZ, float yaw)
    {
        var pos = entity.Pos;
        double dx = targetX - pos.X, dz = targetZ - pos.Z;
        int steps = (int)Math.Ceiling(Math.Sqrt(dx*dx + dz*dz) / .25);
        for (int i = 0; i < steps; i++) MoveAxle(dx / steps, dz / steps);
        pos.Yaw = yaw;
        pos.Motion.X = pos.Motion.Z = 0;
    }

    private void MoveAxle(double dx, double dz)
    {
        var pos = entity.Pos;
        var tester = entity.World.CollisionTester;
        sweep.SetFrom(pos);
        sweep.Motion.Set(dx, 0, dz);
        tester.ApplyTerrainCollision(entity, sweep, 1, ref resolved);
        double x = resolved.X, z = resolved.Z;
        if (entity.OnGround && (Math.Abs(x - pos.X - dx) > .001 || Math.Abs(z - pos.Z - dz) > .001))
        {
            // Sweep up, across and back down so a step cannot pass a low ceiling or wall.
            sweep.Motion.Set(0, 1.01, 0);
            tester.ApplyTerrainCollision(entity, sweep, 1, ref resolved);
            sweep.Y = resolved.Y;
            sweep.Motion.Set(dx, 0, dz);
            tester.ApplyTerrainCollision(entity, sweep, 1, ref resolved);
            if (Math.Abs(resolved.X - pos.X - dx) < .001 && Math.Abs(resolved.Z - pos.Z - dz) < .001)
            {
                sweep.SetPos(resolved);
                sweep.Motion.Set(0, pos.Y - sweep.Y, 0);
                tester.ApplyTerrainCollision(entity, sweep, 1, ref resolved);
                pos.SetPos(resolved);
                return;
            }
        }
        pos.X = x;
        pos.Z = z;
    }

    private void Release(Entity? horse)
    {
        if (horse?.WatchedAttributes.GetLong(CartId) == entity.EntityId) horse.WatchedAttributes.RemoveAttribute(CartId);
        entity.WatchedAttributes.RemoveAttribute(HorseId);
    }

    public override void OnEntityDeath(DamageSource damageSourceForDeath)
    {
        EndDrag();
        if (entity.World.Side == EnumAppSide.Server && HitchedHorse != 0) Release(entity.World.GetEntityById(HitchedHorse));
    }

    public override void GetInfoText(StringBuilder infotext)
    {
        if (HitchedHorse != 0) infotext.AppendLine(Lang.Get("vsscpmod:horse-cart-hitched"));
    }

    public override WorldInteraction[]? GetInteractionHelp(IClientWorldAccessor world, EntitySelection es, IClientPlayer player, ref EnumHandling handled)
    {
        if (player.Entity.MountedOn != null || SelectedPoint(entity, es) is not ("MainGripAP" or "RiderGripAP")) return null;
        string key = HitchedHorse != 0 ? "horse-cart-unhitch" : "horse-cart-grab";
        return [new() { ActionLangCode = "vsscpmod:" + key, MouseButton = EnumMouseButton.Right,
            HotKeyCodes = HitchedHorse != 0 ? ["ctrl", "shift"] : ["ctrl"], RequireFreeHand = true }];
    }
}
