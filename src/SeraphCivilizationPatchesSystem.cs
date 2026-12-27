using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

public sealed class SeraphCivilizationPatchesSystem : ModSystem
{
    private CraftingCountRenderer? renderer;
    private RknFloatingCountCompatibility? rknFloatingCounts;
    private ImmersiveMapWaypointRenderer? mapWaypointRenderer;
    private CoordinateDisplayCompatibility? coordinateDisplay;
    private RknCraftingCompatibility? rknCrafting;
    private ToolsmithCraftingCompatibility? toolsmithCrafting;
    private InformationRestrictions? serverInformation;
    private InformationRestrictions? clientInformation;
    private LoggingCarryOnCompatibility? loggingCarryOn;
    private LoggingProgressCompatibility? loggingProgress;
    private FlowerbedBloomCompatibility? flowerbedBloom;
    private FenceReinforcementCompatibility? fenceReinforcement;
    private InventoryInputDiagnostics? inventoryDiagnostics;
    private JauntArmorCompatibility? jauntArmor;
    private CatchLivestockCompatibility? catchLivestock;
    private ChiselToolsCompatibility? chiselTools;
    private JauntStaminaHudCompatibility? jauntStaminaHud;
    private BillpostingFontCompatibility? billpostingFont;
    private BillpostingInteractionCompatibility? billpostingInteraction;
    private KometHotkeyCompatibility? kometHotkeys;
    private KometFontCompatibility? kometFonts;
    private QuarryLoadShaders? quarryShaders;
    private QuarryShipCompatibility? quarryShip;
    private ICoreClientAPI? cartClient;
    private LegacyHorsePlowCleanup? legacyHorsePlowCleanup;
    private ChromiumSulfateCookingCompatibility? chromiumSulfate;
    private RusticCookeryCompatibility? rusticCookery;
    private DryingRackCompatibility? dryingRack;
    private PieBarrelTextureCompatibility? pieBarrelTexture;
    private EnvelopeEngravingCompatibility? envelopeEngraving;
    private CandelaClickUpTorchesCompatibility? candelaClickUpTorches;
    private VintageCanvasPaintCompatibility? vintageCanvasPaint;
    private VintageCanvasTextureCompatibility? vintageCanvasTexture;
    private LevelingSurvivalCompatibility? levelingSurvival;
    private LevelingSkillPanel? levelingPanel;
    private ClientMeshRecovery? clientMeshRecovery;
    private CapeRenderCompatibility? capeRenderCompatibility;
    private CreativeTabSelector? creativeTabSelector;
    private AnimalBreedingCrowdingCompatibility? animalBreedingCrowding;

    public override double ExecuteOrder() => 1.4;

    internal static bool UseIndependentMaps(IModLoader loader)
        => loader.IsModEnabled("immersivemaps") && !loader.IsModEnabled("vsscsmod");

    public override void Start(ICoreAPI api)
    {
        api.RegisterBlockBehaviorClass("VsscpmodQuarryShipCargo", typeof(QuarryShipCargoBehavior));
        // Keep the old save ID so existing loads can be placed and refunded.
        api.RegisterEntity("VsscpmodQuarryDrag", typeof(EntityQuarryDrag));
        api.RegisterEntityBehaviorClass("VsscpmodHorseCart", typeof(HorseCartBehavior));
        api.RegisterEntityBehaviorClass("VsscpmodHorseHitch", typeof(HorseHitchBehavior));
        ModCommands.Root(api);
        fenceReinforcement = FenceReinforcementCompatibility.TryCreate(api);
        jauntArmor = JauntArmorCompatibility.TryCreate(api);
        catchLivestock = CatchLivestockCompatibility.TryCreate(api);
        chiselTools = ChiselToolsCompatibility.TryCreate(api);
        loggingCarryOn = LoggingCarryOnCompatibility.TryCreate(api);
        quarryShip = QuarryShipCompatibility.TryCreate(api);
        chromiumSulfate = ChromiumSulfateCookingCompatibility.TryCreate(api);
        api.RegisterBlockEntityBehaviorClass("VsscpmodCookingTopDishMesh", typeof(CookingTopDishMesh));
        rusticCookery = RusticCookeryCompatibility.TryCreate(api);
        dryingRack = DryingRackCompatibility.TryCreate(api);
        vintageCanvasPaint = VintageCanvasPaintCompatibility.TryCreate(api);
        candelaClickUpTorches = CandelaClickUpTorchesCompatibility.TryCreate(api);
        billpostingInteraction = BillpostingInteractionCompatibility.TryCreate(api);
        levelingSurvival = LevelingSurvivalCompatibility.TryCreate(api);
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        animalBreedingCrowding = AnimalBreedingCrowdingCompatibility.TryCreate(api);
        flowerbedBloom = FlowerbedBloomCompatibility.TryCreate(api);
        if (!api.ModLoader.IsModEnabled("horseplow"))
            legacyHorsePlowCleanup = LegacyHorsePlowCleanup.Install(api);
        loggingCarryOn?.RegisterRecoveryCommand(api);
        serverInformation = new InformationRestrictions(api);
        rknCrafting = RknCraftingCompatibility.TryCreate(api);
        toolsmithCrafting = ToolsmithCraftingCompatibility.TryCreate(api);
        rknCrafting?.RegisterRecoveryCommand(api);
        api.Logger.Notification($"[vsscpmod] {Mod.Info.Version} loaded. Information restrictions are configurable with /vsscpmod info reload; RKN crafting support is optional.");
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        if (api.ModLoader.IsModEnabled("equusferus") && api.ModLoader.IsModEnabled("cartwrightscaravan"))
        {
            cartClient = api;
            api.Input.InWorldAction += FilterDragInput;
            api.ModLoader.GetModSystem<ModSystemSurvivalHandbook>().OnInitCustomPages += AddHorseCartGuide;
        }
        api.RegisterEntityRendererClass("VsscpmodQuarryDrag", typeof(QuarryDragRenderer));
        api.RegisterEntityRendererClass("VsscpmodHitchedCart", typeof(HitchedCartRenderer));
        quarryShaders = new QuarryLoadShaders(api);
        creativeTabSelector = CreativeTabSelector.TryCreate(api);
        clientMeshRecovery = ClientMeshRecovery.TryCreate(api);
        capeRenderCompatibility = CapeRenderCompatibility.TryCreate(api);
        levelingPanel = LevelingSkillPanel.TryCreate(api);
        vintageCanvasTexture = VintageCanvasTextureCompatibility.TryCreate(api);
        loggingProgress = LoggingProgressCompatibility.TryCreate(api);
        envelopeEngraving = EnvelopeEngravingCompatibility.TryCreate(api);
        pieBarrelTexture = PieBarrelTextureCompatibility.TryCreate(api);
        kometHotkeys = KometHotkeyCompatibility.TryCreate(api);
        kometFonts = KometFontCompatibility.TryCreate(api);
        jauntStaminaHud = JauntStaminaHudCompatibility.TryCreate(api);
        billpostingFont = BillpostingFontCompatibility.TryCreate(api);
        inventoryDiagnostics = new InventoryInputDiagnostics(api);
        clientInformation = new InformationRestrictions(api);
        coordinateDisplay = CoordinateDisplayCompatibility.TryCreate(api);
        rknCrafting = RknCraftingCompatibility.TryCreate(api);
        toolsmithCrafting = ToolsmithCraftingCompatibility.TryCreate(api);
        if (api.ModLoader.IsModEnabled("rkncrafting"))
        {
            renderer = new CraftingCountRenderer(api);
            api.Event.RegisterRenderer(renderer, EnumRenderStage.Ortho, "vsscpmod-crafting-counts");
            rknFloatingCounts = RknFloatingCountCompatibility.TryCreate(api, renderer);
            api.Logger.Notification("[vsscpmod] Floating crafting stack counts enabled.");
        }
        if (UseIndependentMaps(api.ModLoader))
        {
            mapWaypointRenderer = new ImmersiveMapWaypointRenderer(api);
            api.Event.RegisterRenderer(mapWaypointRenderer, EnumRenderStage.Ortho, "vsscpmod-immersive-map-waypoints");
            api.Logger.Notification("[vsscpmod] Immersive Maps waypoint strip enabled.");
        }
    }

    private void AddHorseCartGuide(List<GuiHandbookPage> pages)
    {
        var guide = new GuiHandbookTextPage {
            pageCode = "vsscpmod-horse-cart",
            Title = "vsscpmod:horse-cart-guide-title",
            Text = "vsscpmod:horse-cart-guide-text"
        };
        guide.Init(cartClient!);
        pages.Add(guide);
    }

    private void FilterDragInput(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (!on || action is not (EnumEntityAction.Sprint or EnumEntityAction.InWorldRightMouseDown) ||
            cartClient?.World.Player is not { } player || player.Entity.WatchedAttributes.GetLong(HorseCartBehavior.DragId) == 0 ||
            !player.Entity.Controls.CtrlKey || !cartClient.Input.InWorldMouseButton.Right) return;
        var selection = player.CurrentEntitySelection;
        if (action == EnumEntityAction.InWorldRightMouseDown && selection?.Entity is { } target)
        {
            string? point = HorseCartBehavior.SelectedPoint(target, selection);
            if (target.GetBehavior<HorseHitchBehavior>() != null && point == HorseHitchBehavior.Blanket) return;
            if (target.GetBehavior<HorseCartBehavior>() != null && point is "MainGripAP" or "RiderGripAP") return;
        }
        handled = EnumHandling.PreventDefault;
    }

    public override void Dispose()
    {
        if (cartClient != null)
        {
            cartClient.Input.InWorldAction -= FilterDragInput;
            cartClient.ModLoader.GetModSystem<ModSystemSurvivalHandbook>().OnInitCustomPages -= AddHorseCartGuide;
        }
        cartClient = null;
        quarryShaders?.Dispose();
        quarryShaders = null;
        creativeTabSelector?.Dispose();
        creativeTabSelector = null;
        capeRenderCompatibility?.Dispose();
        capeRenderCompatibility = null;
        clientMeshRecovery?.Dispose();
        clientMeshRecovery = null;
        levelingPanel?.Dispose();
        levelingPanel = null;
        levelingSurvival?.Dispose();
        levelingSurvival = null;
        vintageCanvasTexture?.Dispose();
        vintageCanvasTexture = null;
        vintageCanvasPaint?.Dispose();
        vintageCanvasPaint = null;
        candelaClickUpTorches?.Dispose();
        candelaClickUpTorches = null;
        envelopeEngraving?.Dispose();
        envelopeEngraving = null;
        pieBarrelTexture?.Dispose();
        pieBarrelTexture = null;
        chromiumSulfate?.Dispose();
        chromiumSulfate = null;
        rusticCookery?.Dispose();
        rusticCookery = null;
        dryingRack?.Dispose();
        dryingRack = null;
        toolsmithCrafting?.Dispose();
        toolsmithCrafting = null;
        quarryShip?.Dispose();
        quarryShip = null;
        legacyHorsePlowCleanup?.Dispose();
        legacyHorsePlowCleanup = null;
        kometHotkeys?.Dispose();
        kometHotkeys = null;
        kometFonts?.Dispose();
        kometFonts = null;
        jauntStaminaHud?.Dispose();
        jauntStaminaHud = null;
        jauntArmor?.Dispose();
        jauntArmor = null;
        catchLivestock?.Dispose();
        catchLivestock = null;
        chiselTools?.Dispose();
        chiselTools = null;
        billpostingFont?.Dispose();
        billpostingFont = null;
        billpostingInteraction?.Dispose();
        billpostingInteraction = null;
        inventoryDiagnostics?.Dispose();
        inventoryDiagnostics = null;
        loggingCarryOn?.Dispose();
        loggingCarryOn = null;
        loggingProgress?.Dispose();
        loggingProgress = null;
        flowerbedBloom?.Dispose();
        flowerbedBloom = null;
        fenceReinforcement?.Dispose();
        fenceReinforcement = null;
        clientInformation?.Dispose();
        clientInformation = null;
        serverInformation?.Dispose();
        animalBreedingCrowding?.Dispose();
        serverInformation = null;
        coordinateDisplay?.Dispose();
        coordinateDisplay = null;
        rknCrafting?.Dispose();
        rknCrafting = null;
        rknFloatingCounts?.Dispose();
        rknFloatingCounts = null;
        renderer?.Dispose();
        renderer = null;
        mapWaypointRenderer?.Dispose();
        mapWaypointRenderer = null;
        base.Dispose();
    }
}
