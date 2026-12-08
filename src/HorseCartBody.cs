using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed class HorseCartBody(Entity cart)
{
    private readonly Cuboidf bounds = new();
    private readonly CollisionTester clearance = new();
    private readonly Vec3d origin = new();
    private float? lastYaw;

    private (double X, double Z) AxleOffset(Entity horse, float yaw)
    {
        bool slim = cart.Code.Path.Contains("-slimcart-");
        double scale = horse.Properties.Client.Size;
        double rise = HorseCartBehavior.TugHeight * scale - HorseCartBehavior.GripHeight;
        double length = HorseCartBehavior.ShaftLength;
        double reach = Math.Sqrt(Math.Max(0, length * length - rise * rise))
            + (slim ? HorseCartBehavior.SlimGripForward : HorseCartBehavior.WideGripForward)
            - HorseCartBehavior.TugForward * scale;
        double lateral = slim ? HorseCartBehavior.SlimGripX : 0;
        var (sin, cos) = Math.SinCos(yaw);
        return (-reach * sin - lateral * cos, -reach * cos + lateral * sin);
    }

    // Native terrain physics takes an axis-aligned box relative to the horse.
    // Its extent includes the space occupied by the shafts between the two entities.
    private Cuboidf SetBounds(Entity horse, float yaw)
    {
        var (x, z) = AxleOffset(horse, yaw);
        var front = horse.CollisionBox;
        var rear = cart.CollisionBox;
        return bounds.Set(Math.Min(front.X1, (float)x + rear.X1), Math.Min(front.Y1, rear.Y1),
            Math.Min(front.Z1, (float)z + rear.Z1), Math.Max(front.X2, (float)x + rear.X2),
            Math.Max(front.Y2, rear.Y2), Math.Max(front.Z2, (float)z + rear.Z2));
    }

    internal bool TryPlaceForHitch(Entity horse)
    {
        var pos = horse.Pos;
        if (clearance.IsColliding(horse.World.BlockAccessor, SetBounds(horse, pos.Yaw), pos.XYZ, false)) return false;
        lastYaw = pos.Yaw;
        PlaceCart(horse);
        return true;
    }

    private void ConstrainTurn(Entity horse, EntityPos pos)
    {
        float start = lastYaw ?? cart.Pos.Yaw;
        float turn = GameMath.AngleRadDistance(start, pos.Yaw);
        if (Math.Abs(turn) > .00001f)
        {
            // The axle sweeps an arc even when the horse turns in place.
            int steps = (int)Math.Ceiling(Math.Abs(turn) / (Math.PI / 36));
            origin.Set(pos.X, pos.InternalY, pos.Z);
            for (int i = 1; i <= steps; i++)
            {
                float yaw = start + turn * i / steps;
                if (!clearance.IsColliding(horse.World.BlockAccessor, SetBounds(horse, yaw), origin, false)) continue;
                pos.Yaw = start + turn * (i - 1) / steps;
                break;
            }
        }
        lastYaw = pos.Yaw;
    }

    internal void PlaceCart(Entity horse)
    {
        var pos = horse.Pos;
        ConstrainTurn(horse, pos);
        var (x, z) = AxleOffset(horse, pos.Yaw);
        cart.Pos.SetPos(pos.X + x, pos.Y, pos.Z + z);
        cart.Pos.Yaw = pos.Yaw;
        cart.Pos.Motion.Set(0, 0, 0);
    }

    internal readonly record struct PhysicsState(Cuboidf Box, Cuboidf OriginBox, float StepHeight);

    internal static bool BeforePhysics(EntityBehaviorControlledPhysics __instance, EntityPos pos, bool remote,
        out PhysicsState __state)
    {
        __state = default;
        var entity = __instance.entity;
        if (remote || entity.Code?.Domain is not ("equusferus" or "cartwrightscaravan")) return true;
        if (entity.WatchedAttributes.GetLong(HorseCartBehavior.HorseId) != 0)
        {
            // The horse drives the cart pose. Independent gravity would move the axle between ticks.
            pos.Motion.Set(0, 0, 0);
            return false;
        }
        long id = entity.WatchedAttributes.GetLong(HorseCartBehavior.CartId);
        if (id == 0 || entity.World.GetEntityById(id) is not { } cart ||
            cart.WatchedAttributes.GetLong(HorseCartBehavior.HorseId) != entity.EntityId ||
            cart.GetBehavior<HorseCartBehavior>() is not { } hitch) return true;

        hitch.Body.ConstrainTurn(entity, pos);
        __state = new(entity.CollisionBox, entity.OriginCollisionBox, __instance.StepHeight);
        entity.CollisionBox = entity.OriginCollisionBox = hitch.Body.SetBounds(entity, pos.Yaw);
        if (cart.GetBehavior<EntityBehaviorControlledPhysics>() is { } cartPhysics)
            __instance.StepHeight = Math.Min(__instance.StepHeight, cartPhysics.StepHeight);
        return true;
    }

    internal static void RestorePhysics(EntityBehaviorControlledPhysics __instance, PhysicsState __state)
    {
        if (__state.Box == null) return;
        __instance.entity.CollisionBox = __state.Box;
        __instance.entity.OriginCollisionBox = __state.OriginBox;
        __instance.StepHeight = __state.StepHeight;
    }
}
