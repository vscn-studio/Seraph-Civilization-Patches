using System.Reflection;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

static class ChiselToolsChecks
{
    static uint Box(int x1, int x2, int height, byte mat = 0)
    {
        var box = new CuboidWithMaterial();
        box.Set(x1, 0, 0, x2, height, 16);
        box.Material = mat;
        return BlockEntityMicroBlock.ToUint(box);
    }

    static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
    }

    public static void Run(string dll)
    {
        var qp = Assembly.LoadFrom(Path.GetFullPath(dll));
        Type Qp(string name) => qp.GetType("chisel.src." + name, true)!;
        var system = Activator.CreateInstance(Qp("ChiselToolLoader"))!;
        bool enabled = false;
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name switch {
            "IsModEnabled" => enabled && (string?)a![0] == "chiseltools",
            "GetModSystem" when a?[0] as string == system.GetType().FullName => system,
            _ => null
        });
        var logger = Proxy.Create<ILogger>((m, a) => {
            if (m.Name == "Warning") Console.WriteLine((string)a![0]!, (object[])a[1]!);
            return null;
        });

        var entity = new EntityPlayer();
        entity.WatchedAttributes.SetString("playerUID", "fixture");
        var slot = new DummySlot();
        var inventory = Proxy.Create<IPlayerInventoryManager>((m, _) => m.Name == "get_ActiveHotbarSlot" ? slot : null);
        var mode = EnumGameMode.Creative;
        var worldData = Proxy.Create<IWorldPlayerData>((m, _) => m.Name == "get_CurrentGameMode" ? mode : null);
        var player = (TestServerPlayer)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(TestServerPlayer));
        player.PlayerUID = "fixture";
        player.Entity = entity;
        player.WorldData = worldData;
        player.InventoryManager = inventory;
        var pos = new BlockPos(2, 50, 1);
        var hit = new BlockSelection { Position = pos, Face = BlockFacing.UP, HitPosition = new(.25, .5, .5) };
        var block = new BlockChisel { BlockId = 7, Code = new("game:stone-granite") };
        var chisel = new BlockEntityChisel { Pos = pos, BlockIds = [7, 8] };
        var door = (BlockEntityMicroBlock)Activator.CreateInstance(Qp("BEFunctionChiseled"))!;
        door.Pos = pos;
        BlockEntityMicroBlock target = chisel;
        var blocks = Proxy.Create<IBlockAccessor>((m, _) => {
            if (m.Name == "SetBlock") target = door;
            return m.Name switch { "GetBlock" => block, "GetBlockEntity" => target, _ => null };
        });
        int sounds = 0;
        var claims = Proxy.Create<ILandClaimAPI>((m, _) => m.Name == "TryAccess");
        object? World(MethodInfo m, EnumAppSide side)
        {
            if (m.Name == "PlaySoundAt") sounds++;
            return m.Name switch {
                "get_Claims" => claims, "get_BlockAccessor" => blocks, "get_Side" => side,
                "GetBlock" => block, "PlayerByUid" => player, _ => null
            };
        }
        var world = Proxy.Create<IServerWorldAccessor>((m, _) => World(m, EnumAppSide.Server));
        var serverNet = Proxy.Create<IServerNetworkAPI>((_, _) => null);
        var api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_ModLoader" => loader, "get_Logger" => logger,
            "get_Network" => serverNet, "get_Side" => EnumAppSide.Server, _ => null
        });
        entity.World = world;
        entity.Api = chisel.Api = door.Api = api;
        AccessTools.Field(system.GetType(), "sapi").SetValue(system, api);
        AccessTools.Field(door.GetType(), "sapi").SetValue(door, api);
        AccessTools.Property(typeof(BlockEntity), "Block").SetValue(door, block);
        var fix = typeof(SeraphCivilizationPatchesSystem).Assembly.GetType("SeraphCivilizationPatches.ChiselToolsCompatibility", true)!;
        IDisposable? Install() => (IDisposable?)AccessTools.Method(fix, "TryCreate").Invoke(null, [api]);
        Check(Install() == null, "Patched disabled QP.");
        enabled = true;
        using var lease = Install() ?? throw new Exception("QP patch did not install.");
        Install()!.Dispose();

        var hand = (Item)Activator.CreateInstance(Qp("ItemHandPlaner"))!;
        var panto = (Item)Activator.CreateInstance(Qp("ItemPantograph"))!;
        var apiField = AccessTools.Field(typeof(CollectibleObject), "api");
        apiField.SetValue(hand, api);
        apiField.SetValue(panto, api);
        void Click(Item item, bool right)
        {
            var handling = EnumHandHandling.NotHandled;
            if (right) item.OnHeldInteractStart(slot, entity, hit, null, true, ref handling);
            else item.OnHeldAttackStart(slot, entity, hit, null, ref handling);
        }

        slot.Itemstack = new ItemStack(hand);
        chisel.VoxelCuboids = [Box(0, 8, 8), Box(8, 16, 8, 1)];
        Click(hand, false);
        chisel.ConvertToVoxels(out var voxels, out _);
        Check(!voxels[12, 7, 5] && !voxels[3, 7, 5], "Fresh hand planer missed the other material.");
        hand.SetToolMode(slot, player, hit, 3);
        hand.SetToolMode(slot, player, hit, 1);
        Click(hand, false);
        chisel.ConvertToVoxels(out voxels, out _);
        Check(voxels[12, 7, 5] && !voxels[3, 7, 5], "Material mode or undo failed.");

        foreach (var item in new[] { hand, panto })
        {
            slot.Itemstack = new ItemStack(item);
            var attributes = slot.Itemstack.Attributes;
            if (item == panto) attributes.SetInt("toolMode", 12);
            attributes.SetBytes("undovoxels", [1, 2]);
            attributes.SetBlockPos("undoposition", pos.UpCopy());
            chisel.VoxelCuboids = [Box(0, 16, 9)];
            mode = EnumGameMode.Survival;
            sounds = 0;
            Click(item, true);
            Check(sounds == 0 && attributes.GetBytes("undovoxels").Length == 2
                && attributes.GetBlockPos("undoposition").Equals(pos.UpCopy()), $"{item.GetType().Name} sounds {sounds}, undo {attributes.ToJsonToken()}");
            var edit = AccessTools.Method(item.GetType(), "ModifyChiseledBlock");
            object plane = item == hand ? Enum.ToObject(edit.GetParameters()[1].ParameterType, 0) : "PLANEALL";
            int Count(bool add) => (int)edit.Invoke(item, [hit, plane, add, player])!;
            Check(Count(true) == 0, "Replaced identical voxels.");
            chisel.AvailMaterialQuantities = [0, 0];
            Check(Count(true) == 0 && chisel.VoxelCuboids.SequenceEqual([Box(0, 16, 9)]),
                "Rejected addition removed existing material.");
            chisel.AvailMaterialQuantities = null;
            chisel.VoxelCuboids = [Box(0, 4, 8)];
            Check(Count(false) == 64 && Count(false) == 0, "Counted attempts instead of writes.");
        }

        var stack = slot.Itemstack!.Attributes;
        mode = EnumGameMode.Creative;
        stack.SetInt("toolMode", 7);
        Click(panto, true);
        Check(player.Error == "door-close" && target == chisel, "Open before close.");
        stack.SetInt("toolMode", 6);
        Click(panto, true);
        var states = (Dictionary<string, List<uint>>)AccessTools.Field(door.GetType(), "statevoxels").GetValue(door)!;
        Check(target == door && states["CLOSE"].SequenceEqual(chisel.VoxelCuboids), "Closed door lost target geometry.");
        stack.SetInt("toolMode", 7);
        Click(panto, true);
        Check(player.Error == "door-copy" && !states.ContainsKey("OPEN"), "Empty copy accepted.");
        stack.SetBytes("copiedblockvoxels", SerializerUtil.Serialize(new List<uint> { Box(0, 3, 14) }));
        stack.SetBytes("copiedmateriallist", SerializerUtil.Serialize(new List<int> { 7 }));
        Click(panto, true);
        Check(states["OPEN"].Single() == Box(0, 3, 14), "Door missed server copy.");
        entity.Controls.Sneak = true;
        Click(panto, true);
        var passable = (Dictionary<string, bool>)AccessTools.Field(door.GetType(), "statepassable").GetValue(door)!;
        Check(passable["OPEN"] && states["OPEN"].Single() != Box(0, 3, 14), "Blank state failed.");
        entity.Controls.Sneak = false;
        Click(panto, true);

        var packets = new List<object?>();
        var net = Proxy.Create<IClientNetworkAPI>((m, a) => {
            if (m.Name == "SendBlockEntityPacket") packets.Add(a![2]);
            return null;
        });
        var clientWorld = Proxy.Create<IClientWorldAccessor>((m, _) => World(m, EnumAppSide.Client));
        var client = Proxy.Create<ICoreClientAPI>((m, _) => m.Name switch {
            "get_World" => clientWorld, "get_ModLoader" => loader, "get_Network" => net, _ => null
        });
        apiField.SetValue(panto, client);
        entity.Api = client;
        entity.World = clientWorld;
        stack.SetBytes("copiedblockvoxels", SerializerUtil.Serialize(new List<uint> { Box(0, 10, 16) }));
        Click(panto, true);
        Check(packets.Count == 0 && states["OPEN"].Single() == Box(0, 3, 14), "Stale client sent a door update.");
        stack.SetInt("toolMode", 8);
        hit.Position = pos.UpCopy();
        Click(panto, true);
        hit.Position = pos;
        var other = new DummySlot(new ItemStack(panto));
        other.Itemstack!.Attributes.SetInt("toolMode", 8);
        var handling = EnumHandHandling.NotHandled;
        panto.OnHeldAttackStart(other, entity, hit, null, ref handling);
        Check(packets is [null], "Door selections leaked across slots.");
        packets.Clear();
        Click(panto, false);
        Check(packets is [byte[] bytes] && SerializerUtil.Deserialize<List<BlockPos>>(bytes).Single().Equals(pos.UpCopy()),
            "Lost door selection.");
        packets.Clear();
        Click(panto, false);
        Check(packets is [null], "Empty door list did not send exactly one reset.");
        lease.Dispose();
        Check(Harmony.GetPatchInfo(AccessTools.Method(hand.GetType(), "ModifyChiseledBlock"))?.Owners
            .Contains("vsscpmod.chiseltools") != true, "QP patch remained installed.");
    }
}
