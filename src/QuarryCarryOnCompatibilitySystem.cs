using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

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
            if (block.Code is not { Domain: "stonequarry" } code
                || !code.Path.StartsWith("stoneslab-", StringComparison.Ordinal)
                || block.GetBehavior(carryableType, withInheritance: false) != null) continue;

            AddBehavior(block, constructor, initialize, enabledCondition, properties);
            attached++;
        }

        api.Logger.Notification("[vsscpmod] Added Carry On pickup to {0} Stone Quarry slab blocks.", attached);
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        if (!api.ModLoader.IsModEnabled(CarryOnModId) || !IsStoneQuarryEnabled(api.ModLoader)) return;
        api.Event.CanPlaceOrBreakBlock += PreventBreakingSlab;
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

    private static bool PreventBreakingSlab(IServerPlayer player, BlockSelection selection, out string claimant)
    {
        claimant = string.Empty;
        Block block = player.Entity.World.BlockAccessor.GetBlock(selection.Position);
        // Carry On removes the block through SetBlock after capturing its complete
        // block-entity data, so denying player break requests does not block pickup.
        bool isSlab = block.Code is { Domain: "stonequarry" } code
            && code.Path.StartsWith("stoneslab-", StringComparison.Ordinal);
        if (isSlab) claimant = "custommessage-vsscpmod-quarry-carryon-only";
        return !isSlab;
    }

    private static bool IsStoneQuarryEnabled(IModLoader loader)
        => loader.IsModEnabled(StoneQuarryModId) || LegacyStoneQuarryModIds.Any(loader.IsModEnabled);
}
