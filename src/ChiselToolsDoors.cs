using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed partial class ChiselToolsCompatibility
{
    private static MethodInfo addState = null!, createDoor = null!;
    private static System.Func<ItemSlot, List<uint>?> copiedVoxels = null!;
    private static System.Func<ItemSlot, List<int>?> copiedMaterials = null!;
    private static Type doorData = null!;
    // QP stores the list on the shared Item. Keep it with the slot so a slot sync
    // that replaces the stack doesn't discard a selection in progress.
    private sealed class Selection
    {
        public List<BlockPos> Positions = [];
    }

    private static readonly ConditionalWeakTable<ItemSlot, Selection> Selections = new();

    private static List<BlockPos> ReadSelection(object tool, ItemSlot slot) =>
        Selections.GetOrCreateValue(slot).Positions;

    private static void WriteSelection(object tool, List<BlockPos> positions, ItemSlot slot) =>
        Selections.GetOrCreateValue(slot).Positions = positions;

    private static void BindDoors(Type tool)
    {
        addState = Required(QpType("BEFunctionChiseled"), "AddState");
        createDoor = Required(QpType("ChiselToolLoader"), "DoorDataHandler");
        doorData = QpType("DoorData");
        foreach (string key in new[] { "pos", "state", "voxeldata", "matdata", "passable", "transparent", "name" })
            if (doorData.GetField(key) == null) throw new MissingFieldException(doorData.FullName, key);
        copiedVoxels = AccessTools.DeclaredMethod(tool, "GetCopiedBlockVoxels", [typeof(ItemSlot)])
            .CreateDelegate<System.Func<ItemSlot, List<uint>?>>();
        copiedMaterials = AccessTools.DeclaredMethod(tool, "GetCopiedBlockMaterials", [typeof(ItemSlot)])
            .CreateDelegate<System.Func<ItemSlot, List<int>?>>();
    }

    private static void FixDoorInteraction(List<CodeInstruction> code, ILGenerator generator, Type tool, bool attack)
    {
        FixDoorCalls(code, generator, tool, attack);
        var selection = AccessTools.Field(tool, "flaggedblocks");
        for (int i = code.Count - 1; i >= 0; i--)
        {
            bool write = code[i].StoresField(selection);
            if (!write && !code[i].LoadsField(selection)) continue;
            code[i].opcode = OpCodes.Call;
            code[i].operand = Required(typeof(ChiselToolsCompatibility), write ? nameof(WriteSelection) : nameof(ReadSelection));
            code.Insert(i, new(OpCodes.Ldarg_1));
        }
    }

    private static void FixDoorCalls(List<CodeInstruction> code, ILGenerator generator, Type tool, bool attack)
    {
        if (attack)
        {
            // An empty selection has already sent QP's clear packet. Go straight to
            // resetting the highlight instead of serializing and sending the list again.
            int clear = code.FindIndex(i => i.LoadsConstant(999003));
            int send = code.FindIndex(clear + 1, i => i.LoadsConstant(999003));
            if (clear < 0 || send < 0 || code[clear + 1].opcode != OpCodes.Ldnull
                || code[clear + 2].operand is not MethodInfo { Name: "SendBlockEntityPacket" }
                || code[send + 2].operand is not MethodInfo { Name: "SendBlockEntityPacket" }
                || code[send + 6].operand is not FieldInfo { Name: "flaggedblocks" })
                throw new InvalidOperationException("Unexpected QP door link packets.");
            var reset = generator.DefineLabel();
            code[send + 4].labels.Add(reset);
            code.Insert(clear + 3, new(OpCodes.Br, reset));
            return;
        }

        // Keep QP's original reach, block conversion and permission checks. Only
        // replace the two calls reached after those checks, passing the acting player.
        var setDoor = Required(tool, "SetDoor");
        int calls = 0;
        for (int i = code.Count - 1; i >= 0; i--)
        {
            if (!code[i].Calls(setDoor)) continue;
            code[i].opcode = OpCodes.Call;
            code[i].operand = Required(typeof(ChiselToolsCompatibility), nameof(ApplyDoor));
            code.Insert(i, new(OpCodes.Ldarg_2));
            calls++;
        }
        if (calls != 2) throw new InvalidOperationException("Unexpected QP door state calls.");
        // Check count < limit before appending a new part.
        int limit = code.FindIndex(i => i.operand is MethodInfo { Name: "get_MaxDoorParts" });
        if (limit < 0 || code[limit + 1].opcode != OpCodes.Cgt || !code[limit + 2].LoadsConstant(0)
            || code[limit + 3].opcode != OpCodes.Ceq) throw new InvalidOperationException("Unexpected QP door limit.");
        code[limit + 1].opcode = OpCodes.Clt;
        code[limit + 2].opcode = code[limit + 3].opcode = OpCodes.Nop;
    }

    private static void ApplyDoor(object tool, ItemSlot slot, BlockSelection hit, string state, bool blank, EntityAgent actor)
    {
        if (actor is not EntityPlayer { Api: ICoreServerAPI api, Player: IServerPlayer player }) return;
        var target = api.World.BlockAccessor.GetBlockEntity(hit.Position);
        if (addState.DeclaringType!.IsInstanceOfType(target))
        {
            // MakeCopy updates the server slot before its contents reach the client.
            // Sneak sets a transparent, passable state without requiring a copy.
            var voxels = blank ? [] : copiedVoxels(slot);
            var materials = blank ? [] : copiedMaterials(slot);
            if (!blank && (voxels is not { Count: > 0 } || materials is not { Count: > 0 }))
            {
                player.SendIngameError("door-copy", "vsscpmod:door-copy");
                return;
            }
            addState.Invoke(target, [state, voxels, materials, blank, blank]);
            return;
        }

        if (target is not BlockEntityChisel { BlockIds.Length: > 0, VoxelCuboids.Count: > 0 } chisel) return;
        if (state != "CLOSE")
        {
            player.SendIngameError("door-close", "vsscpmod:door-close");
            return;
        }
        // Initial conversion always uses the target's own geometry. Let QP
        // create the functional block and save its original state for restoration.
        var loader = api.ModLoader.GetModSystem(createDoor.DeclaringType!.FullName!);
        if (loader == null) return;
        var data = Activator.CreateInstance(doorData)!;
        void Set(string key, object? value) => doorData.GetField(key)!.SetValue(data, value);
        Set("pos", hit.Position);
        Set("state", state);
        Set("voxeldata", new List<uint>(chisel.VoxelCuboids));
        Set("matdata", new List<int>(chisel.BlockIds));
        Set("passable", blank);
        Set("transparent", blank);
        Set("name", chisel.BlockName);
        createDoor.Invoke(loader, [player, data]);
    }
}
