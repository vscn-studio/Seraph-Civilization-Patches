using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

internal sealed class FlowerbedBloomCompatibility : IDisposable
{
    private const string Id = "vsscpmod.flowerbed-bloom";
    private readonly Harmony harmony = new(Id);
    private static FlowerbedBloomCompatibility? active;
    private readonly ILogger logger;
    private readonly FieldInfo server, config, onlyBlooms;
    private readonly Type seasonal;
    private readonly MethodInfo blooming;
    private bool warned;

    private FlowerbedBloomCompatibility(ILogger logger)
    {
        this.logger = logger;
        var life = AccessTools.TypeByName("SeasonalFlowers.FlowerLife") ?? throw new TypeLoadException("FlowerLife");
        seasonal = life.Assembly.GetType("SeasonalFlowers.ISeasonalFlower", true)!;
        server = life.GetField("Server", BindingFlags.Static | BindingFlags.Public) ?? throw new MissingFieldException("FlowerLife.Server");
        config = life.GetField("Config") ?? throw new MissingFieldException("FlowerLife.Config");
        onlyBlooms = config.FieldType.GetField("OnlyBloomsAsBeeFood") ?? throw new MissingFieldException("OnlyBloomsAsBeeFood");
        blooming = life.GetMethod("Blooming", [typeof(Block), typeof(int), typeof(int), typeof(int)])
            ?? throw new MissingMethodException("FlowerLife.Blooming");
        if (blooming.ReturnType != typeof(bool) || onlyBlooms.FieldType != typeof(bool))
            throw new MissingMemberException("Seasonal Flowers bloom contract");
    }

    public static FlowerbedBloomCompatibility? TryCreate(ICoreServerAPI api)
    {
        if (!api.ModLoader.IsModEnabled("flowerbeds") || !api.ModLoader.IsModEnabled("seasonalflowers")) return null;
        FlowerbedBloomCompatibility? patch = null;
        try
        {
            var bed = AccessTools.TypeByName("flowerbeds.BlockEntityPlantContainerBase");
            var count = bed?.GetMethod("GetBeeFeedFlowerCount", Type.EmptyTypes);
            if (count?.ReturnType != typeof(int) || !typeof(BlockEntityContainer).IsAssignableFrom(bed))
                throw new MissingMethodException("Flowerbeds.GetBeeFeedFlowerCount");
            patch = new(api.Logger);
            patch.harmony.Patch(count, postfix: new HarmonyMethod(typeof(FlowerbedBloomCompatibility), nameof(Filter)));
            active = patch;
            api.Logger.Notification("[vsscpmod] Flowerbed bee food follows Seasonal Flowers' OnlyBloomsAsBeeFood setting.");
            return patch;
        }
        catch (Exception ex)
        {
            patch?.harmony.UnpatchAll(Id);
            api.Logger.Warning("[vsscpmod] Flowerbed bloom integration unavailable: {0}", ex.GetBaseException().Message);
            return null;
        }
    }

    private static void Filter(BlockEntityContainer __instance, ref int __result)
    {
        if (active is not { } patch || __result <= 0 || __instance.Api?.Side != EnumAppSide.Server) return;
        try
        {
            if (patch.server.GetValue(null) is not { } life || patch.config.GetValue(life) is not { } rules ||
                patch.onlyBlooms.GetValue(rules) is not true) return;
            var pos = __instance.Pos;
            var slots = __instance.Inventory;
            int excluded = 0;
            // Flowerbeds counts the first four slots. Leave decorations and non-seasonal plants alone.
            for (int i = 0; i < Math.Min(4, slots.Count); i++)
            {
                if (slots[i].Itemstack?.Block is { } flower && flower.Attributes?.IsTrue("beeFeed") == true &&
                    patch.seasonal.IsInstanceOfType(flower) &&
                    patch.blooming.Invoke(life, [flower, pos.X, pos.Y, pos.Z]) is false) excluded++;
            }
            __result = Math.Max(0, __result - excluded);
        }
        catch (Exception ex)
        {
            if (patch.warned) return;
            patch.warned = true;
            patch.logger.Warning("[vsscpmod] Retaining Flowerbeds' original bee food count: {0}", ex.GetBaseException().Message);
        }
    }

    public void Dispose()
    {
        if (active != this) return;
        active = null;
        harmony.UnpatchAll(Id);
    }
}
