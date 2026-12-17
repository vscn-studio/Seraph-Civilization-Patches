using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SeraphCivilizationPatches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

static class QuarryRecoveryChecks
{
    public static void Run(string root, ICoreAPI originalApi, IPlayer owner, System.Func<int, int, ItemStack> makeSlab)
    {
        int count = 0;
        Lang.AvailableLanguages["en"] = Proxy.Create<ITranslationService>((m, a) => m.Name switch {
            "HasTranslation" => true, "Get" => a![0], _ => null });
        Lang.ChangeLanguage("en");
        void Check(bool value, string message) { if (!value) throw new Exception("FAIL: " + message); count++; Console.WriteLine("PASS: " + message); }
        var patcher = new Harmony("vsscpmod.tests.quarrydrag");
        var player = owner.Entity;
        var oldWorld = player.World; var oldApi = player.Api;
        var oldPos = player.Pos.Copy(); var oldControls = new EntityControls(); oldControls.SetFrom(player.Controls);
        var oldWalk = player.Controls.WalkVector.Clone();
        var quarry = Assembly.LoadFrom(Path.Combine(root, "tests/dependencies/quarry/StoneQuarry.dll"));
        var nativeSlab = (Block)Activator.CreateInstance(quarry.GetType("StoneQuarry.BlockStoneSlab")!)!;
        nativeSlab.BlockId = 77; nativeSlab.Code = new("stonequarry:stoneslab-medium-west"); nativeSlab.MaxStackSize = 16;
        nativeSlab.Variant = new(new Dictionary<string, string> { ["side"] = "west", ["size"] = "medium" });
        var multi = new BlockBehaviorMultiblock(nativeSlab);
        multi.Initialize(new JsonObject(JObject.Parse("""{"sizex":1,"sizey":1,"sizez":2,"cposition":{"x":0,"y":0,"z":1}}""")));
        nativeSlab.BlockBehaviors = [multi]; nativeSlab.CollectibleBehaviors = [multi];
        var proxy = new BlockMultiblock { BlockId = 78, Code = new("game:multiblock-monolithic-0-0-n1"), OffsetInv = new(0, 0, 1) };
        var air = new Block { Code = new("game:air"), Replaceable = 10000, BlockId = 0, SideSolid = new(0), CollisionBoxes = [], SelectionBoxes = [] };
        var floor = new Block { Code = new("game:stone"), BlockId = 79, CollisionBoxes = [new(0, 0, 0, 1, 1, 1)], SelectionBoxes = [new(0, 0, 0, 1, 1, 1)] };
        var rope = new ItemRope { Code = new("game:rope"), ItemId = 80, MaxStackSize = 64 };
        var chain = new Item { Code = new("vsrestraints:ironchain"), ItemId = 81, MaxStackSize = 64 };
        var wheel = new Item { Code = new("cartwrightscaravan:cartsmisc-wheelsmall"), ItemId = 82, MaxStackSize = 64 };
        var solidWheel = new Item { Code = new("cartwrightscaravan:cartsmisc-wheelsolid"), ItemId = 85, MaxStackSize = 64 };
        var spokedWheel = new Item { Code = new("cartwrightscaravan:cartsmisc-wheelspoked"), ItemId = 86, MaxStackSize = 64 };
        Item[] wheels = [wheel, solidWheel, spokedWheel];
        var map = new Dictionary<BlockPos, Block>();
        var entities = new Dictionary<long, Entity>();
        var received = new List<ItemStack>();
        BlockEntity? be = null;
        ItemStack expectedContent = null!;
        long now = 0, nextId = 100;
        bool access = true, loaded = true;
        var chunk = Proxy.Create<IWorldChunk>((_, _) => null);
        var properties = new EntityProperties { Code = new("vsscpmod:quarrydrag"), Class = "VsscpmodQuarryDrag",
            Client = new([], new()) { Behaviors = [] }, Server = new([], new()) { Behaviors = [] } };
        ICoreAPI api = null!; IWorldAccessor world = null!;
        var blocks = Proxy.Create<IBlockAccessor>((m, a) => m.Name switch {
            "GetBlock" => a!.Length > 1 && a[1] is int layer && layer == BlockLayersAccess.Fluid ? air : Get((BlockPos)a[0]!),
            "WalkBlocks" => Walk(a!), "GetChunkAtBlockPos" => loaded ? chunk : null,
            "GetBlockRaw" => Get(new((int)a![0]!, (int)a[1]!, (int)a[2]!)),
            "GetBlockEntity" => be?.Pos == (BlockPos)a![0]! ? be : null,
            "SetBlock" => Set((int)a![0]!, (BlockPos)a[1]!), _ => null });
        var claims = Proxy.Create<ILandClaimAPI>((m, _) => m.Name == "TryAccess" ? access : null);
        world = Proxy.Create<IWorldAccessor>((m, a) => m.Name switch {
            "get_Api" => api, "get_BlockAccessor" => blocks, "get_ClassRegistry" => originalApi.ClassRegistry,
            "get_Claims" => claims, "get_ElapsedMilliseconds" => now,
            "PlayerByUid" => owner,
            "GetEntityType" => properties, "GetEntityById" => entities.GetValueOrDefault((long)a![0]!),
            "SpawnEntity" => Spawn((EntityQuarryDrag)a![0]!),
            "GetEntitiesAround" => entities.Values.Where(e => e.Alive).ToArray(),
            "GetBlock" => a![0] is int id ? id switch { 77 => nativeSlab, 78 => proxy, 79 => floor, _ => originalApi.World.GetBlock(id) }
                : ((AssetLocation)a[0]!).Path.StartsWith("multiblock-") ? proxy
                : ((AssetLocation)a[0]!).Path == "rock-granite" ? originalApi.World.GetBlock(3)
                : ((AssetLocation)a[0]!).Domain == "stonequarry" ? nativeSlab : originalApi.World.GetBlock((AssetLocation)a[0]!),
            "GetItem" => a![0] is int iid ? iid == 80 ? rope : iid == 81 ? chain : wheels.FirstOrDefault(w => w.ItemId == iid) ?? originalApi.World.GetItem(iid)
                : (AssetLocation)a[0]! == rope.Code ? rope : (AssetLocation)a[0]! == chain.Code ? chain : wheels.FirstOrDefault(w => w.Code == (AssetLocation)a[0]!),
            _ => m.Invoke(originalApi.World, a) });
        api = Proxy.Create<ICoreAPI>((m, a) => m.Name switch {
            "get_World" => world, "get_ClassRegistry" => originalApi.ClassRegistry, _ => m.Invoke(originalApi, a) });
        foreach (var col in new CollectibleObject[] { nativeSlab, rope, chain, wheel, solidWheel, spokedWheel }) AccessTools.Field(typeof(CollectibleObject), "api").SetValue(col, api);
        try
        {
            // Replace engine-only initialization/networking; exercise the real
            // dispatcher, native Quarry serialization, block placement and entity saves.
            patcher.Patch(AccessTools.Method(typeof(Entity), nameof(Entity.Initialize)), prefix: Hook(nameof(Initialize)));
            patcher.Patch(AccessTools.Method(owner.GetType(), "SendIngameError"), prefix: Hook(nameof(Skip)));
            Given = received;
            Right = new DummySlot(); Left = new DummySlot();
            patcher.Patch(AccessTools.PropertyGetter(typeof(EntityPlayer), nameof(EntityPlayer.RightHandItemSlot)), prefix: Hook(nameof(HandRight)));
            patcher.Patch(AccessTools.PropertyGetter(typeof(EntityPlayer), nameof(EntityPlayer.LeftHandItemSlot)), prefix: Hook(nameof(HandLeft)));
            patcher.Patch(AccessTools.Method(typeof(EntityPlayer), nameof(EntityPlayer.TryGiveItemStack)), prefix: Hook(nameof(Give)));
            player.World = world; player.Api = api;
            player.WatchedAttributes.SetString("playerUID", "quarry-drag-test");
            player.Pos.SetPos(10.5, 20, 11);
            Check(!Harmony.GetAllPatchedMethods().Any(method =>
                Harmony.GetPatchInfo(method)?.Owners.Contains("vsscpmod.quarry-drag") == true),
                "legacy recovery installs no dragging, collision or drop-prevention hooks");
            var groundType = Assembly.Load("VintagestoryLib").GetType("Vintagestory.Common.InventoryPlayerGround")!;
            var ground = (InventoryBase)Activator.CreateInstance(groundType, "ground", "quarry-drag-test", api)!;
            var source = new DummySlot(makeSlab(64, 1));
            foreach (int amount in new[] { 0, 1, 64, 224 })
            {
                source.Itemstack = makeSlab(amount, 1);
                var handling = EnumHandling.PassThrough;
                source.Itemstack.Collectible.OnHeldDropped(world, owner, source, 1, ref handling);
                Check(handling == EnumHandling.PassThrough && source.StackSize == 1, "native slab drop remains available: " + amount);
                Check(ground[0].CanHold(source) && ground[0].CanTakeFrom(source),
                    "normal inventory transfer remains available: " + amount);
            }
            var container = new ItemStack(new Item { Code = new("game:bag"), ItemId = 90 });
            container.Attributes.GetOrAddTreeAttribute("contents").SetItemstack("0", makeSlab(64, 1));
            Check(container.Attributes.GetTreeAttribute("contents")!.GetItemstack("0")?.Collectible.Code?.Domain == "stonequarry",
                "container-held quarry slabs remain unaffected");
            source.Itemstack = makeSlab(64, 1); player.Alive = false;
            var deathHandling = EnumHandling.PassThrough;
            source.Itemstack.Collectible.OnHeldDropped(world, owner, source, 1, ref deathHandling);
            Check(deathHandling == EnumHandling.PassThrough && source.StackSize == 1, "native death drop remains possible");
            player.Alive = true;

            var controller = new BlockPos(10, 20, 10);
            var target = new BlockSelection { Position = new(10, 20, 9), Face = BlockFacing.UP };
            Check(!Harmony.GetAllPatchedMethods().Any(method =>
                Harmony.GetPatchInfo(method)?.Owners.Contains("vsscpmod.quarry-drag") == true),
                "no slab drag hooks on terrain collision, picking or held interactions");
            Check(typeof(EntityQuarryDrag).Assembly.GetType("SeraphCivilizationPatches.QuarryDragCompatibility") == null,
                "no chain binding or drag collision implementation");
            // Recreate the watched attributes written by the old release, then save and load
            // with the game's entity serializer before checking how a player can recover them.
            foreach (var wheelItem in wheels.Cast<Item?>().Append(null))
            foreach (var materialItem in new Item?[] { null, chain, rope })
            {
                ResetSlab();
                var oldLoad = new EntityQuarryDrag { Code = properties.Code };
                oldLoad.Pos.SetPos(10.5, 20, 10);
                oldLoad.WatchedAttributes.SetItemstack("slab", new ItemStack(nativeSlab) { Attributes = expectedContent.Attributes.Clone() });
                ItemStack? oldWheels = null;
                if (wheelItem != null)
                {
                    oldWheels = new ItemStack(wheelItem, 4);
                    oldWheels.Attributes.SetString("wheel-owner", "fixture");
                    oldLoad.WatchedAttributes.SetItemstack("wheels", oldWheels);
                }
                ItemStack? oldBinding = materialItem == null ? null : new ItemStack(materialItem);
                if (oldBinding != null)
                {
                    oldBinding.Attributes.SetInt("vschain-length", 12);
                    oldLoad.WatchedAttributes.SetItemstack("binding", oldBinding);
                }
                oldLoad.WatchedAttributes.SetString("holder", player.PlayerUID);
                using var stream = new MemoryStream();
                oldLoad.ToBytes(new BinaryWriter(stream), false); stream.Position = 0;
                var restored = new EntityQuarryDrag(); restored.FromBytes(new BinaryReader(stream), false);
                Spawn(restored); Set(0, controller);
                restored.OnGround = true;
                player.Pos.SetPos(12, 20, 10);
                Check(!restored.WatchedAttributes.HasAttribute("holder") &&
                    restored.GetInteractionHelp(null!, null!, null!).Single().ActionLangCode == "vsscpmod:quarry-drag-place",
                    "only placement is offered for old loads");
                player.Controls.Sneak = false;
                restored.OnInteract(player, new DummySlot(), new(), EnumInteractMode.Interact);
                Check(restored.Alive && !restored.WatchedAttributes.HasAttribute("holder") && received.Count == 0,
                    "right-click cannot resume dragging or consume a legacy load");
                player.Controls.Sneak = true;
                access = false;
                restored.OnInteract(player, new DummySlot(), new(), EnumInteractMode.Interact);
                Check(restored.Alive && received.Count == 0, "claim denial preserves the load");
                access = true;
                map[new(10, 19, 9)] = air;
                restored.OnInteract(player, new DummySlot(), new(), EnumInteractMode.Interact);
                Check(restored.Alive && received.Count == 0, "missing support prevents recovery");
                map.Remove(new(10, 19, 9));
                map[target.Position.Copy()] = floor;
                restored.OnInteract(player, new DummySlot(), new(), EnumInteractMode.Interact);
                Check(restored.Alive && received.Count == 0
                    && restored.WatchedAttributes.GetItemstack("wheels")?.StackSize == oldWheels?.StackSize,
                    "blocked placement keeps the old slab and its materials in the world");
                map.Remove(target.Position);
                restored.OnInteract(player, new DummySlot(), new(), EnumInteractMode.Interact);
                restored.OnInteract(player, new DummySlot(), new(), EnumInteractMode.Interact); // repeated input
                Check(!restored.Alive && Get(controller) == nativeSlab && Get(target.Position) == proxy
                    && nativeSlab.OnPickBlock(world, controller).Attributes.Equals(world, expectedContent.Attributes)
                    && received.Count == (oldBinding == null ? 0 : 1) + (oldWheels == null ? 0 : 1)
                    && (oldWheels == null || received.Any(item => item.Collectible == wheelItem && item.StackSize == 4 && item.Attributes.Equals(world, oldWheels.Attributes)))
                    && (oldBinding == null || received.Any(item => item.Collectible == materialItem && item.StackSize == 1
                        && item.Attributes.Equals(world, oldBinding.Attributes))),
                    "placing a legacy slab restores rocks and refunds its exact wheel stack and binding: " + wheelItem?.Code);
                player.Controls.Sneak = false;
            }

            Console.WriteLine($"Quarry recovery: {count} checks passed.");
        }
        finally
        {
            foreach (var e in entities.Values.OfType<EntityQuarryDrag>()) e.OnEntityDespawn(new() { Reason = EnumDespawnReason.Unload });
            player.World = oldWorld; player.Api = oldApi; player.Pos.SetFrom(oldPos); player.Controls.SetFrom(oldControls); player.Controls.WalkVector.Set(oldWalk);
            patcher.UnpatchAll(patcher.Id);
        }

        object? Walk(object?[] a)
        {
            var min = (BlockPos)a[0]!; var max = (BlockPos)a[1]!;
            var visit = (Action<Block, int, int, int>)a[2]!;
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++) visit(Get(new(x, y, z, min.dimension)), x, y, z);
            return null;
        }
        Block Get(BlockPos pos) => map.GetValueOrDefault(pos) ?? (pos.Y == 19 ? floor : air);
        object? Set(int id, BlockPos pos)
        {
            Block previous = Get(pos);
            map[pos.Copy()] = id == 77 ? nativeSlab : id == 78 ? proxy : air;
            if (previous == nativeSlab && id == 0) { nativeSlab.OnBlockRemoved(world, pos); be = null; }
            if (id == 77)
            {
                be = (BlockEntity)Activator.CreateInstance(quarry.GetType("StoneQuarry.BEStoneSlab")!)!;
                be.Block = nativeSlab; be.Pos = pos.Copy(); be.Initialize(api);
                nativeSlab.OnBlockPlaced(world, pos);
            }
            return null;
        }
        void ResetSlab()
        {
            entities.Clear(); received.Clear(); map.Clear();
            Set(77, new(10, 20, 10));
            var content = makeSlab(64, 1);
            AccessTools.Method(be!.GetType(), "ContentFromAttributes").Invoke(be, [content.Attributes.Clone(), world]);
            expectedContent = nativeSlab.OnPickBlock(world, new(10, 20, 10)).Clone();
            player.Pos.SetPos(10.5, 20, 11); now += 100;
        }
        object? Spawn(EntityQuarryDrag entity)
        {
            entity.EntityId = nextId++; entity.Initialize(properties, api, 0); entities.Add(entity.EntityId, entity);
            return null;
        }
    }
    private static ItemSlot Right = new DummySlot(), Left = new DummySlot();
    private static bool HandRight(ref ItemSlot __result) { __result = Right; return false; }
    private static bool HandLeft(ref ItemSlot __result) { __result = Left; return false; }
    private static List<ItemStack> Given = [];
    private static HarmonyMethod Hook(string method) => new(typeof(QuarryRecoveryChecks), method);
    private static bool Skip() => false;
    private static bool Give(ItemStack itemstack, ref bool __result) { Given.Add(itemstack.Clone()); __result = true; return false; }
    private static bool Initialize(Entity __instance, EntityProperties properties, ICoreAPI api)
    {
        if (__instance is not EntityQuarryDrag) return true;
        __instance.Api = api; __instance.World = api.World;
        AccessTools.Property(typeof(Entity), "Properties").SetValue(__instance, properties);
        return false;
    }
}
