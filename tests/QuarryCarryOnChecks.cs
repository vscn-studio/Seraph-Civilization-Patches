using System.Collections;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

static class QuarryCarryOnChecks
{
    public static void Run(string root)
    {
        int checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new Exception("FAIL: " + message);
            checks++;
            Console.WriteLine("PASS: " + message);
        }

        foreach (string locale in new[] { "en", "zh-cn" })
        {
            var strings = JObject.Parse(File.ReadAllText(Path.Combine(root, $"assets/vsscpmod/lang/{locale}.json")));
            Lang.AvailableLanguages[locale] = Proxy.Create<ITranslationService>((m, a) => {
                var value = strings[((string)a![0]!).Split(':').Last()]?.ToString();
                return m.Name == "HasTranslation" ? value != null : value;
            });
        }
        var deps = Path.Combine(root, "tests/dependencies");
        Assembly.LoadFrom(Path.Combine(deps, "logging/CarryOnLib.dll"));
        Assembly.LoadFrom(Path.Combine(deps, "logging/CarryOn.dll"));
        var quarry = Assembly.LoadFrom(Path.Combine(deps, "quarry/StoneQuarry.dll"));
        object New(string name) => Activator.CreateInstance(quarry.GetType("StoneQuarry." + name, true)!)!;
        var rockManager = New("RockManager");
        var data = (IDictionary)AccessTools.Field(rockManager.GetType(), "_data").GetValue(rockManager)!;
        var rock = new Block { BlockId = 1, Code = new("game:rock-granite") };
        var granite = New("RockData");
        AccessTools.Property(granite.GetType(), "Rock").SetValue(granite, rock.Code);
        data.Add(rock.Code, granite);
        var air = new Block { BlockId = 0, Code = new("game:air"), Replaceable = 10000, CollisionBoxes = [] };
        var slab = (Block)New("BlockStoneSlab");
        slab.Code = new("stonequarry:stoneslab-medium-north");
        slab.Variant = new(new Dictionary<string, string> { ["size"] = "medium", ["side"] = "north" });
        slab.BlockId = 2;
        var multi = new BlockBehaviorMultiblock(slab);
        multi.Initialize(JsonObject.FromJson("""{"sizex":2,"sizey":1,"sizez":1,"cposition":{"x":0,"y":0,"z":0}}"""));
        slab.BlockBehaviors = [multi];
        slab.CollectibleBehaviors = [multi];
        var part = new BlockMultiblock { BlockId = 3, Code = new("game:multiblock-monolithic-p1-0-0"), OffsetInv = new(-1, 0, 0) };
        var floor = new Block { BlockId = 4, Code = new("game:stone"), CollisionBoxes = [new(0, 0, 0, 1, 1, 1)] };
        Block[] all = [air, rock, slab, part, floor];
        var map = new Dictionary<BlockPos, Block>();
        for (int x = 1; x <= 5; x++)
        for (int z = 1; z <= 5; z++) map[new BlockPos(x, 10, z, 0)] = rock;
        var target = new BlockPos(3, 10, 3, 0);
        var other = target.AddCopy(1, 0, 0);
        var chunk = Proxy.Create<IWorldChunk>((_, _) => null);
        int drops = 0, finished = 0, updates = 0;
        bool permit = false, occupied = false;
        string? error = null;
        string? errorCode = null;
        string language = "zh-cn";
        var reinforcement = new ModSystemBlockReinforcement();
        BlockEntity? placed = null;
        ICoreServerAPI api = null!;
        IServerWorldAccessor world = null!;
        object? Set(int id, BlockPos pos)
        {
            map[pos.Copy()] = all[id];
            if (id == slab.Id)
            {
                placed = (BlockEntity)New("BEStoneSlab");
                placed.Pos = pos.Copy();
                placed.Block = slab;
                placed.Initialize(api);
                slab.OnBlockPlaced(world, pos);
            }
            if (id == 0 && pos == placed?.Pos) { slab.OnBlockRemoved(world, pos); placed = null; }
            return null;
        }
        var accessor = Proxy.Create<IBlockAccessor>((m, a) => m.Name switch {
            "GetBlock" => map.GetValueOrDefault((BlockPos)a![0]!, air),
            "GetBlockEntity" => placed?.Pos == (BlockPos)a![0]! ? placed : null,
            "GetChunkAtBlockPos" => chunk, "IsValidPos" => true,
            "SetBlock" => Set((int)a![0]!, (BlockPos)a[1]!),
            "BreakBlock" => finished++, "TriggerNeighbourBlockUpdate" => updates++, _ => null });
        var claims = Proxy.Create<ILandClaimAPI>((m, a) => m.Name switch {
            "TryAccess" => true,
            "TestAccess" => permit || (BlockPos)a![1]! != other ? EnumWorldAccessResponse.Granted : EnumWorldAccessResponse.LandClaimed,
            _ => null });
        var logger = Proxy.Create<ILogger>((m, a) => {
            if (m.Name == "Warning") Console.WriteLine(string.Format((string)a![0]!, (object[])a[1]!));
            return null;
        });
        var entity = new EntityPlayer();
        var playerData = Proxy.Create<IWorldPlayerData>((m, _) => m.Name == "get_CurrentGameMode" ? EnumGameMode.Survival : null);
        var player = Proxy.Create<IServerPlayer>((m, a) => m.Name switch {
            "get_Entity" => entity, "get_LanguageCode" => language, "get_WorldData" => playerData,
            "SendIngameError" => (errorCode, error) = ((string)a![0]!, (string)a[1]!), _ => null });
        world = Proxy.Create<IServerWorldAccessor>((m, a) => m.Name switch {
            "get_Api" => api, "get_BlockAccessor" => accessor, "get_Side" => EnumAppSide.Server, "get_Claims" => claims,
            "get_Blocks" => all, "get_Logger" => logger, "get_Rand" => Random.Shared, "PlayerByUid" => player,
            "GetBlock" => a![0] is int id ? all[id] : all.Single(b => b.Code.Equals(a[0])),
            "GetIntersectingEntities" => occupied && (BlockPos)a![0]! == other ? new Entity[] { entity } : Array.Empty<Entity>(),
            "SpawnItemEntity" => CountDrop(), _ => null });
        object? CountDrop() { drops++; return null; }
        bool carrying = false;
        var carrySystem = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(AccessTools.TypeByName("CarryOn.CarrySystem"));
        var carryEvents = Activator.CreateInstance(AccessTools.TypeByName("CarryOn.API.Event.CarryEvents"))!;
        AccessTools.Property(carrySystem.GetType(), "CarryEvents").SetValue(carrySystem, carryEvents);
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name switch {
            "IsModEnabled" => true,
            "GetModSystem" when a?[0] as string == "CarryOn.CarrySystem" => carrySystem,
            "GetModSystem" when m.IsGenericMethod => m.GetGenericArguments()[0].Name switch {
                "RockManager" => rockManager, "CarrySystem" => carrySystem,
                "ModSystemBlockReinforcement" when !carrying => reinforcement, _ => null },
            _ => null });
        BlockBreakDelegate? guard = null;
        bool permissionHook = false;
        var events = Proxy.Create<IServerEventAPI>((m, a) => {
            if (m.Name == "add_BreakBlock") guard += (BlockBreakDelegate)a![0]!;
            if (m.Name == "remove_BreakBlock") guard -= (BlockBreakDelegate)a![0]!;
            if (m.Name == "add_CanPlaceOrBreakBlock") permissionHook = true;
            return null;
        });
        var registry = Proxy.Create<IClassRegistryAPI>((_, _) => null);
        api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_Event" => events, "get_ModLoader" => loader, "get_Side" => EnumAppSide.Server,
            "get_Logger" => logger, "get_ClassRegistry" => registry, _ => null });
        entity.World = world;
        entity.Api = api;
        foreach (var block in all) AccessTools.Field(typeof(CollectibleObject), "api").SetValue(block, api);
        var plug = (BlockEntity)New("BEPlugAndFeather");
        plug.Api = api;
        plug.Pos = new BlockPos(0, 9, 0, 0);
        var points = (List<BlockPos>)AccessTools.Property(plug.GetType(), "Points").GetValue(plug)!;
        points.Add(plug.Pos);
        points.Add(new BlockPos(6, 11, 6, 0));
        void Cut() => AccessTools.Method(plug.GetType(), "BreakAll").Invoke(plug, [world, player]);
        var system = new QuarryCarryOnCompatibilitySystem();
        var harmony = new Harmony("vsscpmod.tests.quarryplacement");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(ModSystemBlockReinforcement), "GetReinforcment"),
                prefix: new HarmonyMethod(typeof(QuarryCarryOnChecks), nameof(Skip)));
            Check(system.ExecuteOrder() < 0.1, "slab behaviors register before Carry On conditioning");
            system.AssetsFinalize(api);
            system.StartServerSide(api);
            Check(!permissionHook && guard != null, "Carry On's build permission probe is not a mining event");
            Cut();
            Check(error?.Contains("原岩") == true && drops == 0 && finished == 0 && map.Values.Count(b => b == rock) == 25,
                "unsupported cut leaves all rocks and plugs intact with localized feedback");
            map[target.DownCopy()] = floor;
            map[other.DownCopy()] = floor;
            Cut();
            Check(finished == 0 && updates == 0 && drops == 0, "claim on secondary cell prevents placement");
            permit = true;
            occupied = true;
            Cut();
            Check(finished == 0 && updates == 0 && drops == 0, "entity on secondary cell prevents placement");
            occupied = false;
            Cut();
            Check(drops == 0 && finished == 1 && updates == 25 && map[target] == slab && map[other] == part,
                "retry invokes native quarrying and places one supported multiblock without an item drop");
            var tree = new TreeAttribute();
            placed!.ToTreeAttributes(tree);
            bool Intact(ITreeAttribute attrs) => attrs.GetTreeAttribute("slots")?.GetItemstack("0")?.StackSize == 25
                && attrs.GetTreeAttribute("preset")?.GetString("0") == rock.Code.ToString();
            Check(Intact(tree), "native slab retains the 25 rocks and render preset");
            EnumHandling Mine(BlockPos pos)
            {
                float quantity = 1;
                var handling = EnumHandling.PassThrough;
                guard!(player, new BlockSelection { Position = pos }, ref quantity, ref handling);
                return handling;
            }
            Check(Mine(target) == EnumHandling.PreventSubsequent
                && errorCode == "ingameerror-noprivilege-buildbreak-vsscpmod-quarry-carryon-only"
                && error == "请使用 Carry On 搬运石板。", "localized controller denial");
            language = "en";
            Check(Mine(other) == EnumHandling.PreventSubsequent && error == "Use Carry On to move this slab.", "localized multiblock denial");
            Check(Mine(target.DownCopy()) == EnumHandling.PassThrough, "ordinary mining remains available");
            var client = Proxy.Create<ICoreAPI>((m, a) => m.Name == "get_Side" ? EnumAppSide.Client : m.Invoke(api, a));
            new QuarryCarryOnCompatibilitySystem().AssetsFinalize(client);
            var clientWorld = Proxy.Create<IWorldAccessor>((m, a) => m.Name == "get_Side" ? EnumAppSide.Client : m.Invoke(world, a));
            part.OnBlockBroken(clientWorld, other, player);
            Check(map[target] == slab && map[other] == part, "client prediction keeps the entire denied slab visible");
            carrying = true;
            var carried = PickUp(api, target, carryEvents, entity);
            Check(placed == null && map[other] == air && Intact(carried), "Carry On removes the slab with inventory and preset intact");
        }
        finally
        {
            system.Dispose();
            harmony.UnpatchAll(harmony.Id);
        }
        Check(guard == null, "mining handler removed on shutdown");
        Console.WriteLine($"Quarry Carry On: {checks} checks passed.");
    }

    private static bool Skip() => false;

    private static ITreeAttribute PickUp(ICoreAPI api, BlockPos pos, object events, EntityPlayer player)
    {
        Type T(string name) => AccessTools.TypeByName("CarryOn." + name);
        var config = Activator.CreateInstance(T("Common.Models.CarryOnConfig"));
        System.Func<MethodInfo, object?[]?, object?> getter = (m, _) => m.Name == "get_Config" ? config : null;
        var provider = typeof(Proxy).GetMethods().Single(m => m.Name == "Create" && m.GetGenericArguments().Length == 1)
            .MakeGenericMethod(T("Common.Interfaces.IConfigProvider")).Invoke(null, [getter]);
        var manager = Activator.CreateInstance(T("Common.Services.CarryManager"), api, provider, events)!;
        var services = AccessTools.Property(manager.GetType(), "Services").GetValue(manager)!;
        var permission = AccessTools.Property(services.GetType(), "Permission").GetValue(services)!;
        var allowed = AccessTools.Method(permission.GetType(), "HasPermissionAt", [typeof(Entity), typeof(BlockPos), typeof(bool)]);
        if (!(bool)allowed.Invoke(permission, [player, pos, true])!) throw new Exception("Carry On denied pickup");
        var pickup = AccessTools.Property(services.GetType(), "Pickup").GetValue(services)!;
        var slot = T("API.Common.Models.CarrySlot");
        var take = AccessTools.Method(pickup.GetType(), "GetCarriedFromWorld", [typeof(BlockPos), slot, typeof(bool)]);
        var carried = take.Invoke(pickup, [pos, Enum.Parse(slot, "Hands"), true])!;
        return (ITreeAttribute)AccessTools.Property(carried.GetType(), "BlockEntityData").GetValue(carried)!;
    }
}
