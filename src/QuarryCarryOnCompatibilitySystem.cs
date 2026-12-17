using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

/// <summary>
/// Makes placed Stone Quarry slabs directly carryable by Carry On. Slabs remain
/// placed in the world until Carry On picks them up, preserving their block-entity
/// inventory and render preset through Carry On's normal block serialization.
/// </summary>
public sealed class QuarryCarryOnCompatibilitySystem : ModSystem
{
    private const string CarryOnModId = "carryon";
    private const string StoneQuarryModId = "stonequarryrepckfipil";
    private static readonly string[] LegacyStoneQuarryModIds = ["stonequarry"];
    private ICoreServerAPI? server;
    private Type? carryable;

    // Carry On conditions its behaviors during AssetsFinalize. Run immediately
    // before it so its own filtering and client transform setup sees these blocks.
    public override double ExecuteOrder() => 0.04;

    public override void AssetsFinalize(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled(CarryOnModId) || !IsStoneQuarryEnabled(api.ModLoader)) return;

        Type? carryableType = Type.GetType("CarryOn.Common.Behaviors.BlockBehaviorCarryable, CarryOn");
        if (carryableType == null || !typeof(BlockBehavior).IsAssignableFrom(carryableType))
        {
            api.Logger.Warning("[vsscpmod] Carry On's carryable behavior was not found. Quarry slabs remain unchanged.");
            return;
        }

        var properties = JsonObject.FromJson("""{"slots":{"Hands":{},"Back":{}}}""");
        var initialize = carryableType.GetMethod("Initialize", [typeof(JsonObject)]);
        var constructor = carryableType.GetConstructor([typeof(Block)]);
        var enabledCondition = carryableType.GetProperty("EnabledCondition");
        if (initialize == null || constructor == null || enabledCondition == null)
        {
            api.Logger.Warning("[vsscpmod] Carry On's carryable behavior API is incompatible. Quarry slabs remain unchanged.");
            return;
        }

        int attached = 0;
        foreach (Block block in api.World.Blocks)
        {
            if (!IsSlab(block)) continue;
            if (block.GetBehavior(carryableType, withInheritance: false) == null)
            {
                AddBehavior(block, constructor, initialize, enabledCondition, properties);
                attached++;
            }
            if (api.Side == EnumAppSide.Client && !block.BlockBehaviors.Any(b => b is ClientMiningGuard))
                block.BlockBehaviors = [new ClientMiningGuard(block, carryableType), .. block.BlockBehaviors];
        }

        carryable = carryableType;
        api.Logger.Notification("[vsscpmod] Added Carry On pickup to {0} Stone Quarry slab blocks.", attached);
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        if (carryable == null) return;
        server = api;
        // Carry On itself checks BuildOrBreak before pickup. Only cancel actual mining.
        api.Event.BreakBlock += PreventBreakingSlab;
        QuarrySlabPlacement.Install(api);
    }

    public override void Dispose()
    {
        if (server == null) return;
        server.Event.BreakBlock -= PreventBreakingSlab;
        QuarrySlabPlacement.Uninstall();
        server = null;
    }

    private static void AddBehavior(Block block, System.Reflection.ConstructorInfo constructor,
        System.Reflection.MethodInfo initialize, System.Reflection.PropertyInfo enabledCondition, JsonObject properties)
    {
        var blockBehavior = (BlockBehavior)constructor.Invoke([block]);
        initialize.Invoke(blockBehavior, [properties.Clone()]);
        // Carry On removes conditional behaviors whose configured flag is false.
        // Null explicitly marks this compatibility behavior as unconditional.
        enabledCondition.SetValue(blockBehavior, null);
        block.BlockBehaviors = block.BlockBehaviors.Append(blockBehavior).ToArray();

        // Carry On's runtime lookup and some Vintage Story interaction paths use
        // collectible behaviors, so mirror the behavior there as its own instance.
        var collectibleBehavior = (CollectibleBehavior)constructor.Invoke([block]);
        initialize.Invoke(collectibleBehavior, [properties.Clone()]);
        enabledCondition.SetValue(collectibleBehavior, null);
        block.CollectibleBehaviors = block.CollectibleBehaviors.Append(collectibleBehavior).ToArray();
    }

    // Predicted destruction would remove every part locally, while the server
    // only resends the selected cell when it cancels a break.
    private sealed class ClientMiningGuard(Block slab, Type behavior) : BlockBehavior(slab)
    {
        public override void OnBlockBroken(IWorldAccessor world, BlockPos pos, IPlayer byPlayer,
            float dropQuantityMultiplier, ref EnumHandling handling)
        {
            if (byPlayer != null && block.GetCollectibleBehavior(behavior, false) != null)
                handling = EnumHandling.PreventSubsequent;
        }
    }

    private static bool IsSlab(Block block) => block.Code is { Domain: "stonequarry" } code
        && code.Path.StartsWith("stoneslab-", StringComparison.Ordinal);

    private void PreventBreakingSlab(IServerPlayer player, BlockSelection selection,
        ref float dropQuantityMultiplier, ref EnumHandling handling)
    {
        var blocks = player.Entity.World.BlockAccessor;
        Block block = blocks.GetBlock(selection.Position);
        if (block is BlockMultiblock part)
            block = blocks.GetBlock(selection.Position.AddCopy(part.OffsetInv));
        if (!IsSlab(block) || block.GetCollectibleBehavior(carryable!, false) == null) return;

        handling = EnumHandling.PreventSubsequent;
        Error(player, "ingameerror-noprivilege-buildbreak-vsscpmod-quarry-carryon-only");
    }

    internal static void Error(IServerPlayer player, string key)
        => player.SendIngameError(key, Lang.GetL(player.LanguageCode, "vsscpmod:" + key));

    private static bool IsStoneQuarryEnabled(IModLoader loader)
        => loader.IsModEnabled(StoneQuarryModId) || LegacyStoneQuarryModIds.Any(loader.IsModEnabled);
}
