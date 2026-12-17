using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace SeraphCivilizationPatches;

public sealed class QuarryDragRenderer(Entity entity, ICoreClientAPI api) : EntityRenderer(entity, api)
{
    private readonly EntityQuarryDrag load = (EntityQuarryDrag)entity;
    private readonly ItemSlot slot = new DummySlot();
    private readonly Matrixf model = new();

    public override void DoRender3DOpaque(float dt, bool isShadowPass)
    {
        if (load.Slab?.Collectible == null || capi.World.Player?.Entity?.CameraPos is not { } camera) return;
        slot.Itemstack = load.Slab;
        // Stone Quarry builds its own content-dependent, full-size block mesh.
        // Ignore the dropped-item transform (scale, bobbing and random rotation).
        var info = capi.Render.GetItemStackRenderInfo(slot, EnumItemRenderTarget.Ground, dt);
        if (info.ModelRef == null) return;
        model.Identity().Translate(entity.Pos.X - camera.X, entity.Pos.InternalY - camera.Y, entity.Pos.Z - camera.Z);
        var slabModel = model.Translate(load.MeshOffset.X, load.MeshOffset.Y, load.MeshOffset.Z);
        var programs = QuarryLoadShaders.Current;
        var shader = programs?.Get(isShadowPass);
        var previousShader = capi.Render.CurrentActiveShader;
        // Keep the original renderer as a fallback for unsupported graphics
        // drivers. Never leave a different shader active in the engine's pass.
        bool custom = shader != null;
        if (isShadowPass && !custom)
        {
            SetShadowMatrix(slabModel);
            previousShader.Uniform("origin", 0f, 0f, 0f);
            capi.Render.RenderMultiTextureMesh(info.ModelRef, "tex2d");
            return;
        }
        previousShader?.Stop();
        shader ??= capi.Render.StandardShader;
        try
        {
            shader.Use();
            programs?.Prepare(shader, load, isShadowPass);
            shader.UniformMatrix("modelMatrix", slabModel.Values);
            if (isShadowPass)
            {
                capi.Render.RenderMultiTextureMesh(info.ModelRef, "tex2d");
                return;
            }
            if (!custom) shader.Uniform("normalShaded", 1);
            shader.Uniform("alphaTest", info.AlphaTest);
            capi.Render.RenderMultiTextureMesh(info.ModelRef, "tex");
        }
        finally { shader.Stop(); previousShader?.Use(); }
    }

    private void SetShadowMatrix(Matrixf matrix)
    {
        var mvp = Mat4f.Mul(new float[16], capi.Render.CurrentModelviewMatrix, matrix.Values);
        Mat4f.Mul(mvp, capi.Render.CurrentProjectionMatrix, mvp);
        capi.Render.CurrentActiveShader.UniformMatrix("mvpMatrix", mvp);
    }

    // Stone Quarry owns the shared slab mesh.
    public override void Dispose() { }
}
