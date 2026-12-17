using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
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
        var world = api.World;
        var entities = world.LoadedEntities.Values.ToArray();
        var plows = entities.Where(IsLegacyPlow).ToArray();
        var plowIds = plows.Select(e => e.EntityId).ToHashSet();
        var clothIds = new HashSet<int>();
        foreach (Entity plow in plows)
            foreach (string key in RopeIds)
            {
                int id = plow.WatchedAttributes.GetInt(key);
                if (id != 0) clothIds.Add(id);
            }

        // Some saves kept a cloth reference even after its Horse Plow entity
        // was removed. Match only ropes whose endpoint still identifies one
        // of the Horse Plow entities found in this loaded area.
        int removedRopes = 0;
        if (cloths != null)
        {
            var systems = HarmonyLib.AccessTools.Field(typeof(ClothManager), "clothSystems")?.GetValue(cloths)
                as System.Collections.IDictionary;
            if (systems != null)
                foreach (System.Collections.DictionaryEntry entry in systems)
                    if (entry.Value is ClothSystem rope
                        && rope.Ends.Any(point => point.PinnedToEntity?.EntityId is long id && plowIds.Contains(id)))
                        clothIds.Add(rope.ClothId);

            foreach (int id in clothIds)
            {
                ClothSystem? rope = cloths.GetClothSystem(id);
                if (rope == null) continue;
                rope.WalkPoints(point =>
                {
                    if (point.PinnedToEntity?.EntityId is long endpoint && plowIds.Contains(endpoint))
                        point.UnPin();
                });
                cloths.UnregisterCloth(id);
                removedRopes++;
            }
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
            if (item.Itemstack?.Collectible.Code is { Domain: "horseplow", Path: "creature-horseplow" })
            {
                world.DespawnEntity(item, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
                removedItems++;
            }

        api.Logger.Audit("[vsscpmod] Removed {0} legacy Horse Plow entities, {1} draft ropes and {2} unusable dropped plows for {3}.",
            removedPlows, removedRopes, removedItems, args.Caller.Player?.PlayerName ?? "unknown");
        return TextCommandResult.Success(Lang.GetL(args.LanguageCode, "vsscpmod:horseplow-cleanup-result",
            removedPlows, removedRopes, removedItems));
    }

    private static bool IsLegacyPlow(Entity entity)
        => entity.Code is { Domain: "horseplow", Path: "horseplow" };
}
