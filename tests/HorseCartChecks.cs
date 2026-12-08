using System.IO.Compression;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Client;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Vintagestory.ServerMods.NoObf;
using Vintagestory.API.Server;

static class HorseCartChecks
{
    private sealed class Vehicle : EntityAgent
    {
        public Entity? Driver;
        public override T? GetInterface<T>() where T : class =>
            typeof(T) == typeof(IMountable) ? Proxy.Create<IMountable>((m, _) => m.Name == "get_Controller" ? Driver : null) as T : base.GetInterface<T>();
    }

    public static void Run(string root, string mods)
    {
        static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception(name);
            Console.WriteLine("PASS: " + name);
        }
        const string asset = "assets/cartwrightscaravan/entities/nonliving/cart.json";
        var assetDir = Path.Combine(root, "assets/vsscpmod");
        var item = JObject.Parse(File.ReadAllText(Path.Combine(assetDir, "itemtypes/carriageshaft.json")));
        var shaftItem = new Item { Code = new("vsscpmod:carriageshaft"), Attributes = new JsonObject(item["attributes"]!) };
        var wearable = IAttachableToEntity.FromCollectible(shaftItem)!;
        var shaftStack = new ItemStack(shaftItem);
        var basePath = wearable.GetAttachedShape(shaftStack, "middlebackunder-newferus")!.Base;
        var shaft = JObject.Parse(File.ReadAllText(Path.Combine(assetDir, "shapes", basePath.Path + ".json")));
        var shaftRoot = shaft["elements"]![0]!;
        var bar = shaftRoot.SelectTokens("$..children[*]").First(e => (string?)e["name"] == "Cross_Bar");
        float BarCoordinate(int axis) => shaftRoot["from"]![axis]!.Value<float>() +
            (bar["from"]![axis]!.Value<float>() + bar["to"]![axis]!.Value<float>()) / 2;
        var barOffset = new Vec4f(BarCoordinate(0) / 16, BarCoordinate(1) / 16, BarCoordinate(2) / 16, 1);
        var tugBand = shaftRoot.SelectTokens("$..children[*]").First(e => (string?)e["name"] == "L_Tug_Band");
        float TugCoordinate(int axis) => shaftRoot["from"]![axis]!.Value<float>() +
            (tugBand["from"]![axis]!.Value<float>() + tugBand["to"]![axis]!.Value<float>()) / 2;
        var tugOffset = new Vec4f(TugCoordinate(0)/16, TugCoordinate(1)/16, barOffset.Z, 1);
        Check(basePath.ToString() == (string?)item["shape"]!["base"], "equipped shafts and inventory use the supplied model");
        using (var pack = ZipFile.OpenRead(Path.Combine(mods, "Equus_ Wild Horses 2.0-1.0.6.zip")))
        using (var rr = new StreamReader(pack.GetEntry("assets/equusferus/shapes/entity/ferus/horseadult.json")!.Open()))
        {
            var sh = JObject.Parse(rr.ReadToEnd()).ToObject<Shape>()!;
            sh.CacheInvTransforms(); sh.ResolveAndFindJoints(Proxy.Create<ILogger>((_,_)=>null),"horse");
            var anim = new ClientAnimator(()=>1, sh.Animations,sh.Elements,sh.JointsById);
            anim.OnFrame(new(), .03f);
            Vec4f Point(string name) => anim.GetAttachmentPointPose(name).MulUncentered(
                new Matrixf().RotateY(GameMath.PIHALF).Translate(-.5, 0, -.5)).TransformVector(new Vec4f(0, 0, 0, 1));
            var blanket = Point("BlanketAP");
            Check(Math.Abs(blanket.X + .313650) < .001 && Math.Abs(blanket.Z + .029956) < .001 &&
                Math.Abs(blanket.Y - 1.244163) < .001, "installed horse blanket point locates the shafts");
            var tug = anim.GetAttachmentPointPose("BlanketAP").MulUncentered(
                new Matrixf().RotateY(GameMath.PIHALF).Translate(-.5, 0, -.5)).TransformVector(tugOffset);
            Check(Math.Abs(tug.X) < .001 && Math.Abs(tug.Y - 1.2519755) < .001 &&
                Math.Abs(tug.Z + .036206) < .001, "tug bands straddle the animated horse anchor");
            using var entityReader = new StreamReader(pack.GetEntry("assets/equusferus/entities/ferus/ferus.json")!.Open());
            var horseType = JObject.Parse(entityReader.ReadToEnd());
            var blanketSlot = horseType["behaviorConfigs"]!["rideableaccessories"]!["wearableSlots"]![1]!;
            var hitchPatches = JArray.Parse(File.ReadAllText(Path.Combine(assetDir, "patches/compatibility/equus-hitch.json")));
            var category = hitchPatches.First(p => p.Value<string>("path")!.EndsWith("/forCategoryCodes/-"));
            Check((string?)blanketSlot["attachmentPointCode"] == "BlanketAP" &&
                (string?)blanketSlot["stepParentTo"]![""]!["elementName"] == "BlanketStorage" &&
                (string?)category["value"] == wearable.GetCategoryCode(shaftStack), "horse blanket slot accepts and step-parents the shaft category");
        }
        using var zip = ZipFile.OpenRead(Path.Combine(mods, "Cartwrights Caravan-1.9.1.zip"));
        using var reader = new StreamReader(zip.GetEntry(asset)!.Open());
        var original = JObject.Parse(reader.ReadToEnd());
        var patched = (JObject)original.DeepClone();
        var patches = JArray.Parse(File.ReadAllText(Path.Combine(root, "assets/vsscpmod/patches/compatibility/equus-cart.json")));
        foreach (JObject patch in patches)
        {
            Check(patch.Value<string>("file") == "cartwrightscaravan:entities/nonliving/cart.json", "patch targets installed cart");
            var loader = new ModJsonPatchLoader();
            var operation = AccessTools.Method(typeof(ModJsonPatchLoader), "CreateOperation").Invoke(loader,
                [patch.ToObject<JsonPatch>(), new AssetLocation("vsscpmod:test"), 0, 0]);
            var documentType = typeof(ModJsonPatchLoader).Assembly.GetReferencedAssemblies()
                .Select(System.Reflection.Assembly.Load).Select(a => a.GetType("Tavis.PatchDocument")).First(t => t != null)!;
            var document = Activator.CreateInstance(documentType, operation)!;
            AccessTools.Method(documentType, "ApplyTo", [typeof(JToken)]).Invoke(document, [patched]);
        }
        foreach (string side in new[] { "client", "server" })
        {
            var behaviors = (JArray)patched[side]!["behaviors"]!;
            Check((string?)behaviors[0]["code"] == "VsscpmodHorseCart", side + " gestures precede native hand-pull interaction");
            behaviors.RemoveAt(0);
        }
        Check(JToken.DeepEquals(original, patched), "all original cargo, passengers, hand-pull controls and physics preserved");
        var wheelPatches = JArray.Parse(File.ReadAllText(Path.Combine(root, "assets/vsscpmod/patches/compatibility/equus-cart-wheels.json")));
        foreach (JObject patch in wheelPatches)
        {
            string target = "assets/" + patch.Value<string>("file")!.Replace(':', '/');
            using var shapeReader = new StreamReader(zip.GetEntry(target)!.Open());
            var shape = JObject.Parse(shapeReader.ReadToEnd());
            var clip = patch["value"]!;
            var names = shape["elements"]!.SelectTokens("$..name").Values<string>().ToHashSet();
            Check(clip["keyframes"]!.All(frame => ((JObject)frame["elements"]!).Properties().All(axle => names.Contains(axle.Name)))
                && shape.SelectTokens("$..attachmentpoints[*].code").Any(p => p.ToString() == "MainGripAP"),
                target + " has animated axles and a grip anchor");
            ((JArray)shape["animations"]!).Add(clip.DeepClone());
            var model = shape.ToObject<Shape>()!;
            model.CacheInvTransforms();
            model.ResolveAndFindJoints(Proxy.Create<ILogger>((_, _) => null), target);
            var animator = new ClientAnimator(() => 1, model.Animations, model.Elements, model.JointsById);
            var meta = new AnimationMetaData { Code = "vsscpmodtowheels", Animation = "vsscpmodtowheels", AnimationSpeed = 0, BlendMode = EnumAnimationBlendMode.Add }.Init();
            var active = new Dictionary<string, AnimationMetaData> { [meta.Code] = meta };
            animator.OnFrame(active, .03f);
            var wheelState = animator.GetAnimationState(meta.Code);
            wheelState.BlendedWeight = wheelState.EasingFactor = 1;
            animator.OnFrame(active, .03f);
            var grip = animator.GetAttachmentPointPose("MainGripAP").MulUncentered(
                new Matrixf().RotateY(GameMath.PIHALF).Translate(-.5, 0, -.5)).TransformVector(new Vec4f(0, 0, 0, 1));
            bool slim = target.Contains("slimcart");
            Check(Math.Abs(grip.X - (slim ? -.00036946 : 0)) < .001 && Math.Abs(grip.Y - .7) < .001 &&
                Math.Abs(grip.Z - (slim ? 1.207164 : 1.25)) < .001, target + " native grip sits below the horse tug bands");
            var axles = new[] { "FrontAxle", "BackAxle" }.Select(n => animator.GetPosebyName(n)).ToArray();
            var before = axles.Select(p => p.AnimModelMatrix.ToArray()).ToArray();
            wheelState.CurrentFrame = 15;
            animator.OnFrame(active, .03f);
            Check(axles.Select((p, i) => !p.AnimModelMatrix.SequenceEqual(before[i])).All(moved => moved),
                target + " native client animator rotates both axle matrices");
        }

        var horse = new Vehicle { EntityId = 1, Code = new("equusferus:horse-adult-female-ferus") };
        var cart = new Vehicle { EntityId = 2, Code = new("cartwrightscaravan:cart-basiccart-classic-oak") };
        var other = new Vehicle { EntityId = 3 };
        var rider = new EntityPlayer { EntityId = 4 };
        var entities = new Dictionary<long, Entity> { [1] = horse, [2] = cart, [3] = other };
        bool permitted = true;
        var claims = Proxy.Create<ILandClaimAPI>((m, _) => m.Name == "TryAccess" && permitted);
        var collisions = new CollisionTester();
        var air = new Block { CollisionBoxes = [] };
        var wall = new Block { CollisionBoxes = [new Cuboidf(0, 0, 0, 1, 1, 1)], CanStep = false };
        BlockPos? obstruction = null;
        var blocks = Proxy.Create<IBlockAccessor>((m, a) => {
            if (m.Name == "GetBlock" && a![0] is BlockPos p && p.Equals(obstruction)) return wall;
            if (m.Name == "WalkBlocks" && obstruction is { } b)
            {
                var min = (BlockPos)a![0]!;
                var max = (BlockPos)a[1]!;
                if (b.X >= min.X && b.X <= max.X && b.Y >= min.Y && b.Y <= max.Y && b.Z >= min.Z && b.Z <= max.Z)
                    ((Action<Block, int, int, int>)a[2]!)(wall, b.X, b.Y, b.Z);
            }
            return m.ReturnType == typeof(Block) ? air : null;
        });
        EntitySelection selection = new();
        var inventoryManager = Proxy.Create<IPlayerInventoryManager>((_, _) => null);
        OnEntityAction? input = null;
        var player = Proxy.Create<IServerPlayer>((m, args) => {
            if (m.Name == "add_InWorldAction") input += (OnEntityAction)args![0]!;
            if (m.Name == "remove_InWorldAction") input -= (OnEntityAction)args![0]!;
            return m.Name switch { "get_CurrentEntitySelection" => selection, "get_InventoryManager" => inventoryManager,
                "get_ConnectionState" => EnumClientState.Playing, _ => null };
        });
        var world = Proxy.Create<IWorldAccessor>((m, a) => m.Name switch {
            "get_Side" => EnumAppSide.Server, "get_Claims" => claims, "PlayerByUid" => player,
            "get_CollisionTester" => collisions, "get_BlockAccessor" => blocks,
            "GetEntityById" => entities.GetValueOrDefault((long)a![0]!), _ => null
        });
        var modsLoaded = Proxy.Create<IModLoader>((m, a) => m.Name == "IsModEnabled" &&
            (string?)a![0] is "cartwrightscaravan" or "equusferus");
        var api = Proxy.Create<ICoreAPI>((m, _) => m.Name switch { "get_Side" => EnumAppSide.Server, "get_ModLoader" => modsLoaded, _ => null });
        var compat = typeof(HorseCartBehavior).Assembly.GetType("SeraphCivilizationPatches.QuarryShipCompatibility");
        using var hooks = (IDisposable)AccessTools.Method(compat, "TryCreate").Invoke(null, [api])!;
        foreach (var e in new Entity[] {horse, cart, other, rider})
        {
            e.Api = api; e.World = world; e.Alive = true;
            e.CollisionBox = new Cuboidf(-.9f, 0, -.9f, .9f, 1.8f, .9f);
            e.OriginCollisionBox = e.CollisionBox.Clone();
            e.SelectionBox = e.CollisionBox;
            AccessTools.Property(typeof(Entity), "Properties").SetValue(e, new EntityProperties {
                Client = new([], new()) { Size = 1, Behaviors = [] }, Server = new([], new()) { Behaviors = [] } });
        }
        var seat = Proxy.Create<IMountableSeat>((m, _) => m.Name switch { "get_Entity" => horse, "get_CanControl" => true, _ => null });
        void Mount(bool on)
        {
            AccessTools.Property(typeof(EntityAgent), "MountedOn").SetValue(rider, on ? seat : null);
            horse.Driver = on ? rider : null;
        }
        var behavior = new HorseCartBehavior(cart);
        var hitch = new HorseHitchBehavior(horse);
        var gear = new EntityBehaviorAttachable(horse);
        var points = new[] { "BlanketAP", "LeftFrontAP", "RightFrontAP" };
        var configs = points.Select(code => new WearableSlotConfig { AttachmentPointCode = code, ForCategoryCodes = ["tool"] }).ToArray();
        var inventory = new InventoryGeneric(3, "wearables-test", null, (i, inv) => new ItemSlotWearable(inv, ["tool"]));
        AccessTools.Field(typeof(EntityBehaviorAttachable), "inv").SetValue(gear, inventory);
        AccessTools.Field(typeof(EntityBehaviorAttachable), "wearableSlots").SetValue(gear, configs);
        void Boxes(Entity e, params string[] names) => e.Properties.Server.Behaviors.Add(new EntityBehaviorSelectionBoxes(e) {
            selectionBoxes = names.Select(code => new AttachmentPointAndPose { AttachPoint = new AttachmentPoint { Code = code } }).ToArray()
        });
        Boxes(horse, points); Boxes(cart, "MainGripAP", "RightStorage1AP");
        horse.Properties.Server.Behaviors.AddRange([hitch, gear]);
        cart.Properties.Server.Behaviors.Add(behavior);
        AccessTools.Method(typeof(HorseCartBehavior).Assembly.GetType("SeraphCivilizationPatches.QuarryShipCompatibility"), "InitializeSlots")
            .Invoke(null, [gear, configs]);
        EnumHandling Click(EntityBehavior target, int box = 1)
        {
            selection.Entity = target.entity;
            selection.SelectionBoxIndex = box;
            EnumHandling handled = EnumHandling.PassThrough;
            target.OnInteract(rider, new DummySlot(), new Vec3d(), EnumInteractMode.Interact, ref handled);
            return handled;
        }
        rider.Controls.CtrlKey = rider.Controls.RightMouseDown = true;
        Mount(true);
        Check(Click(behavior) == EnumHandling.PassThrough, "mounted input leaves cart alone");
        Mount(false);
        Check(Click(behavior, 2) == EnumHandling.PassThrough, "cargo interaction passes through");
        permitted = false; Click(behavior); permitted = true;
        Check(!rider.WatchedAttributes.HasAttribute("vsscpmodDraggedCart"), "claim denial prevents grabbing cart");
        rider.Controls.Sprint = true; Click(behavior);
        rider.Pos.X = 2; behavior.OnGameTick(.05f);
        Check(Math.Abs(cart.Pos.X - .175) < .001 && !rider.Controls.Sprint && rider.WatchedAttributes.GetLong("vsscpmodDraggedCart") == 2,
            "hand drag has a walking speed cap and suppresses sprint");
        var repulse = new EntityBehaviorEllipsoidalRepulseAgents(cart);
        AccessTools.Field(repulse.GetType(), "radius").SetValue(repulse, new Vec3d(2, 2, 2));
        AccessTools.Field(repulse.GetType(), "offset").SetValue(repulse, new Vec3d());
        double Impulse(Entity recipient)
        {
            recipient.BHRepulseAgents = new EntityBehaviorRepulseAgents(recipient) { ownPosRepulseX = .5 };
            var push = new Vec3d();
            if (!repulse.Repulse(recipient, push)) throw new Exception("repulse stopped entity scan");
            return push.Length();
        }
        Check(Impulse(rider) == 0 && Impulse(horse) == 0 && Impulse(other) > 0, "native overlapping cart spares puller and horse, retains other collisions");
        foreach (var key in new[] { EnumEntityAction.RightMouseDown, EnumEntityAction.CtrlKey })
        {
            double x = cart.Pos.X;
            rider.Controls[key] = false;
            EnumHandling handled = EnumHandling.PassThrough;
            input!(key, false, ref handled);
            behavior.OnGameTick(.05f); Click(hitch);
            Check(input == null && cart.Pos.X == x && !horse.WatchedAttributes.HasAttribute("vsscpmodTowedCart") &&
                !rider.WatchedAttributes.HasAttribute("vsscpmodDraggedCart"), "release immediately stops drag and prevents hitch: " + key);
            rider.Controls[key] = true; Click(behavior);
        }
        var stack = new ItemStack(new Item { Code = new("game:testtool") });
        inventory[0].Itemstack = stack; Click(hitch);
        Check(!horse.WatchedAttributes.HasAttribute("vsscpmodTowedCart") && inventory[0].Itemstack == stack, "existing blanket prevents hitch and stays equipped");
        inventory[0].Itemstack = null;
        Click(hitch);
        Check(!horse.WatchedAttributes.HasAttribute("vsscpmodTowedCart"), "empty blanket slot cannot hitch");
        inventory[0].Itemstack = shaftStack;
        Click(hitch, 2); Click(hitch, 3);
        Check(!horse.WatchedAttributes.HasAttribute("vsscpmodTowedCart"), "pointing at tools never hitches the cart");
        obstruction = new BlockPos(0, 0, -2, 0);
        Click(hitch);
        Check(!horse.WatchedAttributes.HasAttribute("vsscpmodTowedCart") && inventory[0].Itemstack == shaftStack &&
            rider.WatchedAttributes.GetLong("vsscpmodDraggedCart") == cart.EntityId, "blocked hitch placement keeps the cart in hand");
        obstruction = null;
        inventory[1].Itemstack = stack; Click(hitch); Click(hitch);
        Check(horse.WatchedAttributes.GetLong("vsscpmodTowedCart") == 2 && !rider.WatchedAttributes.HasAttribute("vsscpmodDraggedCart") &&
            inventory[0].Itemstack == shaftStack && !inventory[0].CanTake() && inventory[0].GetRemainingSlotSpace(stack) == 0 && !inventory[0].CanHold(new DummySlot(stack)) &&
            inventory[1].Itemstack == stack && inventory[2].GetRemainingSlotSpace(stack) > 0,
            "held aim hitches once and reserves only the blanket slot");
        Check(Impulse(horse) == 0 && Impulse(rider) > 0, "hitched cart cannot push horse and releases former handler");
        Mount(true);
        Check(Impulse(rider) == 0, "cart cannot push the rider of the hitched horse");
        var saved = cart.WatchedAttributes.ToBytes();
        cart.WatchedAttributes.RemoveAttribute("vsscpmodTowHorse");
        using (var stream = new BinaryReader(new MemoryStream(saved))) cart.WatchedAttributes.FromBytes(stream);
        cart.Properties.Server.Behaviors.Remove(behavior);
        behavior = new HorseCartBehavior(cart);
        cart.Properties.Server.Behaviors.Add(behavior);
        entities.Remove(1); behavior.OnGameTick(0.05f); entities.Add(1, horse);
        horse.Pos.X = 5; cart.Pos.Motion.Y = -0.2;
        behavior.OnGameTick(0.05f);
        Check(cart.Pos.X == horse.Pos.X && cart.Pos.Yaw == horse.Pos.Yaw && cart.Pos.Motion.Y == 0,
            "saved link resumes with one heading and no independent cart gravity");
        for (int i = 0; i < 20; i++) behavior.OnGameTick(.05f);
        for (int i = 0; i < 90; i++)
        {
            horse.Properties.Client.Size = i < 45 ? .98f : 1.02f;
            horse.Pos.Y = .45 * Math.Sin(i * .1);
            horse.Pos.Yaw += .035f;
            int direction = i < 45 ? 1 : -1;
            horse.Pos.X += direction * Math.Sin(horse.Pos.Yaw) * .35;
            horse.Pos.Z += direction * Math.Cos(horse.Pos.Yaw) * .35;
            behavior.OnGameTick(.05f);
            var packet = Vintagestory.Server.ServerPackets.getEntityPositionPacket(cart.Pos, cart, i);
            double axleX = Vintagestory.Common.CollectibleNet.DeserializeDoublePrecise(packet.X);
            double axleZ = Vintagestory.Common.CollectibleNet.DeserializeDoublePrecise(packet.Z);
            double tugForward = (-.029956 - tugOffset.X) * horse.Properties.Client.Size;
            double dx = horse.Pos.X + tugForward * Math.Sin(horse.Pos.Yaw) - axleX - 1.25 * Math.Sin(cart.Pos.Yaw);
            double dz = horse.Pos.Z + tugForward * Math.Cos(horse.Pos.Yaw) - axleZ - 1.25 * Math.Cos(cart.Pos.Yaw);
            double dy = horse.Pos.Y + (1.244163 + tugOffset.Y) * horse.Properties.Client.Size - cart.Pos.Y - .7;
            double actual = Math.Sqrt(dx*dx + dy*dy + dz*dz);
            double expected = Math.Sqrt(Math.Pow(barOffset.X - tugOffset.X, 2) + Math.Pow(barOffset.Y - tugOffset.Y, 2));
            if (Math.Abs(actual - expected) > .002)
                throw new Exception("transmitted pin spacing changed at tick " + i);
        }
        Check(true, "90 native position packets retain pin spacing through slopes, turns and reversing");
        CheckPresentation(cart, horse, rider, tugOffset, barOffset, shaftItem);
        rider.Pos.SetPos(cart.Pos.XYZ);
        Mount(false); behavior.OnGameTick(0.05f);
        Check(cart.Pos.Motion.X == 0 && horse.WatchedAttributes.HasAttribute("vsscpmodTowedCart"), "dismount stops towing and keeps the hitch");
        rider.Controls.ShiftKey = true;
        Click(hitch);
        Check(!cart.WatchedAttributes.HasAttribute("vsscpmodTowHorse") && !horse.WatchedAttributes.HasAttribute("vsscpmodTowedCart") &&
            inventory[0].Itemstack == shaftStack && inventory[0].CanTake(), "unhitch keeps the same removable shafts");
        rider.Controls.ShiftKey = false; Click(behavior); Click(hitch);
        Check(horse.WatchedAttributes.GetLong("vsscpmodTowedCart") == 2, "can hitch at blanket slot after release");
        horse.Pos.SetPos(10, 4, 10);
        horse.Pos.Yaw = 0;
        behavior.OnGameTick(.05f);
        Check(cart.Pos.X == 10 && cart.Pos.Y == 4 && cart.Pos.Z is > 7 and < 8,
            "same-dimension relocation keeps the cart at the horse's axle offset");

        var physics = new EntityBehaviorControlledPhysics(horse);
        var tester = new CachingCollisionTester();
        AccessTools.Field(typeof(PhysicsBehaviorBase), "collisionTester").SetValue(null, tester);
        var cartPhysics = new EntityBehaviorControlledPhysics(cart);
        cart.Pos.Motion.Set(0, -.5, 0);
        cartPhysics.ApplyTests(cart.Pos, cart.Controls, 1f / 60, false);
        Check(cart.Pos.Y == horse.Pos.Y && cart.Pos.Motion.Y == 0, "cart physics cannot pull the axle below the joined body");
        var horseBox = horse.CollisionBox;
        void Drive(double x)
        {
            tester.NewTick(horse.Pos);
            horse.Pos.Motion.Set(x, 0, 0);
            physics.ApplyTests(horse.Pos, horse.Controls, 1f / 60, false);
            behavior.OnGameTick(.05f);
        }
        obstruction = new BlockPos(8, 4, 7, 0);
        for (int i = 0; i < 80; i++) Drive(-.2);
        Check(horse.Pos.X is > 9.89 and < 9.91 && cart.Pos.X == horse.Pos.X &&
            horse.CollisionBox == horseBox && inventory[0].Itemstack == shaftStack && !inventory[0].CanTake() &&
            cart.WatchedAttributes.GetLong("vsscpmodTowHorse") == horse.EntityId,
            "a wall at the cart stops both bodies under sustained input and retains the equipped shaft");
        horse.Pos.Yaw = GameMath.PIHALF;
        Drive(0);
        Check(Math.Abs(horse.Pos.Yaw) < .01 && cart.Pos.Yaw == horse.Pos.Yaw, "the axle cannot turn through a wall");
        Drive(.4);
        Check(horse.Pos.X > 10.29 && cart.Pos.X == horse.Pos.X, "the hitched pair can back away from contact");
        obstruction = null;
        Drive(-.8);
        Check(horse.Pos.X < 9.51 && cart.Pos.X == horse.Pos.X, "removing the wall restores travel without rehitching");

        horse.Pos.SetPos(10, 4, 9.95);
        cart.Code = new AssetLocation("cartwrightscaravan:cart-slimcart-classic-oak");
        cart.CollisionBox = new Cuboidf(-.7f, 0, -.7f, .7f, 1.2f, .7f);
        behavior.OnGameTick(.05f);
        double axle = cart.Pos.X - horse.Pos.X;
        // This block ends in front of the axle box and behind the horse box.
        obstruction = new BlockPos(8, 4, 8, 0);
        for (int i = 0; i < 10; i++) Drive(-.2);
        Check(horse.Pos.X is > 9.89 and < 9.91 && Math.Abs(cart.Pos.X - horse.Pos.X - axle) < .0001 &&
            horse.Pos.Z + horse.CollisionBox.Z1 > 9 && cart.Pos.Z + cart.CollisionBox.Z2 < 8,
            "an obstacle between the horse and slim cart stops the shared shaft footprint");
        rider.Pos.SetPos(cart.Pos);
        rider.Controls.ShiftKey = true;
        Click(behavior);
        Check(!cart.WatchedAttributes.HasAttribute("vsscpmodTowHorse") && inventory[0].CanTake() &&
            inventory[0].Itemstack == shaftStack, "manual release at an obstruction preserves the equipped shaft");
        Drive(-.4);
        Check(horse.Pos.X < 9.51 && cart.Pos.X > 9.89, "the unhitched horse regains its own collision box");
    }

    private sealed class TestMesh : MeshRef { public override bool Initialized => true; }

    private static void CheckPresentation(Entity cart, Entity horse, EntityPlayer rider, Vec4f tugOffset, Vec4f barOffset, Item shaftItem)
    {
        var state = new RunningAnimation { Animation = new Animation { QuantityFrames = 60 } };
        var animator = Proxy.Create<IAnimator>((m, a) => {
            if (m.Name == "GetAnimationState") return (string)a![0]! == "vsscpmodtowheels" ? state : null;
            if (m.Name != "GetAttachmentPointPose") return null;
            string code = (string)a![0]!;
            return new AttachmentPointAndPose { AttachPoint = new AttachmentPoint { PosX = code switch {
                "BlanketAP" => 0, "MainGripAP" => 16, _ => throw new Exception(code) } } };
        });
        int starts = 0, draws = 0, uploads = 0;
        var manager = Proxy.Create<IAnimationManager>((m, _) => m.Name switch {
            "get_Animator" => animator, "StartAnimation" => ++starts > 0, _ => null
        });
        foreach (var e in new[] {cart, horse})
        {
            e.AnimManager = manager;
            var renderer = (EntityShapeRenderer)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EntityShapeRenderer));
            renderer.ModelMat = Mat4f.Create();
            e.Properties.Client.Renderer = renderer;
        }
        var player = Proxy.Create<IClientPlayer>((m, _) => m.Name == "get_Entity" ? rider : null);
        var world = Proxy.Create<IClientWorldAccessor>((m, _) => m.Name switch {
            "get_Player" => player, "get_Rand" => Random.Shared, _ => null });
        var mesh = new MultiTextureMeshRef([new TestMesh()], [1]);
        var meshes = Proxy.Create<ITesselatorManager>((m, a) => m.Name == "GetDefaultItemMeshRef" && a![0] == shaftItem ? mesh : null);
        float[]? drawn = null;
        HitchedCartRenderer cartModel = null!;
        float[]? displayedCart = null;
        var shader = Proxy.Create<IStandardShaderProgram>((m, a) => {
            if (m.Name == "UniformMatrix" && (string?)a![0] is "modelMatrix" or "mvpMatrix") drawn = ((float[])a[1]!).ToArray();
            return null;
        });
        var shaders = Proxy.Create<IShaderAPI>((m, _) => m.Name == "GetProgram" ? shader : null);
        var render = Proxy.Create<IRenderAPI>((m, a) => {
            if (m.Name == "UploadMesh") uploads++;
            if (m.Name == "RenderMultiTextureMesh" && a![0] == mesh)
            {
                draws++;
                displayedCart = cartModel.ModelMat.ToArray();
            }
            return m.Name switch { "PreparedStandardShader" or "get_CurrentActiveShader" => shader,
                "get_CurrentProjectionMatrix" or "get_CurrentModelviewMatrix" or "get_CameraMatrixOriginf" => Mat4f.Create(), _ => null };
        });
        var events = Proxy.Create<IClientEventAPI>((_, _) => null);
        var booleans = Proxy.Create<ISettingsClass<bool>>((_, _) => false);
        var settings = Proxy.Create<ISettings>((m, _) => m.Name == "get_Bool" ? booleans : null);
        var api = Proxy.Create<ICoreClientAPI>((m, _) => m.Name switch { "get_Render" => render, "get_Shader" => shaders, "get_TesselatorManager" => meshes, "get_Event" => events,
            "get_World" => world, "get_Settings" => settings, _ => null });
        var previewHorse = new Vehicle { Api = api };
        var hitch = new HorseHitchBehavior(previewHorse);
        foreach (long link in new long[] { 0, cart.EntityId, 0 })
        {
            previewHorse.WatchedAttributes.SetLong("vsscpmodTowedCart", link);
            var gearShape = new Shape { Elements = [new ShapeElement { Name = "BlanketStorage",
                Children = [new ShapeElement { Name = "CarriageShaft" }] }] };
            bool cloned = true;
            string[] hidden = [];
            hitch.OnTesselation(ref gearShape, "horse", ref cloned, ref hidden);
            gearShape.RemoveElements(hidden);
            if ((gearShape.GetElementByName("CarriageShaft") != null) != (link == 0))
                throw new Exception("static shaft mesh visibility did not follow the hitch");
        }
        var horseModel = (EntityShapeRenderer)horse.Properties.Client.Renderer;
        horse.IsRendered = horse.IsShadowRendered = true;
        cartModel = new HitchedCartRenderer(cart, api);
        foreach (bool shadow in new[] { false, true })
        foreach (float height in new[] { -.4f, .6f, 2f })
        foreach (float distance in new[] { -.5f, 2.5f, 2.5f })
        {
            horseModel.ModelMat = new Matrixf().Translate(3, 4, 5).RotateY(.8f).Values;
            cartModel.ModelMat = new Matrixf().Translate(3 + distance, 4 + height, 5).RotateY(.5f).Values;
            var before = cartModel.ModelMat.ToArray();
            drawn = null;
            cartModel.DoRender3DOpaqueBatched(.033f, shadow);
            if (drawn == null || !before.SequenceEqual(cartModel.ModelMat)) throw new Exception("shaft draw moved the cart or is missing");
            void Pin(Vec4f from, Vec4f expected)
            {
                var actual = new Matrixf(drawn).TransformVector(from);
                if (Math.Abs(actual.X - expected.X) + Math.Abs(actual.Y - expected.Y) + Math.Abs(actual.Z - expected.Z) > .0001)
                    throw new Exception("shaft model missed animated pin");
            }
            Pin(tugOffset, new Matrixf(horseModel.ModelMat).TransformVector(tugOffset));
            Pin(barOffset, new Matrixf(displayedCart!).TransformVector(new Vec4f(1, 0, 0, 1)));
            var rigid = new Matrixf(drawn);
            var front = rigid.TransformVector(tugOffset);
            var rear = rigid.TransformVector(barOffset);
            static double Distance(Vec4f a, Vec4f b) =>
                Math.Sqrt(Math.Pow(a.X-b.X, 2) + Math.Pow(a.Y-b.Y, 2) + Math.Pow(a.Z-b.Z, 2));
            if (Math.Abs(Distance(front, rear) - Distance(tugOffset, barOffset)) > .0001 ||
                Math.Abs(height) < 1 && Math.Abs(displayedCart![13] - before[13]) > .0001)
                throw new Exception("shaft changed length or lifted the cart unnecessarily");
        }
        if (draws != 18) throw new Exception("expected exactly one shaft mesh per pass");
        Console.WriteLine("PASS: fixed model length and both pins coincide at short, long and stationary spans in opaque and shadow passes");
        using var presentation = (IRenderer)Activator.CreateInstance(typeof(HorseCartBehavior).Assembly.GetType("SeraphCivilizationPatches.HorseCartPresentation")!, api, cart)!;
        var start = cart.Pos.Copy();
        void Frame() => presentation.OnRenderFrame(.033f, EnumRenderStage.Opaque);
        Frame();
        cart.Pos.Z += Math.Cos(cart.Pos.Yaw)*.5;
        cart.Pos.X += Math.Sin(cart.Pos.Yaw)*.5;
        Frame(); float rolled = state.CurrentFrame;
        Frame();
        if (rolled < 1 || state.CurrentFrame != rolled || state.EasingFactor != 1 || state.BlendedWeight != 1) throw new Exception("wheel phase must follow travel at full weight and hold at rest");
        cart.Pos.SetFrom(start); Frame();
        if (starts == 0 || Math.Min(state.CurrentFrame, 60-state.CurrentFrame) > .001 || draws != 18 || uploads != 0)
            throw new Exception("client must reverse wheel phase and leave trace rendering disabled");
        Console.WriteLine("PASS: client wheel travel, reverse and rest without rope rendering");
    }
}
