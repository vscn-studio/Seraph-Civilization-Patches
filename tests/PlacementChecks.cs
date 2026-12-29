using System.Runtime.CompilerServices;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

internal sealed class PlacementChecks
{
    private sealed class PlayerEntity : EntityPlayer
    {
        public override void StopAnimation(string code) { }
    }
    internal static Type Patch(string name) => typeof(SeraphCivilizationPatchesSystem).Assembly.GetType("SeraphCivilizationPatches." + name, true)!;
    internal static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("PASS: " + message);
    }
    private sealed class Support : Block
    {
        public override bool CanAttachBlockAt(IBlockAccessor accessor, Block block, BlockPos pos, BlockFacing face, Cuboidi? area = null) => true;
    }
    internal readonly BlockGroundStorage Ground = new() { Code = new("game:groundstorage"), BlockId = 1 };
    internal readonly BlockSelection Selection = new() { Position = new(0, 2, 0, 0), HitPosition = new(.5, 1, .5), Face = BlockFacing.UP };
    internal readonly DummySlot Hand = new();
    internal readonly TestServerPlayer Player = (TestServerPlayer)RuntimeHelpers.GetUninitializedObject(typeof(TestServerPlayer));
    internal readonly List<ItemStack> Drops = [];
    internal readonly List<EntityProperties> Types = [];
    internal readonly Dictionary<int, Item> Items = [];
    internal readonly Dictionary<int, Block> Blocks = [];
    internal readonly ICoreAPI Api;
    internal readonly IWorldAccessor World;
    internal BlockEntityGroundStorage? Pile;
    internal EnumAppSide Side = EnumAppSide.Server;
    internal bool Allowed = true, Locked;
    internal object? Butchering;
    internal Type? Butcherable;
    private readonly Dictionary<BlockPos, int> cells = [];
    internal PlacementChecks()
    {
        var air = new Block { Code = new("game:air"), BlockId = 0, Replaceable = 10000 };
        var floor = new Support { Code = new("game:soil"), BlockId = 2 };
        Blocks[0] = air;
        Blocks[1] = Ground;
        var reinforcement = new ModSystemBlockReinforcement();
        var log = Proxy.Create<ILogger>((m, a) => {
            if (m.Name is "Warning" or "Error") throw new Exception(a![0] + " " + string.Join(" ", a.Skip(1).SelectMany(x => x as object?[] ?? [x])));
            return null;
        });
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name switch {
            "IsModEnabled" => (string)a![0]! is "butchering" or "shipwright" or "carryon" or "vsslssmod",
            "GetModSystem" when m.ReturnType == typeof(ModSystemBlockReinforcement) => reinforcement,
            "GetModSystem" when m.ReturnType == Butchering?.GetType() => Butchering, _ => null });
        var classes = Proxy.Create<IClassRegistryAPI>((m, a) => m.Name switch {
            "CreateEntityBehavior" => Activator.CreateInstance(Butcherable!, a![0]),
            "GetEntityBehaviorClass" => typeof(EntityBehavior), _ => null });
        var claims = Proxy.Create<ILandClaimAPI>((m, _) => m.Name == "TryAccess" && Allowed);
        var cache = new Dictionary<string, object>();
        var chunk = Proxy.Create<IWorldChunk>((_, _) => null);
        var access = Proxy.Create<IBlockAccessor>((m, a) => {
            switch (m.Name)
            {
                case "get_MapSizeY": return 256;
                case "GetChunkAtBlockPos": return chunk;
                case "GetBlock":
                    if (a![0] is AssetLocation code) return Blocks.Values.Single(t => t.Code.Equals(code));
                    var pos = (BlockPos)a![0]!;
                    return pos.Y == 2 ? floor : Blocks[cells.GetValueOrDefault(pos)];
                case "GetBlockEntity": return Pile?.Pos.Equals(a![0]) == true ? Pile : null;
                case "SetBlock":
                    var target = (BlockPos)a![1]!;
                    int id = (int)a[0]!;
                    if (id == 0) cells.Remove(target);
                    else cells[target.Copy()] = id;
                    if (id == Ground.Id)
                    {
                        Pile = new BlockEntityGroundStorage { Pos = target, Api = Api!, Block = Ground };
                        Pile.Inventory.LateInitialize("groundstorage-test", Api!);
                        Pile.Inventory.PutLocked = Locked;
                    }
                    else if (Pile?.Pos.Equals(target) == true) Pile = null;
                    break;
            }
            return null;
        });
        World = Proxy.Create<IWorldAccessor>((m, a) => {
            if (m.Name == "SpawnItemEntity") Drops.Add((ItemStack)a![0]!);
            return m.Name switch {
                "get_Api" => Api, "get_BlockAccessor" => access, "get_Side" => Side, "get_Config" => new TreeAttribute(),
                "get_Claims" => claims, "get_Logger" => log, "get_ClassRegistry" => classes, "get_Rand" => Random.Shared,
                "get_EntityTypes" => Types, "PlayerByUid" => Player,
                "GetItem" => a![0] is int id ? Items.GetValueOrDefault(id) : Items.Values.FirstOrDefault(t => t.Code.Equals(a[0])),
                "GetBlock" => a![0] is int i ? Blocks.GetValueOrDefault(i) : Blocks.Values.FirstOrDefault(t => t.Code.Equals(a[0])),
                "GetIntersectingEntities" => Array.Empty<Entity>(), _ => null
            };
        });
        Api = Proxy.Create<ICoreAPI>((m, _) => m.Name switch {
            "get_World" => World, "get_Side" => Side, "get_Logger" => log, "get_ModLoader" => loader,
            "get_ClassRegistry" => classes, "get_ObjectCache" => cache, _ => null });
        reinforcement.Start(Api);
        Player.Entity = new PlayerEntity { World = World, Api = Api, SelectionBox = new Cuboidf(0, 0, 0, 1, 2, 1), LocalEyePos = new(0, 1.6, 0) };
        Player.Entity.Controls.ShiftKey = true;
        Player.PlayerUID = "test";
        Player.WorldData = Proxy.Create<IWorldPlayerData>((m, _) => m.Name == "get_CurrentGameMode" ? EnumGameMode.Survival : null);
        Player.InventoryManager = Proxy.Create<IPlayerInventoryManager>((m, a) => {
            if (m.Name == "TryGiveItemstack") { Drops.Add(((ItemStack)a![0]!).Clone()); return true; }
            return m.Name switch { "get_ActiveHotbarSlot" => Hand, "get_ActiveTool" => EnumTool.Knife, _ => null };
        });
        SetApi(Ground);
    }
    internal void SetApi(CollectibleObject obj) => AccessTools.Field(typeof(CollectibleObject), "api").SetValue(obj, Api);

    internal void Storable(Item item, string layout)
    {
        SetApi(item);
        Items[item.Id] = item;
        var behavior = new CollectibleBehaviorGroundStorable(item);
        behavior.Initialize(JsonObject.FromJson("{\"layout\":\"" + layout + "\",\"stackingCapacity\":16}"));
        item.CollectibleBehaviors = [behavior];
    }

    public static void Run()
    {
        var env = new PlacementChecks();
        using var patch = (IDisposable)AccessTools.Method(Patch("PlacementCompatibility"), "Install").Invoke(null, null)!;
        env.Piles();
    }
    private void Piles()
    {
        var item = new Item { Code = new("game:test"), ItemId = 20 };
        foreach (var layout in new[] { "SingleCenter", "Stacking", "Messy12", "Quadrants" })
        {
            Storable(item, layout);
            Hand.Itemstack = new(item, 3);
            Hand.Itemstack.Attributes.SetString("marker", "keep");
            Locked = true;
            Check(!Ground.CreateStorage(World, Selection, Player) && Pile == null && Hand.StackSize == 3, layout + " rejected transfer leaves no pile");
            Locked = false;
            Check(Ground.CreateStorage(World, Selection, Player) && Pile!.Inventory[0].StackSize == 1 && Hand.StackSize == 2 &&
                Pile.Inventory[0].Itemstack!.Attributes.GetString("marker") == "keep", layout + " successful transfer preserves attributes");
            Check(!Ground.CreateStorage(World, Selection, Player) && Hand.StackSize == 2 && Pile!.Inventory[0].StackSize == 1,
                layout + " stale second placement cannot overwrite existing contents");
            World.BlockAccessor.SetBlock(0, Pile!.Pos);
        }
        Side = EnumAppSide.Client;
        Storable(item, "Stacking");
        Check(Ground.CreateStorage(World, Selection, Player) && Pile!.Inventory.Empty && Hand.StackSize == 2, "stack prediction waits for server inventory");
    }
}
