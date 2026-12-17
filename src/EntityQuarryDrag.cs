using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

/// <summary>Recovery only for loads serialized by older versions.</summary>
public sealed class EntityQuarryDrag : Entity
{
    private ItemStack? slab;
    private bool placing;
    public ItemStack? Slab => slab;
    public float Width { get; private set; } = 1;
    public float Depth { get; private set; } = 1;
    public float Height { get; private set; } = 1;
    public Vec3d MeshOffset { get; private set; } = new(-.5, 0, -.5);
    private Vec3i controllerOffset = new();

    public override void Initialize(EntityProperties properties, ICoreAPI api, long chunkindex3d)
    {
        slab = WatchedAttributes.GetItemstack("slab");
        slab?.ResolveBlockOrItem(api.World);
        var material = WatchedAttributes.GetItemstack("binding");
        material?.ResolveBlockOrItem(api.World);
        // Old loads keep their exact wheel stack until the slab is placed.
        WatchedAttributes.GetItemstack("wheels")?.ResolveBlockOrItem(api.World);
        base.Initialize(properties, api, chunkindex3d);
        UpdateBounds();
        if (api.Side == EnumAppSide.Server)
        {
            WatchedAttributes.RemoveAttribute("holder");
            Pos.Motion.X = Pos.Motion.Z = 0;
        }
    }

    private void UpdateBounds()
    {
        if (QuarryShipCargoBehavior.IsSlab(slab))
        {
            var cells = Cells(slab!.Block, new BlockPos(0));
            Width = cells.Max(p => p.X) - cells.Min(p => p.X) + 1;
            Depth = cells.Max(p => p.Z) - cells.Min(p => p.Z) + 1;
            Height = cells.Max(p => p.Y) - cells.Min(p => p.Y) + 1;
            controllerOffset.Set(-cells.Min(p => p.X), -cells.Min(p => p.Y), -cells.Min(p => p.Z));
            MeshOffset = new(controllerOffset.X - Width / 2, controllerOffset.Y, controllerOffset.Z - Depth / 2);
            SelectionBox = new(-Width / 2, 0, -Depth / 2, Width / 2, Height, Depth / 2);
            OriginSelectionBox = SelectionBox.Clone();
            CollisionBox = new(-Width / 2 + .025f, 0, -Depth / 2 + .025f, Width / 2 - .025f, Height - .025f, Depth / 2 - .025f);
            OriginCollisionBox = CollisionBox.Clone();
        }
    }
    public override bool ReceiveDamage(DamageSource damageSource, float damage) => false;
    public override bool CanCollect(Entity byEntity) => false;
    public override string GetName() => Lang.Get("vsscpmod:quarry-drag-name");
    public override string GetInfoText() =>
        Lang.Get("vsscpmod:quarry-drag-info", QuarryCarryCompatibility.CountBlocks(slab));

    public override WorldInteraction[] GetInteractionHelp(IClientWorldAccessor world, EntitySelection es, IClientPlayer player) =>
        [new() { ActionLangCode = "vsscpmod:quarry-drag-place", MouseButton = EnumMouseButton.Right, HotKeyCode = "shift" }];

    public override void OnInteract(EntityAgent byEntity, ItemSlot itemslot, Vec3d hitPosition, EnumInteractMode mode)
    {
        if (mode != EnumInteractMode.Interact || byEntity is not EntityPlayer player || !player.Alive
            || !Alive || !player.Controls.Sneak || player.MountedOn != null || World.Side != EnumAppSide.Server || placing
            || player.Pos.Dimension != Pos.Dimension || player.Pos.XYZ.DistanceTo(Pos.XYZ) > 6) return;
        if (player.RightHandItemSlot?.Empty == false || player.LeftHandItemSlot?.Empty == false || !itemslot.Empty)
        { QuarryCarryCompatibility.Error(player, "quarry-drag-empty-hands"); return; }
        if (!CanAccess(player, Pos.XYZ)) { QuarryCarryCompatibility.Error(player, "quarry-drag-protected"); return; }
        Place(player);
    }

    private static List<BlockPos> Cells(Block block, BlockPos controller)
    {
        var cells = new List<BlockPos>();
        if (block.GetBehavior<BlockBehaviorMultiblock>() is { } multi)
            multi.IterateOverEach(controller, pos => { cells.Add(pos.Copy()); return true; });
        else cells.Add(controller.Copy());
        return cells;
    }

    private bool Access(IPlayer player, IEnumerable<BlockPos> cells) =>
        cells.All(cell => World.BlockAccessor.GetChunkAtBlockPos(cell) != null
            && World.Claims.TryAccess(player, cell, EnumBlockAccessFlags.BuildOrBreak));

    private bool CanAccess(EntityPlayer player, Vec3d center)
    {
        BlockPos origin = new((int)Math.Floor(center.X + CollisionBox.X1 + .001), (int)Math.Floor(center.Y + .025),
            (int)Math.Floor(center.Z + CollisionBox.Z1 + .001), Pos.Dimension);
        var cells = new List<BlockPos>();
        for (int x = origin.X; x <= (int)Math.Floor(center.X + CollisionBox.X2 - .001); x++)
        for (int y = origin.Y; y <= (int)Math.Floor(center.Y + CollisionBox.Y2 - .001); y++)
        for (int z = origin.Z; z <= (int)Math.Floor(center.Z + CollisionBox.Z2 - .001); z++)
            cells.Add(new(x, y, z, Pos.Dimension));
        return Access(player.Player, cells);
    }

    private void Place(EntityPlayer player)
    {
        if (!QuarryShipCargoBehavior.IsSlab(slab) || !OnGround) { QuarryCarryCompatibility.Error(player, "quarry-drag-ground"); return; }
        Block block = slab!.Block;
        var pos = new BlockPos((int)Math.Round(Pos.X - Width / 2) + controllerOffset.X,
            (int)Math.Round(Pos.Y) + controllerOffset.Y, (int)Math.Round(Pos.Z - Depth / 2) + controllerOffset.Z, Pos.Dimension);
        var cells = Cells(block, pos);
        if (!Access(player.Player, cells)
            || cells.Any(p => !World.BlockAccessor.GetBlock(p).IsReplacableBy(block)))
        { QuarryCarryCompatibility.Error(player, "quarry-drag-no-space"); return; }
        // Each bottom cell needs support; don't restore a floating multiblock.
        if (cells.Where(p => p.Y == cells.Min(c => c.Y)).Any(p =>
            World.BlockAccessor.GetBlock(p.DownCopy()).GetCollisionBoxes(World.BlockAccessor, p.DownCopy())
                ?.Any(box => box.Y2 >= .999f && box.X1 <= .5f && box.X2 >= .5f && box.Z1 <= .5f && box.Z2 >= .5f) != true))
        { QuarryCarryCompatibility.Error(player, "quarry-drag-ground"); return; }
        // CanPlaceBlock's native entity collision check would hit this load itself.
        // Check every *other* entity before calling DoPlaceBlock directly.
        Vec3d center = new(pos.X - controllerOffset.X + Width / 2, pos.Y - controllerOffset.Y, pos.Z - controllerOffset.Z + Depth / 2);
        if (World.GetEntitiesAround(center, 5, 5).Any(e => e != this && e.IsInteractable
            && e.Pos.Dimension == Pos.Dimension && e.CollisionBox != null
            && e.CollisionBox.ToDouble().Translate(e.Pos.XYZ).Intersects(new Cuboidd(-Width / 2, 0, -Depth / 2,
                Width / 2, Height, Depth / 2).Translate(center))))
        { QuarryCarryCompatibility.Error(player, "quarry-drag-no-space"); return; }
        placing = true;
        try
        {
            var selection = new BlockSelection { Position = pos, Face = BlockFacing.UP, HitPosition = new(.5, 0, .5) };
            if (!block.DoPlaceBlock(World, player.Player, selection, slab.Clone()))
            { QuarryCarryCompatibility.Error(player, "quarry-drag-no-space"); return; }
            ItemStack? binding = WatchedAttributes.GetItemstack("binding")?.Clone();
            ItemStack? wheels = WatchedAttributes.GetItemstack("wheels")?.Clone();
            Die(EnumDespawnReason.Removed);
            if (binding != null && !player.TryGiveItemStack(binding)) World.SpawnItemEntity(binding, player.Pos.XYZ);
            if (wheels != null && !player.TryGiveItemStack(wheels)) World.SpawnItemEntity(wheels, player.Pos.XYZ);
        }
        finally { placing = false; }
    }
}
