using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace SeraphCivilizationPatches;

internal sealed class JauntArmorCompatibility : IDisposable
{
    private const string HarmonyId = "vsscpmod.jaunt-armor";
    private static readonly Harmony Harmony = new(HarmonyId);
    private static int users;
    private bool disposed;

    private JauntArmorCompatibility() { }

    public static JauntArmorCompatibility? TryCreate(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled("jaunt")) return null;

        // A local server and its client share the patched method.
        lock (Harmony)
        {
            if (users == 0)
            {
                try
                {
                    const string name = "Jaunt.Behaviors.EntityBehaviorJauntArmor";
                    var type = AccessTools.TypeByName(name) ?? throw new TypeLoadException(name);
                    var target = AccessTools.DeclaredMethod(type, nameof(EntityBehavior.OnEntityReceiveDamage),
                        [typeof(DamageSource), typeof(float).MakeByRefType()])
                        ?? throw new MissingMethodException(name, nameof(EntityBehavior.OnEntityReceiveDamage));
                    Harmony.Patch(target, transpiler: new HarmonyMethod(typeof(JauntArmorCompatibility), nameof(GuardArmorSlots)));
                    api.Logger.Notification("[vsscpmod] Jaunt mount armor damage checks skip incomplete slots.");
                }
                catch (Exception exception)
                {
                    Harmony.UnpatchAll(HarmonyId);
                    api.Logger.Warning("[vsscpmod] Jaunt armor compatibility unavailable: {0}", exception.GetBaseException().Message);
                    return null;
                }
            }
            users++;
            return new JauntArmorCompatibility();
        }
    }

    private static IEnumerable<CodeInstruction> GuardArmorSlots(IEnumerable<CodeInstruction> instructions)
    {
        // Replace only the predicate, leaving Jaunt's branch to the next slot and
        // its damage, durability and slot-index handling intact.
        CodeMatch[] predicate = [
            CodeMatch.Calls(AccessTools.PropertyGetter(typeof(ItemSlot), nameof(ItemSlot.Empty))),
            new(i => i.opcode == OpCodes.Brtrue || i.opcode == OpCodes.Brtrue_S),
            CodeMatch.IsLdloc(),
            CodeMatch.Calls(AccessTools.PropertyGetter(typeof(ItemSlot), nameof(ItemSlot.Itemstack))),
            CodeMatch.Calls(AccessTools.PropertyGetter(typeof(ItemStack), nameof(ItemStack.Collectible))),
            CodeMatch.LoadsField(AccessTools.Field(typeof(CollectibleObject), nameof(CollectibleObject.Attributes))),
            CodeMatch.LoadsConstant("isMountArmor"),
            CodeMatch.Calls(AccessTools.PropertyGetter(typeof(JsonObject), "Item")),
            CodeMatch.LoadsConstant(0),
            CodeMatch.Calls(AccessTools.Method(typeof(JsonObject), nameof(JsonObject.AsBool), [typeof(bool)]))
        ];
        return new CodeMatcher(instructions)
            .MatchStartForward(predicate)
            .ThrowIfInvalid("Missing Jaunt isMountArmor slot check.")
            .SetAndAdvance(OpCodes.Call, AccessTools.Method(typeof(JauntArmorCompatibility), nameof(IsMountArmor)))
            .RemoveInstructions(predicate.Length - 1)
            .InstructionEnumeration();
    }

    private static bool IsMountArmor(ItemSlot? slot)
        => slot is { Empty: false } && slot.Itemstack?.Collectible?.Attributes?["isMountArmor"]?.AsBool() == true;

    public void Dispose()
    {
        lock (Harmony)
        {
            if (disposed) return;
            disposed = true;
            if (--users == 0) Harmony.UnpatchAll(HarmonyId);
        }
    }
}
