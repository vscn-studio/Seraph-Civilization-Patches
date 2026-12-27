using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.Common.Datastructures;
using Vintagestory.GameContent;

internal static class AnimalBreedingChecks
{
    private static readonly MethodInfo findMate =
        AccessTools.DeclaredMethod(typeof(EntityBehaviorMultiply), "GetRequiredEntityNearby")!;
    private static int nearestCalls;

    private static IWorldAccessor World(IGameCalendar calendar, System.Func<float, Entity[]> getCandidates)
        => Proxy.Create<IWorldAccessor>((method, args) =>
        {
            if (method.Name == "get_Calendar") return calendar;
            if (method.Name == "GetEntitiesAround")
            {
                float range = (float)args![1]!;
                var matches = (ActionConsumable<Entity>)args[3]!;
                return getCandidates(range).Where(entity => matches(entity)).ToArray();
            }
            if (method.Name == "GetNearestEntity")
            {
                nearestCalls++;
                return null;
            }
            return null;
        });

    private static Entity Candidate(bool animal)
    {
        var entity = (Entity)RuntimeHelpers.GetUninitializedObject(typeof(EntityAgent));
        entity.Tags = animal ? TagSetFast.All : TagSetFast.Empty;
        return entity;
    }

    private static EntityBehaviorMultiply Behavior(IWorldAccessor world)
    {
        var entity = (Entity)RuntimeHelpers.GetUninitializedObject(typeof(EntityAgent));
        entity.World = world;
        AccessTools.Property(typeof(Entity), "Pos")!.SetValue(entity, new EntityPos());
        entity.Pos.SetPos(32, 100, 32);
        entity.WatchedAttributes = new SyncedTreeAttribute();
        var behavior = new EntityBehaviorMultiply(entity);
        AccessTools.Field(typeof(EntityBehaviorMultiplyBase), "multiplyTree")!.SetValue(behavior, new TreeAttribute());
        AccessTools.Field(typeof(EntityBehaviorMultiply), "RequiresNearbyEntityCodes")!
            .SetValue(behavior, new[] { new AssetLocation("game:ram") });
        return behavior;
    }

    public static void Run(string genelibDll)
    {
        void Check(bool condition, string description)
        {
            if (!condition) throw new Exception("FAIL: " + description);
            Console.WriteLine("PASS: " + description);
        }

        Type? geneticType = null;
        if (!string.IsNullOrWhiteSpace(genelibDll))
        {
            Assembly.LoadFrom(Path.GetFullPath(genelibDll));
            geneticType = AccessTools.TypeByName("Genelib.GeneticMultiply");
            Check(geneticType != null, "installed Genelib reproduction behavior is available");
        }

        var tagRegistry = new ConcurrentTagRegistryFast(Proxy.Create<ILogger>((_, _) => null), "test");
        tagRegistry.TryRegister(["animal"]);
        bool geneticEnabled = geneticType != null;
        var loader = Proxy.Create<IModLoader>((method, args) =>
            method.Name == "IsModEnabled" ? geneticEnabled && (string)args![0]! == "genelib" : null);
        var logger = Proxy.Create<ILogger>((method, args) =>
        {
            return null;
        });
        var api = Proxy.Create<ICoreServerAPI>((method, _) => method.Name switch
        {
            "get_EntityTagRegistry" => tagRegistry,
            "get_ModLoader" => loader,
            "get_Logger" => logger,
            _ => null
        });

        var patchType = typeof(SeraphCivilizationPatchesSystem).Assembly
            .GetType("SeraphCivilizationPatches.AnimalBreedingCrowdingCompatibility", true)!;
        using var patch = (IDisposable)(patchType.GetMethod("TryCreate")!.Invoke(null, [api])
            ?? throw new Exception("FAIL: server breeding crowding patch did not install"));
        Check(Harmony.GetPatchInfo(findMate)?.Owners.Contains("vsscpmod.animal-breeding-crowding") == true,
            "native reproduction checks are patched");

        var calendar = Proxy.Create<IGameCalendar>((method, _) =>
            method.Name == "get_TotalDays" ? 100d : null);
        var dense = Enumerable.Range(0, 9).Select(_ => Candidate(animal: true)).ToArray();
        var denseWorld = World(calendar, range => range == 4f ? dense : []);
        var native = Behavior(denseWorld);
        nearestCalls = 0;
        object? result = findMate.Invoke(native, null);
        Check(result == null && nearestCalls == 0, "dense pen blocks vanilla mating before finding a partner");
        Check(Math.Abs(native.TotalDaysCooldownUntil - 100.125) < 0.0001,
            "crowding applies the native short retry cooldown");

        var spaced = Enumerable.Range(0, 8).Select(_ => Candidate(animal: true))
            .Concat(Enumerable.Range(0, 40).Select(_ => Candidate(animal: false))).ToArray();
        var openWorld = World(calendar, range => range == 4f ? spaced : []);
        native = Behavior(openWorld);
        nearestCalls = 0;
        findMate.Invoke(native, null);
        Check(nearestCalls == 1, "eight animals and non-animal entities do not block breeding");

        var outerDense = Enumerable.Range(0, 33).Select(_ => Candidate(animal: true)).ToArray();
        var outerWorld = World(calendar, range => range == 4f
            ? Enumerable.Range(0, 8).Select(_ => Candidate(animal: true)).ToArray()
            : outerDense);
        native = Behavior(outerWorld);
        nearestCalls = 0;
        findMate.Invoke(native, null);
        Check(nearestCalls == 0, "the wider eight-block crowding check also pauses breeding");

        if (geneticType != null)
        {
            var geneticMethod = AccessTools.DeclaredMethod(geneticType, "GetRequiredEntityNearby")!;
            Check(Harmony.GetPatchInfo(geneticMethod)?.Owners.Contains("vsscpmod.animal-breeding-crowding") == true,
                "Genelib reproduction checks receive a separate patch");
            var genetic = (EntityBehaviorMultiply)Activator.CreateInstance(geneticType, Behavior(denseWorld).entity)!;
            AccessTools.Field(typeof(EntityBehaviorMultiplyBase), "multiplyTree")!.SetValue(genetic, new TreeAttribute());
            nearestCalls = 0;
            geneticMethod.Invoke(genetic, null);
            Check(nearestCalls == 0, "dense pen blocks Genelib mating without running its partner search");
        }
    }
}
