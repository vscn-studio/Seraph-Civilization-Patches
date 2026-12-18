using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

/// <summary>Removes saved Horse Plow entities and the visual cloth ropes they own
/// after Horse Plow has been removed from a world.</summary>
internal sealed class LegacyHorsePlowCleanup : IDisposable
{
    private const string ClothKey = "clothSystems";
    private const string CleanupKey = "vsscpmod:cleanupHorsePlowRopes";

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
            .WithDescription("Remove legacy plows and clean up draft ropes now and as more regions load")
            .RequiresPrivilege(Privilege.controlserver)
            .HandleWith(CleanLoadedArea).EndSubCommand();
        api.Event.MapRegionLoaded += OnRegionLoaded;
    }

    internal static LegacyHorsePlowCleanup Install(ICoreServerAPI api) => new(api);

    public void Dispose() => api.Event.MapRegionLoaded -= OnRegionLoaded;

    private TextCommandResult CleanLoadedArea(TextCommandCallingArgs args)
    {
        if (api.ModLoader.IsModEnabled("horseplow"))
            return TextCommandResult.Error(Lang.GetL(args.LanguageCode, "vsscpmod:horseplow-cleanup-mod-enabled"));

        ClothManager? cloths = api.ModLoader.GetModSystem<ClothManager>();
        if (cloths == null || HarmonyLib.AccessTools.Field(typeof(ClothManager), ClothKey)?.GetValue(cloths)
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

        bool Matches(ClothSystem rope) => IsPlowEndpoint(rope.FirstPoint) || IsPlowEndpoint(rope.LastPoint)
            || IsDraftRope(rope, storedIds.Contains(rope.ClothId));

        // ClothManager keeps a separate serialized snapshot until region unload.
        // A moving horse can leave copies in more than one region.
        api.WorldManager.SaveGame.StoreData(CleanupKey, new byte[] { 1 });
        int savedCopies = 0, failedRegions = 0;
        foreach (var region in api.WorldManager.AllLoadedMapRegions.Values)
        {
            var removed = CleanRegion(region, Matches);
            if (removed == null) failedRegions++;
            else savedCopies += removed.Count;
        }

        // UnregisterCloth mutates this dictionary and broadcasts the removal to clients.
        var loadedCloths = systems.Values.ToArray();
        int removedRopes = 0;
        foreach (ClothSystem rope in loadedCloths)
        {
            if (!Matches(rope)) continue;
            Unregister(cloths, rope);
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

        api.Logger.Audit("[vsscpmod] Scanned {3} cloth systems. Removed {0} legacy Horse Plow entities, {1} draft ropes, {2} dropped plows and {4} saved rope records for {5}. Skipped {6} unreadable regions.",
            removedPlows, removedRopes, removedItems, loadedCloths.Length, savedCopies, args.Caller.Player?.PlayerName ?? "unknown", failedRegions);
        string summary = Lang.GetL(args.LanguageCode, "vsscpmod:horseplow-cleanup-result",
            removedPlows, removedRopes, removedItems, loadedCloths.Length, savedCopies);
        return failedRegions == 0 ? TextCommandResult.Success(summary)
            : TextCommandResult.Error(summary + " " + Lang.GetL(args.LanguageCode, "vsscpmod:horseplow-cleanup-skipped", failedRegions));
    }

    private void OnRegionLoaded(Vec2i coord, IMapRegion region)
    {
        if (api.WorldManager.SaveGame.GetData(CleanupKey) is not [1] || api.ModLoader.IsModEnabled("horseplow")) return;

        // ClothManager runs first (order 0.4). Recheck the live rope in case its ID
        // has been reused. Never persist an ID blacklist across world restarts.
        var removed = CleanRegion(region, rope => IsDraftRope(rope, false));
        if (removed is not { Count: > 0 }) return;
        var cloths = api.ModLoader.GetModSystem<ClothManager>();
        foreach (int id in removed)
            if (cloths?.GetClothSystem(id) is { } rope && IsDraftRope(rope, false))
                Unregister(cloths, rope);
        api.Logger.Audit("[vsscpmod] Removed {0} saved Horse Plow rope records while loading region {1}.", removed.Count, coord);
    }

    private IReadOnlyList<int>? CleanRegion(IMapRegion region, Predicate<ClothSystem> matches)
    {
        if (region.GetModdata(ClothKey) is not { Length: > 0 } data) return [];
        try
        {
            var saved = SerializerUtil.Deserialize<List<ClothSystem>>(data);
            var removed = new List<int>();
            saved.RemoveAll(rope => {
                if (!matches(rope)) return false;
                removed.Add(rope.ClothId);
                return true;
            });
            if (removed.Count == 0) return [];

            // Both map region APIs mark the region dirty for the next world save.
            if (saved.Count == 0) region.RemoveModdata(ClothKey);
            else region.SetModdata(ClothKey, SerializerUtil.Serialize(saved));
            return removed;
        }
        catch (Exception ex)
        {
            api.Logger.Warning("[vsscpmod] Could not filter saved cloth data. Skipping region. {0}", ex.Message);
            return null;
        }
    }

    private static void Unregister(ClothManager cloths, ClothSystem rope)
    {
        rope.FirstPoint.UnPin();
        rope.LastPoint.UnPin();
        cloths.UnregisterCloth(rope.ClothId);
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
