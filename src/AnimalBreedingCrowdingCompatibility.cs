using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed class AnimalBreedingCrowdingCompatibility : IDisposable
{
    private const string HarmonyId = "vsscpmod.animal-breeding-crowding";
    private static readonly Harmony harmony = new(HarmonyId);
    private static readonly float[] crowdingDistanceChecks = [4f, 8f];
    private static TagSetFast animalTags;

    public static AnimalBreedingCrowdingCompatibility? TryCreate(ICoreServerAPI api)
    {
        if (harmony.GetPatchedMethods().Any()) return new AnimalBreedingCrowdingCompatibility();
        try
        {
            animalTags = api.EntityTagRegistry.CreateTagSet(["animal"]);
            var native = AccessTools.DeclaredMethod(typeof(EntityBehaviorMultiply), "GetRequiredEntityNearby")
                ?? throw new MissingMethodException(typeof(EntityBehaviorMultiply).FullName, "GetRequiredEntityNearby");
            harmony.Patch(native, prefix: new HarmonyMethod(typeof(AnimalBreedingCrowdingCompatibility), nameof(BeforeFindMate)));

            if (api.ModLoader.IsModEnabled("genelib"))
            {
                try
                {
                    var geneticMultiply = AccessTools.TypeByName("Genelib.GeneticMultiply")
                        ?? throw new TypeLoadException("Genelib.GeneticMultiply");
                    var custom = AccessTools.DeclaredMethod(geneticMultiply, "GetRequiredEntityNearby")
                        ?? throw new MissingMethodException(geneticMultiply.FullName, "GetRequiredEntityNearby");
                    harmony.Patch(custom, prefix: new HarmonyMethod(typeof(AnimalBreedingCrowdingCompatibility), nameof(BeforeFindMate)));
                }
                catch (Exception exception)
                {
                    api.Logger.Warning("[vsscpmod] Genelib breeding crowding compatibility unavailable. {0}", exception.GetBaseException().Message);
                }
            }

            api.Logger.Notification("[vsscpmod] Overcrowded animal breeding pause enabled.");
            return new AnimalBreedingCrowdingCompatibility();
        }
        catch (Exception exception)
        {
            harmony.UnpatchAll(HarmonyId);
            api.Logger.Warning("[vsscpmod] Animal breeding crowding compatibility unavailable. {0}", exception.GetBaseException().Message);
            return null;
        }
    }

    private static bool BeforeFindMate(EntityBehaviorMultiply __instance, ref Entity? __result)
    {
        Entity mother = __instance.entity;
        var world = mother.World;
        if (world == null || world.Calendar is not { } calendar) return true;

        foreach (float distance in crowdingDistanceChecks)
        {
            Entity[] nearby = world.GetEntitiesAround(mother.Pos.XYZ, distance, distance / 2f,
                entity => animalTags.Overlaps(entity.Tags));
            float allowedCount = distance * distance * 4f / 8f;
            if (nearby.Length <= allowedCount) continue;

            __instance.TotalDaysCooldownUntil = calendar.TotalDays + 0.125;
            __result = null;
            return false;
        }

        return true;
    }

    public void Dispose() => harmony.UnpatchAll(HarmonyId);
}
