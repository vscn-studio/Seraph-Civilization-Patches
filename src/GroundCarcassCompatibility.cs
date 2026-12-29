using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

// Butchering turns a dead animal into an ItemButcherable. The knife only asks
// entities and blocks for IHarvestable, never the contents of a ground pile.
internal sealed class GroundCarcassCompatibility : IDisposable
{
    private const string Origin = "vsscpmodHarvest";
    private static readonly Harmony harmony = new("vsscpmod.ground-carcass");
    private static readonly HashSet<GroundCarcassCompatibility> owners = [];

    internal static GroundCarcassCompatibility? TryCreate(ICoreAPI api)
    {
        if (!api.ModLoader.IsModEnabled("butchering")) return null;
        if (owners.Count == 0)
        {
            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(ItemKnife), "getIHarvestable"),
                    postfix: new(typeof(GroundCarcassCompatibility), nameof(FindCarcass)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockEntityGroundStorage), nameof(BlockEntityGroundStorage.OnPlayerInteractStart)),
                    prefix: new(typeof(GroundCarcassCompatibility), nameof(PreferKnife)));
                harmony.Patch(AccessTools.Method("Butchering.src.common.entitybehavior.EntityBehaviorButcherable:OnInteract"),
                    transpiler: new(typeof(GroundCarcassCompatibility), nameof(KeepOrigin)));
            }
            catch (Exception ex)
            {
                harmony.UnpatchAll(harmony.Id);
                api.Logger.Warning("[vsscpmod] Ground carcass harvesting unavailable: {0}", ex.GetBaseException().Message);
                return null;
            }
        }
        var owner = new GroundCarcassCompatibility();
        owners.Add(owner);
        return owner;
    }

    public void Dispose()
    {
        if (owners.Remove(this) && owners.Count == 0) harmony.UnpatchAll(harmony.Id);
    }

    // The item already carries the drops, weight, generation and antlers. Retain
    // the original species and death modifiers for native field harvesting too.
    private static IEnumerable<CodeInstruction> KeepOrigin(IEnumerable<CodeInstruction> instructions)
    {
        int count = 0;
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.opcode != OpCodes.Newobj || instruction.operand is not ConstructorInfo ctor ||
                ctor.DeclaringType != typeof(ItemStack)) continue;
            count++;
            yield return new(OpCodes.Dup);
            yield return new(OpCodes.Ldarg_0);
            yield return new(OpCodes.Call, AccessTools.Method(typeof(GroundCarcassCompatibility), nameof(Remember)));
        }
        if (count != 1) throw new InvalidOperationException("Unknown Butchering pickup method.");
    }

    private static void Remember(ItemStack stack, EntityBehavior pickup)
    {
        var animal = pickup.entity;
        var origin = stack.Attributes.GetOrAddTreeAttribute(Origin);
        origin.SetString("code", animal.Code.ToString());
        foreach (string key in new[] { "deathReason", "deathDamageType", "deathByEntity", "deathByPlayer" })
            if (animal.WatchedAttributes[key] is { } value) origin[key] = value.Clone();
        var config = animal.SidedProperties.BehaviorsAsJsonObj?.FirstOrDefault(b => b["code"].AsString() == "harvestable");
        origin.SetFloat("duration", config?["duration"].AsFloat(5) ?? 5);
    }

    private static bool Fresh(ItemStack? stack) =>
        stack is { StackSize: 1, Item.Code.Domain: "butchering" } && stack.Item.Variant["state"] == "dead" &&
        stack.Item.GetType().FullName == "Butchering.src.common.item.ItemButcherable" &&
        !stack.Attributes.GetBool("vsslssmodCarcassConsumed") &&
        stack.Attributes.GetString("AnimalDrops") is { Length: > 2 } drops && drops[0] == '[' && drops[^1] == ']';

    private static bool PreferKnife(BlockEntityGroundStorage __instance, IPlayer player, BlockSelection bs) =>
        !player.Entity.Controls.ShiftKey || player.InventoryManager.ActiveHotbarSlot.Itemstack?.Item is not ItemKnife ||
        !Fresh(__instance.GetSlotAt(bs)?.Itemstack);

    private static void FindCarcass(EntityAgent byEntity, BlockSelection? blockSel, EntitySelection? entitySel,
        ref IHarvestable? __result)
    {
        if (__result != null || entitySel != null || blockSel?.Position == null ||
            byEntity is not EntityPlayer || !byEntity.Controls.ShiftKey ||
            byEntity.World.BlockAccessor.GetBlockEntity(blockSel.Position) is not BlockEntityGroundStorage pile ||
            pile.GetSlotAt(blockSel) is not { Itemstack: { } stack } slot || !Fresh(stack)) return;
        __result = new Carcass(pile, slot, stack);
    }

    private sealed class Carcass(BlockEntityGroundStorage pile, ItemSlot slot, ItemStack stack) : IHarvestable
    {
        private bool Available(IPlayer player) =>
            ReferenceEquals(pile.Api.World.BlockAccessor.GetBlockEntity(pile.Pos), pile) &&
            ReferenceEquals(slot.Itemstack, stack) && Fresh(stack) &&
            pile.Api.World.Claims.TryAccess(player, pile.Pos, EnumBlockAccessFlags.Use | EnumBlockAccessFlags.BuildOrBreak) &&
            BlockBehaviorReinforcable.AllowRightClickPickup(pile.Api.World, pile.Pos, player);

        public bool IsHarvestable(ItemSlot tool, Entity actor) => tool.Itemstack?.Item is ItemKnife &&
            actor is EntityPlayer { Player: { } player } && Available(player);

        public float GetHarvestDuration(ItemSlot tool, Entity actor) =>
            (stack.Attributes.GetTreeAttribute(Origin)?.GetFloat("duration", 5) ?? 5) * actor.Stats.GetBlended("animalHarvestingTime");

        public void SetHarvested(IPlayer byPlayer, float dropQuantityMultiplier = 1)
        {
            var world = pile.Api.World;
            if (world.Side != EnumAppSide.Server || byPlayer.InventoryManager.ActiveHotbarSlot.Itemstack?.Item is not ItemKnife ||
                !Available(byPlayer)) return;
            var drops = new List<ItemStack>();
            try
            {
                var animal = new HarvestSource(pile, stack);
                var harvest = new EntityBehaviorHarvestable(animal);
                var config = JsonObject.FromJson("{\"drops\":" + stack.Attributes.GetString("AnimalDrops") + "}");
                if (!config["drops"].IsArray() || config["drops"].AsArray() is not { Length: > 0 }) return;
                harvest.Initialize(animal.Properties, config);
                harvest.SetHarvested(byPlayer);
                foreach (var item in harvest.Inventory)
                    if (!item.Empty) drops.Add(item.Itemstack);
                for (int i = 0; stack.Attributes.GetItemstack("harvestableinventory-" + i) is { } extra; i++)
                {
                    var copy = extra.Clone();
                    if (!copy.ResolveBlockOrItem(world)) return;
                    drops.Add(copy);
                }
            }
            catch (Exception ex)
            {
                world.Logger.Warning("[vsscpmod] Could not read {0} field drops, retaining carcass: {1}",
                    stack.Collectible.Code, ex.GetBaseException());
                return;
            }
            if (!Available(byPlayer)) return;
            slot.TakeOutWhole();
            slot.MarkDirty();
            if (pile.Inventory.Empty)
            {
                world.BlockAccessor.SetBlock(0, pile.Pos);
                world.BlockAccessor.TriggerNeighbourBlockUpdate(pile.Pos);
            }
            else pile.MarkDirty(true);
            foreach (var drop in drops) world.SpawnItemEntity(drop, pile.Pos);
        }
    }

    // Never spawn a second animal. Run the game's own drop rolls against an
    // isolated inventory, including Butchering's configured field multiplier.
    private sealed class HarvestSource : EntityAgent
    {
        internal HarvestSource(BlockEntityGroundStorage pile, ItemStack stack)
        {
            Api = pile.Api;
            World = Api.World;
            Alive = false;
            Pos.SetPos(pile.Pos);
            var origin = stack.Attributes.GetTreeAttribute(Origin);
            Code = origin?.GetString("code") is { } code ? new AssetLocation(code) : stack.Item.Code;
            var type = origin == null ? null : World.GetEntityType(Code);
            Properties = new EntityProperties { Code = Code, Attributes = type?.Attributes,
                Server = new(type?.Server?.BehaviorsAsJsonObj ?? [], new()) };
            if (origin != null)
                foreach (var field in origin)
                    if (field.Key.StartsWith("death", StringComparison.Ordinal)) WatchedAttributes[field.Key] = field.Value.Clone();
            WatchedAttributes.SetFloat("animalWeight", stack.Attributes.GetFloat("animalWeight", 1));
            WatchedAttributes.SetInt("generation", stack.Attributes.GetInt("generation"));
            AddBehavior(World.ClassRegistry.CreateEntityBehavior(this, "butcherable"));
        }
    }
}
