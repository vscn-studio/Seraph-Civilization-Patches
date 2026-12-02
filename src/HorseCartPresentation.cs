using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed class HorseCartPresentation : IRenderer
{
    internal const string WheelClip = "vsscpmodtowheels";
    private readonly AnimationMetaData wheels = new AnimationMetaData {
        Code = WheelClip, Animation = WheelClip, AnimationSpeed = 0, ClientSide = true,
        BlendMode = EnumAnimationBlendMode.Add, EaseInSpeed = 100
    }.Init();
    private readonly ICoreClientAPI api;
    private readonly Entity cart;
    private double lastX, lastZ, turns;
    public double RenderOrder => 0.41;
    public int RenderRange => 96;

    public HorseCartPresentation(ICoreClientAPI api, Entity cart)
    {
        this.api = api;
        this.cart = cart;
        lastX = cart.Pos.X;
        lastZ = cart.Pos.Z;
        api.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "vsscpmod-horse-cart");
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        var pos = cart.Pos;
        double dx = pos.X - lastX, dz = pos.Z - lastZ;
        lastX = pos.X; lastZ = pos.Z;
        if (pos.Dimension != api.World.Player.Entity.Pos.Dimension ||
            pos.SquareDistanceTo(api.World.Player.Entity.Pos) > RenderRange * RenderRange) return;
        var horse = HorseCartBehavior.LinkedHorse(cart);
        if (horse == null || horse.Pos.Dimension != pos.Dimension || pos.SquareDistanceTo(horse.Pos) > 144) return;
        if (dx * dx + dz * dz < 16)
        {
            turns += (dx * Math.Sin(pos.Yaw) + dz * Math.Cos(pos.Yaw)) / (2 * Math.PI * .48);
            turns -= Math.Floor(turns);
        }
        var manager = cart.AnimManager;
        if (manager?.Animator?.GetAnimationState(WheelClip) is { } state)
        {
            manager.StartAnimation(wheels);
            // Progress() skips easing for a paused clip. Its phase and weight
            // both belong to the distance-driven wheel pose.
            state.BlendedWeight = state.EasingFactor = 1;
            state.CurrentFrame = (float)(turns * state.Animation.QuantityFrames);
        }
    }

    public void Dispose()
    {
        api.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
        wheels.AnimationSpeed = 1;
        cart.AnimManager?.StopAnimation(WheelClip);
    }
}

public sealed class HitchedCartRenderer(Entity cart, ICoreClientAPI api) : EntityShapeRenderer(cart, api)
{
    private readonly Matrixf anchorMatrix = new();

    private readonly Matrixf shaftMatrix = new();
    private readonly Matrixf hitchedCartMatrix = new();
    private readonly Matrixf shadowMatrix = new();

    public override void DoRender3DOpaqueBatched(float dt, bool isShadowPass)
    {
        var original = ModelMat;
        var mesh = PrepareHitch(isShadowPass);
        try
        {
            if (mesh != null) ModelMat = hitchedCartMatrix.Values;
            base.DoRender3DOpaqueBatched(dt, isShadowPass);
            if (mesh != null) DrawShaft(isShadowPass, mesh);
        }
        finally { ModelMat = original; }
    }

    private MultiTextureMeshRef? PrepareHitch(bool isShadowPass)
    {
        if (entity.WatchedAttributes.GetLong(HorseCartBehavior.HorseId) == 0 ||
            HorseCartBehavior.LinkedHorse(entity) is not { } horse || horse.Pos.Dimension != entity.Pos.Dimension ||
            horse.WatchedAttributes.GetLong(HorseCartBehavior.CartId) != entity.EntityId ||
            horse.Properties.Client.Renderer is not EntityShapeRenderer horseModel ||
            horse.AnimManager?.Animator?.GetAttachmentPointPose(HorseHitchBehavior.Blanket) is not { } blanket ||
            entity.AnimManager?.Animator?.GetAttachmentPointPose("MainGripAP") is not { } grip) return null;

        // Both model matrices have been prepared in the preceding unbatched pass.
        // At the frustum edge the horse may have skipped that pass.
        if (!(isShadowPass ? horse.IsShadowRendered : horse.IsRendered))
            horseModel.loadModelMatrix(horse, 0, isShadowPass);
        var tug = Point(horseModel.ModelMat, blanket, HorseCartBehavior.TugX, HorseCartBehavior.TugY, HorseCartBehavior.TugZ);
        var handle = Point(ModelMat, grip, 0, 0, 0);
        if (HorseHitchBehavior.BlanketSlot(horse)?.Itemstack?.Item is not { Code: { Domain: "vsscpmod", Path: "carriageshaft" } } item ||
            !SetShaftPose(tug, handle)) return null;
        return capi.TesselatorManager.GetDefaultItemMeshRef(item);
    }

    private void DrawShaft(bool isShadowPass, MultiTextureMeshRef mesh)
    {
        var render = capi.Render;
        var previous = render.CurrentActiveShader;
        previous.Stop();
        IShaderProgram? shader = null;
        try
        {
            if (isShadowPass)
            {
                shader = capi.Shader.GetProgram((int)(render.UseSSBOs ? EnumShaderProgram.Chunkshadowmap_NoSSBOs : EnumShaderProgram.Chunkshadowmap));
                shader.Use();
                shadowMatrix.Set(render.CurrentProjectionMatrix).Mul(render.CurrentModelviewMatrix).Mul(shaftMatrix);
                shader.UniformMatrix("mvpMatrix", shadowMatrix.Values);
                shader.Uniform("origin", 0f, 0f, 0f);
            }
            else
            {
                var pos = entity.Pos.AsBlockPos;
                shader = render.PreparedStandardShader(pos.X, pos.InternalY, pos.Z);
                shader.UniformMatrix("modelMatrix", shaftMatrix.Values);
                shader.UniformMatrix("viewMatrix", render.CameraMatrixOriginf);
            }
            render.RenderMultiTextureMesh(mesh, isShadowPass ? "tex2d" : "tex");
        }
        finally { shader?.Stop(); previous.Use(); }
    }

    private bool SetShaftPose(FastVec3f tug, FastVec3f handle)
    {
        float x = handle.X - tug.X, y = handle.Y - tug.Y, z = handle.Z - tug.Z;
        float horizontal = MathF.Sqrt(x*x + z*z);
        if (!float.IsFinite(horizontal) || !float.IsFinite(y)) return false;
        float dx = horizontal > .0001f ? x / horizontal : -MathF.Sin(entity.Pos.Yaw);
        float dz = horizontal > .0001f ? z / horizontal : -MathF.Cos(entity.Pos.Yaw);
        float length = HorseCartBehavior.ShaftLength;
        float rise = Math.Clamp(y, -length, length);
        float reach = MathF.Sqrt(MathF.Max(0, length*length - rise*rise));

        // Project the interpolated grip onto the fixed-length constraint while
        // preserving wheel height whenever the pins can reach.
        var m = hitchedCartMatrix.Set(ModelMat).Values;
        m[12] += reach * dx - x;
        m[13] += rise - y;
        m[14] += reach * dz - z;
        shaftMatrix.Identity().Translate(tug.X, tug.Y, tug.Z)
            .RotateY(MathF.Atan2(-dz, dx)).RotateZ(MathF.Atan2(rise, reach))
            .RotateZ(MathF.Atan2(HorseCartBehavior.TugY, HorseCartBehavior.BarX - HorseCartBehavior.TugX))
            .Translate(-HorseCartBehavior.TugX / 16, -HorseCartBehavior.TugY / 16, -HorseCartBehavior.TugZ / 16);
        return true;
    }

    private FastVec3f Point(float[] model, AttachmentPointAndPose point, float x, float y, float z)
    {
        var ap = point.AttachPoint;
        var m = anchorMatrix.Set(model).Mul(point.AnimModelMatrix)
            .Translate((ap.PosX + x) / 16, (ap.PosY + y) / 16, (ap.PosZ + z) / 16);
        return new FastVec3f(m.Values[12], m.Values[13], m.Values[14]);
    }
}
