using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

/// <summary>Removes saved Horse Plow entities and the visual cloth ropes they own
/// after Horse Plow has been removed from a world.</summary>
internal sealed class LegacyHorsePlowCleanup
{
    private static readonly string[] RopeIds =
    [
        "horsePlowLeftRopeClothId",
        "horsePlowLeftSecondaryRopeClothId",
        "horsePlowRightRopeClothId",
        "horsePlowRightSecondaryRopeClothId"
    ];

    private readonly ICoreServerAPI api;
    private LegacyHorsePlowCleanup(ICoreServerAPI api)
    {
        this.api = api;
        ModCommands.Root(api).BeginSubCommand("horseplowcleanup")
            .WithDescription("Remove Horse Plow entities and their leftover draft ropes from loaded areas")
            .RequiresPrivilege(Privilege.controlserver)
            .HandleWith(CleanLoadedArea).EndSubCommand();
    }

    internal static LegacyHorsePlowCleanup Install(ICoreServerAPI api) => new(api);

    private TextCommandResult CleanLoadedArea(TextCommandCallingArgs args)
    {
        if (api.ModLoader.IsModEnabled("horseplow"))
            return TextCommandResult.Error(Lang.GetL(args.LanguageCode, "vsscpmod:horseplow-cleanup-mod-enabled"));

        ClothManager? cloths = api.ModLoader.GetModSystem<ClothManager>();
        if (cloths == null || HarmonyLib.AccessTools.Field(typeof(ClothManager), "clothSystems")?.GetValue(cloths)
            is not IDictionary<int, ClothSystem> systems)
            return TextCommandResult.Error(Lang.GetL(args.LanguageCode, "vsscpmod:horseplow-cleanup-unavailable"));

        var world = api.World;
        var entities = world.LoadedEntities.Values.ToArray();
        var plows = entities.Where(IsLegacyPlow).ToArray();
        var plowIds = plows.Select(e => e.EntityId).ToHashSet();
        var storedIds = new HashSet<int>();
        foreach (Entity plow in plows)
            foreach (string key in RopeIds)
            {
                int id = plow.WatchedAttributes.GetInt(key);
                if (id != 0) storedIds.Add(id);
            }

        bool IsPlowEndpoint(ClothPoint point) =>
            (point.PinnedToEntity is { } entity && IsLegacyPlow(entity))
            || (point.pinnedToEntityId != 0 && plowIds.Contains(point.pinnedToEntityId));

        // UnregisterCloth mutates this dictionary and broadcasts the removal to clients.
        var loadedCloths = systems.Values.ToArray();
        int removedRopes = 0;
        foreach (ClothSystem rope in loadedCloths)
        {
            if (!IsPlowEndpoint(rope.FirstPoint) && !IsPlowEndpoint(rope.LastPoint)
                && !IsDraftRope(rope, storedIds.Contains(rope.ClothId))) continue;

            rope.FirstPoint.UnPin();
            rope.LastPoint.UnPin();
            cloths.UnregisterCloth(rope.ClothId);
            removedRopes++;
        }

        int removedPlows = 0;
        foreach (Entity plow in plows)
        {
            world.DespawnEntity(plow, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            removedPlows++;
        }

        // Remove unusable dropped plow items left by the removed item class.
        int removedItems = 0;
        foreach (EntityItem item in entities.OfType<EntityItem>())
            if (item.Itemstack?.Collectible?.Code is { Domain: "horseplow", Path: "creature-horseplow" })
            {
                world.DespawnEntity(item, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
                removedItems++;
            }

        api.Logger.Audit("[vsscpmod] Scanned {3} cloth systems. Removed {0} legacy Horse Plow entities, {1} draft ropes and {2} unusable dropped plows for {4}.",
            removedPlows, removedRopes, removedItems, loadedCloths.Length, args.Caller.Player?.PlayerName ?? "unknown");
        return TextCommandResult.Success(Lang.GetL(args.LanguageCode, "vsscpmod:horseplow-cleanup-result",
            removedPlows, removedRopes, removedItems, loadedCloths.Length));
    }

    private static bool IsLegacyPlow(Entity entity)
        => entity.Code is { Domain: "horseplow", Path: "horseplow" };

    private static bool IsDraftRope(ClothSystem rope, bool storedOnPlow)
    {
        // Cloth IDs can be reused. A normal lead or fence tie must survive a stale ID.
        if (rope.CanPull || rope.CanRip || rope.FirstPoint.PinnedToBlockPos != null
            || rope.LastPoint.PinnedToBlockPos != null) return false;
        if (storedOnPlow) return true;

        // Horse Plow 1.1.2 saves visual ropes horse-first. The offsets and flags
        // survive region reloads and UnPin even when neither entity can be resolved.
        if (!rope.FirstPoint.NoAttachTransform || rope.LastPoint.NoAttachTransform
            || rope.LastPoint.pinnedToOffset is not { } offset) return false;

        // The four plow anchors (±0.41 or ±1.34, 0.70, 1.46) rotate with yaw.
        // Compare their horizontal radii, independent of the stretched world positions.
        const float tolerance = 0.001f;
        float radiusSquared = offset.X * offset.X + offset.Z * offset.Z;
        return MathF.Abs(offset.Y - 0.70f) < tolerance
            && (MathF.Abs(radiusSquared - (0.41f * 0.41f + 1.46f * 1.46f)) < tolerance
                || MathF.Abs(radiusSquared - (1.34f * 1.34f + 1.46f * 1.46f)) < tolerance);
    }
}
