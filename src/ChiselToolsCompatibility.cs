using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed partial class ChiselToolsCompatibility : IDisposable
{
    private const string Id = "vsscpmod.chiseltools";
    private static readonly Harmony Harmony = new(Id);
    private static int users;
    private bool disposed;

    private ChiselToolsCompatibility() { }

    public static ChiselToolsCompatibility? TryCreate(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled("chiseltools")) return null;
        lock (Harmony)
        {
            if (users == 0)
            {
                try
                {
                    var hand = QpType("ItemHandPlaner");
                    var pantograph = QpType("ItemPantograph");
                    BindDoors(pantograph);
                    Harmony.Patch(Required(hand, "SetToolMode"), prefix: Hook(nameof(BeforeMode)), postfix: Hook(nameof(AfterMode)));
                    foreach (var type in new[] { hand, pantograph })
                    {
                        Harmony.Patch(Required(type, "ModifyChiseledBlock"), transpiler: Hook(nameof(CountChanges)));
                        foreach (string name in new[] { "OnHeldAttackStart", "OnHeldInteractStart" })
                            Harmony.Patch(Required(type, name), transpiler: Hook(nameof(FixInteraction)));
                    }
                }
                catch (Exception ex)
                {
                    Harmony.UnpatchAll(Id);
                    api.Logger.Warning("[vsscpmod] QP compatibility unavailable: {0}", ex.GetBaseException().Message);
                    return null;
                }
            }
            users++;
            return new();
        }
    }

    private static Type QpType(string name) => AccessTools.TypeByName("chisel.src." + name) ?? throw new TypeLoadException(name);
    private static MethodInfo Required(Type type, string name) =>
        AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.FullName, name);
    private static HarmonyMethod Hook(string name) => new(typeof(ChiselToolsCompatibility), name);

    public void Dispose()
    {
        lock (Harmony)
        {
            if (disposed) return;
            disposed = true;
            if (--users == 0) Harmony.UnpatchAll(Id);
        }
    }

    // QP implements undo by recursively selecting lastToolMode. Never restore undo itself.
    private static void BeforeMode(ItemSlot __0, int __3)
    {
        if (__3 != 3 || __0?.Itemstack?.Attributes is not { } attributes) return;
        int mode = attributes.GetInt("toolMode");
        attributes.SetInt("lastToolMode", mode is >= 0 and < 3 ? mode : 0);
    }

    private static void AfterMode(ItemSlot __0) => __0.MarkDirty();

    private static IEnumerable<CodeInstruction> CountChanges(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var write = AccessTools.Method(typeof(BlockEntityChisel), nameof(BlockEntityChisel.SetVoxel),
            [typeof(Vec3i), typeof(bool), typeof(IPlayer), typeof(byte)]);
        int counters = 0, removals = 0;
        for (int i = 0; i + 5 < code.Count; i++)
        {
            if (!code[i].Calls(write) || code[i + 1].opcode != OpCodes.Pop) continue;
            if (code[i + 2].IsLdloc() && code[i + 3].LoadsConstant(1) && code[i + 4].opcode == OpCodes.Add
                && code[i + 5].IsStloc() && code[i + 2].LocalIndex() == code[i + 5].LocalIndex())
            {
                // Leave SetVoxel's bool on the stack and add it to the counter.
                code[i + 1].opcode = code[i + 3].opcode = OpCodes.Nop;
                counters++;
            }
            else if (code[i + 2].opcode == OpCodes.Nop && counters == 3)
            {
                // The following native add replaces material atomically. QP's preliminary
                // erase destroys existing voxels when the material check rejects the add.
                code[i].opcode = OpCodes.Call;
                code[i].operand = Required(typeof(ChiselToolsCompatibility), nameof(SkipErase));
                removals++;
            }
        }
        if (counters != 4 || removals != 1) throw new InvalidOperationException("Unexpected QP voxel loop.");
        return code;
    }

    private static bool SkipErase(BlockEntityChisel target, Vec3i pos, bool add, IPlayer player, byte material) => false;

    // Only the undo attributes are overwritten before the outcome of a stroke is known.
    private sealed class UndoSnapshot(ItemSlot slot)
    {
        private static bool UndoKey(string key) => key is "undovoxels" or "undomats" or "vscncsundoblockid"
            or "vscncsundoemptyallowed" || key.StartsWith("undoposition", StringComparison.Ordinal);
        private readonly Dictionary<string, IAttribute> previous = slot.Itemstack!.Attributes
            .Where(pair => UndoKey(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value.Clone());

        public void Restore()
        {
            var attributes = slot.Itemstack!.Attributes;
            foreach (string key in attributes.Where(pair => UndoKey(pair.Key)).Select(pair => pair.Key).ToArray())
                attributes.RemoveAttribute(key);
            foreach (var pair in previous) attributes[pair.Key] = pair.Value;
            slot.MarkDirty();
        }
    }

    private static IEnumerable<CodeInstruction> FixInteraction(IEnumerable<CodeInstruction> instructions,
        ILGenerator generator, MethodBase original)
    {
        var code = instructions.ToList();
        var type = original.DeclaringType!;
        bool hand = type.Name == "ItemHandPlaner";
        bool attack = original.Name == "OnHeldAttackStart";
        if (hand)
        {
            // Use the same attribute and default as GetToolMode, including on a brand new tool.
            int mode = code.FindIndex(i => i.LoadsConstant("lastToolMode"));
            if (mode < 0 || !code[mode + 1].LoadsConstant(1)) throw new InvalidOperationException("Unexpected planer mode.");
            code[mode].operand = "toolMode";
            code[mode + 1].opcode = OpCodes.Ldc_I4_0;
        }
        else FixDoorInteraction(code, generator, type, attack);

        int FindCall(string name, int start = 0)
        {
            var target = Required(type, name);
            return code.FindIndex(start, i => i.Calls(target));
        }
        int backup = FindCall(hand ? "Backup" : "MakeUndoCopy");
        int plane = FindCall("ModifyChiseledBlock");
        int damage = FindCall("CalcDamage", plane + 1);
        if (backup < 0 || plane <= backup || damage <= plane || !code[plane + 3].LoadsConstant(0)
            || code[plane + 4].opcode != OpCodes.Cgt || code[plane + 7].opcode != OpCodes.Brfalse_S
            || code[damage + 2].operand is not MethodInfo { Name: "DamageItem" })
            throw new InvalidOperationException("Unexpected QP plane interaction.");

        // Branch around the whole sound/wear path on rejection. Wedge and paste have
        // their own paths and retain QP's original damage calculations.
        var undo = generator.DeclareLocal(typeof(UndoSnapshot));
        var finish = generator.DefineLabel();
        code[damage + 3].labels.Add(finish);
        var success = generator.DefineLabel();
        code[plane + 8].labels.Add(success);
        code[plane + 7].opcode = OpCodes.Brtrue;
        code[plane + 7].operand = success;
        code.InsertRange(plane + 8, [
            new(OpCodes.Ldloc, undo),
            new(OpCodes.Callvirt, Required(typeof(UndoSnapshot), nameof(UndoSnapshot.Restore))),
            new(OpCodes.Br, finish)
        ]);
        code.InsertRange(backup, [
            new(OpCodes.Ldarg_1),
            new(OpCodes.Newobj, AccessTools.Constructor(typeof(UndoSnapshot), [typeof(ItemSlot)])),
            new(OpCodes.Stloc, undo)
        ]);
        return code;
    }
}
