using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed class DryingRackCompatibility : IDisposable
{
    private const string Id = "vsscpmod.drying-rack";
    private const string Rustic = "rusticcookery";
    private const string Primitive = "primitivesurvival";
    private static readonly Harmony Harmony = new(Id);
    private static readonly object Sync = new();
    private static int owners;
    private bool disposed;

    public static DryingRackCompatibility? TryCreate(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled("cottageindustry") ||
            !(api.ModLoader.IsModEnabled(Rustic) || api.ModLoader.IsModEnabled(Primitive))) return null;
        // Client and server both decide whether a stack can go on the rack.
        lock (Sync)
        {
            if (owners == 0)
            {
                try
                {
                    var rack = AccessTools.TypeByName("CottageIndustry.BEDryingRack");
                    if (!typeof(BlockEntityContainer).IsAssignableFrom(rack)) throw new TypeLoadException("CottageIndustry.BEDryingRack");
                    Harmony.Patch(AccessTools.DeclaredMethod(rack, "IsSmokable", [typeof(ItemStack)]),
                        postfix: new HarmonyMethod(typeof(DryingRackCompatibility), nameof(AllowExtraInputs)));
                    Harmony.Patch(AccessTools.DeclaredMethod(rack, "IsSmoked", [typeof(ItemStack)]),
                        postfix: new HarmonyMethod(typeof(DryingRackCompatibility), nameof(RecognizeOutput)));
                    Harmony.Patch(AccessTools.DeclaredMethod(rack, "SmokedForm", [typeof(ItemStack)]),
                        postfix: new HarmonyMethod(typeof(DryingRackCompatibility), nameof(SmokedForm)));
                    Harmony.Patch(AccessTools.DeclaredMethod(rack, "Finished", [typeof(ItemSlot)]),
                        prefix: new HarmonyMethod(typeof(DryingRackCompatibility), nameof(RecoverOnPickup)));
                }
                catch (Exception ex)
                {
                    Harmony.UnpatchAll(Id);
                    api.Logger.Warning("[vsscpmod] Cottage Industry smoking compatibility unavailable: {0}", ex.GetBaseException().Message);
                    return null;
                }
            }
            owners++;
            return new DryingRackCompatibility();
        }
    }

    // The rack's static predicate has no world argument. Use the item's own side to check the registry.
    private static readonly AccessTools.FieldRef<CollectibleObject, ICoreAPI> ItemApi =
        AccessTools.FieldRefAccess<CollectibleObject, ICoreAPI>("api");

    private static void AllowExtraInputs(ItemStack? __0, ref bool __result)
    {
        if (__result || __0?.Item is not { Code: { } code } item) return;
        if (!IsWholeFish(code) && !IsBundle(code)) return;
        if (ItemApi(item)?.World is { } world) __result = Output(world, code) != null;
    }

    // These codes lack the "-smoked" or "smoked-" delimiters checked by the rack's perish rate.
    private static void RecognizeOutput(ItemStack? __0, ref bool __result)
    {
        if (__result || __0?.Item?.Code is not { } code) return;
        __result = code.Domain switch
        {
            Rustic => code.Path.StartsWith("smokedfish-", StringComparison.Ordinal),
            Primitive => code.Path.StartsWith("smokedmeat-", StringComparison.Ordinal) ||
                         code.Path.StartsWith("curedsmokedmeat-", StringComparison.Ordinal),
            _ => false
        };
    }

    // CheckAir calls this only after reaching the rack's smoke threshold. Respect explicit transforms.
    private static void SmokedForm(BlockEntityContainer __instance, ItemStack __0, ref ItemStack? __result)
    {
        if (__result == null && __instance.Api.Side == EnumAppSide.Server)
            __result = ConvertStack(__instance.Api, __0);
    }

    // OnInteract checks Finished before taking a stack and synchronizing the affected slot.
    private static void RecoverOnPickup(BlockEntityContainer __instance, ItemSlot __0)
    {
        if (__instance.Api.Side == EnumAppSide.Server && __0.Itemstack is { } stack &&
            stack.Attributes.GetBool("cottageindustry:smoked") && ConvertStack(__instance.Api, stack, __0) is { } smoked)
            __0.Itemstack = smoked;
    }

    private static bool IsWholeFish(AssetLocation code) =>
        code.Domain == "game" && code.Path.StartsWith("fishraw-", StringComparison.Ordinal);

    private static bool IsBundle(AssetLocation code) => code is
        { Domain: Primitive, Path: "trussedmeat-redmeat-raw" or "trussedmeat-bushmeat-raw" or
                                  "trussedmeat-poultry-raw" or "trussedmeat-fish-raw" };

    private static Item? Output(IWorldAccessor world, AssetLocation code)
    {
        if (IsWholeFish(code)) return world.GetItem(new AssetLocation(Rustic, "smokedfish-" + code.Path["fishraw-".Length..]));
        if (IsBundle(code)) return world.GetItem(new AssetLocation(Primitive, "smokedmeat-" + code.Path["trussedmeat-".Length..]));
        return (code.Domain, code.Path) switch
        {
            (Rustic, "meatslab-redmeat-raw" or "meatslab-bushmeat-raw") =>
                world.GetItem(new AssetLocation(Rustic, code.Path[..^3] + "smoked")),
            ("game", "redmeat-raw" or "bushmeat-raw") =>
                world.GetItem(new AssetLocation("game", code.Path[..^3] + "smoked")) ??
                world.GetItem(new AssetLocation(Primitive, "smokedmeat-" + code.Path)),
            ("game", "poultry-raw") => world.GetItem(new AssetLocation(Primitive, "smokedmeat-poultry-raw")),
            ("game", "redmeat-cured" or "bushmeat-cured" or "poultry-cured") =>
                world.GetItem(new AssetLocation(Primitive, "curedsmokedmeat-" + code.Path[..^5] + "raw")),
            (Primitive, "fishfillet-raw") => world.GetItem(new AssetLocation(Primitive, "smokedmeat-fish-raw")),
            _ => null
        };
    }

    private static ItemStack? ConvertStack(ICoreAPI api, ItemStack raw, ItemSlot? slot = null)
    {
        if (raw.Item?.Code is not { } code) return null;
        // Old labeled stacks can now have an explicit Butchering transform. Give it the same priority as CheckAir.
        var transform = slot != null ? raw.Item.Attributes?["transformsWhenSmoked"].AsString() : null;
        var item = string.IsNullOrEmpty(transform) ? null : api.World.GetItem(new AssetLocation(transform));
        bool unpack = item == null && IsBundle(code);
        item ??= Output(api.World, code);
        if (item == null) return null;

        // Primitive Survival's smoker unpacks each bundle into four single portions on collection.
        int portions = unpack ? 4 : 1;
        if (raw.StackSize > item.MaxStackSize / portions) return null;
        var result = new ItemStack(item, raw.StackSize * portions);
        if (code.Domain == Rustic && raw.Attributes.HasAttribute("pieces"))
            result.Attributes.SetInt("pieces", raw.Attributes.GetInt("pieces"));
        // Match Rustic Cookery's smoke rack. Copying the raw transition tree would retain its short shelf life.
        var perish = item.GetTransitionableProperties(api.World, result, null)?.FirstOrDefault(p => p.Type == EnumTransitionType.Perish);
        if (perish != null)
        {
            perish.TransitionedStack?.Resolve(api.World, "vsscpmod smoked food");
            CollectibleObject.CarryOverFreshness(api, slot ?? new DummySlot(raw), result, perish);
            // Updating freshness can turn the input to rot during this very tick.
            if (raw.Collectible?.Code != code) return raw;
        }
        return result;
    }

    public void Dispose()
    {
        lock (Sync)
        {
            if (disposed) return;
            disposed = true;
            if (--owners == 0) Harmony.UnpatchAll(Id);
        }
    }
}
