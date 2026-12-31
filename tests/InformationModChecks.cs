using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

static class InformationModChecks
{
    private static string clockLine = "";
    private static string pageText = "";
    private static bool ReadCachedClock(ref string __result) { __result = clockLine; return false; }
    private static bool ReadPages(ItemStack __0) { pageText = __0.Attributes.GetString("text"); return false; }
    private static bool SkipDrawing() => false;

    public static void Run(string mods)
    {
        Assembly.Load("VintagestoryLib");
        Assembly.Load("VSEssentials");
        var astro = TestPackages.LoadAssembly(mods, "AstraTerra", "AstraTerra-*.zip");
        var extra = TestPackages.LoadAssembly(mods, "ExtraInfo", "Extra Info-*.zip");
        var fireworks = TestPackages.LoadAssembly(mods, "vintagefireworks", "vintagefireworks_*.zip");
        var patches = typeof(InformationAccessPacket).Assembly;
        var restrictions = patches.GetType("SeraphCivilizationPatches.InformationRestrictions", true)!;
        var display = patches.GetType("SeraphCivilizationPatches.InformationDisplayPatches", true)!;
        var client = RuntimeHelpers.GetUninitializedObject(restrictions);
        var harmony = new Harmony("vsscpmod.tests.information");
        var extraHarmony = new Harmony("extrainfo");
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name == "IsModEnabled" && a![0] is "astraterra" or "extrainfo" or "vintagefireworks");
        var world = Proxy.Create<IClientWorldAccessor>((m, _) => m.Name == "get_DefaultSpawnPosition" ? new EntityPos(1000, 100, 1000) : null);
        string chat = "";
        var api = Proxy.Create<ICoreClientAPI>((m, a) =>
        {
            if (m.Name == "ShowChatMessage") chat = (string)a![0]!;
            return m.Name switch { "get_ModLoader" => loader, "get_World" => world, "get_Side" => EnumAppSide.Client, _ => null };
        });
        Lang.AvailableLanguages["en"] = Proxy.Create<ITranslationService>((m, a) => m.Name switch
        {
            "HasTranslation" => true,
            "Get" when a![0] is "Teleports to {0}" => string.Format("Teleports to {0}", (object[])a[1]!),
            "Get" when a![0] is "vsscpmod:map-location-hidden" => "Hidden",
            "Get" => a![0],
            _ => null
        });
        Lang.ChangeLanguage("en");
        void Access(bool time, bool coordinates, bool exempt = false)
        {
            var packet = new InformationAccessPacket
            {
                HideTime = time, HideCoordinates = coordinates, Unrestricted = exempt,
                HideDebugInfo = true, BlockInformationCommands = true, RedactCoordinateNotifications = true
            };
            AccessTools.Method(restrictions, "ReceiveAccess").Invoke(client, [packet]);
        }

        try
        {
            var config = AccessTools.Property(extra.GetType("ExtraInfo.Systems.Core"), "Config");
            config.SetValue(null, Activator.CreateInstance(config.PropertyType));
            extraHarmony.CreateClassProcessor(extra.GetType("ExtraInfo.Systems.TranslocatorDestination.TranslocatorDestinationPatch", true)!).Patch();
            AccessTools.Field(restrictions, "client").SetValue(null, client);
            using var displays = (IDisposable)Activator.CreateInstance(display, [api, harmony])!;
            AccessTools.Field(restrictions, "displays").SetValue(client, displays);
            Access(true, true);

            var command = AccessTools.Method(restrictions, "ClientCommandRestricted");
            Check(command.Invoke(null, ["stars debug"]) is false && command.Invoke(null, ["stars sightings"]) is false,
                "observation and debug commands remain available with all restrictions enabled");
            var debug = AccessTools.Method(astro.GetType("AstraTerra.Commands.StarsDebugFormatter"), "FormatDebug");
            string diagnostics = (string)debug.Invoke(null, [31d, 0, 32d, "ok", null, null, false])!;
            Check(diagnostics.Contains("lat=31") && diagnostics.Contains("sidereal=32"), "debug latitude and sidereal angle stay visible");

            // Feed the actual clock and book entry points without creating a GPU context.
            var renderer = astro.GetType("AstraTerra.Client.Rendering.AstrolabePlannerRenderer", true)!;
            var readClock = AccessTools.Method(renderer, "ReadSkyClockLine");
            harmony.Patch(readClock, prefix: new HarmonyMethod(typeof(InformationModChecks), nameof(ReadCachedClock)));
            var planner = RuntimeHelpers.GetUninitializedObject(renderer);
            string Sky() => (string)readClock.Invoke(planner, [0.5d])!;
            clockLine = "12:30 (12:00 world) — daylight, sun +45.0°, sunset in 6.0 h";
            Check(Sky() == "daylight, sun +45.0°, sunset in 6.0 h", "local and world clocks hidden, sky details visible");
            clockLine = "12:30 — 白昼";
            Check(Sky() == "白昼", "localized astrolabe without a second clock");

            var observations = Activator.CreateInstance(astro.GetType("AstraTerra.Observation.ObservationLog", true)!)!;
            var record = AccessTools.Method(observations.GetType(), "Record").Invoke(observations,
                [40d, 50d, null, 3, 12.5d, 31d, 0.5d, 32d, null])!;
            var report = AccessTools.Method(astro.GetType("AstraTerra.Commands.SightingReport"), "Describe");
            string Sightings() => (string)report.Invoke(null, [observations])!;
            Check(Sightings().Contains("day 3, --:-- — alt") && !Sightings().Contains("12:30"), "sightings keep the day and angles");
            var book = new ItemStack(new Item { ItemId = 1, Code = new AssetLocation("game:book") });
            var service = astro.GetType("AstraTerra.Constellations.ConstellationBookService", true)!;
            AccessTools.Method(service, "WriteObservationLog", [typeof(ItemStack), observations.GetType(), typeof(string)])
                .Invoke(null, [book, observations, null]);
            var bookCtor = AccessTools.Constructor(typeof(GuiDialogReadonlyBook), [typeof(ItemStack), typeof(ICoreClientAPI), typeof(TranscribePressedDelegate)]);
            harmony.Patch(bookCtor, prefix: new HarmonyMethod(typeof(InformationModChecks), nameof(ReadPages)) { priority = Priority.Last });
            _ = new GuiDialogReadonlyBook(book, api);
            Check(pageText.Contains("day 3, --:--") && book.Attributes.GetString("text").Contains("12:30"), "journal copy hides the clock without changing stored pages");
            var ordinary = book.Clone();
            ordinary.Attributes.RemoveAttribute("astraterraBookId");
            _ = new GuiDialogReadonlyBook(ordinary, api);
            Check(pageText.Contains("12:30"), "ordinary books with matching text are untouched");

            var bookClient = astro.GetType("AstraTerra.Constellations.ConstellationBookClient", true)!;
            var journal = Activator.CreateInstance(astro.GetType("AstraTerra.Constellations.ConstellationJournal", true)!);
            var reader = Activator.CreateInstance(bookClient, [api, journal, null]);
            var response = AccessTools.Method(bookClient, "OnResponse");
            var packet = Activator.CreateInstance(response.GetParameters()[0].ParameterType)!;
            string description = (string)AccessTools.Method(record.GetType(), "Describe").Invoke(record, null)!;
            AccessTools.Field(packet.GetType(), "Message").SetValue(packet, $"Sighting #1 written down: {description}.");
            response.Invoke(reader, [packet]);
            Check(chat.Contains("day 3, --:--") && description.Contains("12:30"), "only the client confirmation is redacted");

            var player = (TestServerPlayer)RuntimeHelpers.GetUninitializedObject(typeof(TestServerPlayer));
            player.WorldData = Proxy.Create<IWorldPlayerData>((m, _) => m.Name == "get_CurrentGameMode" ? EnumGameMode.Survival : null);
            var translocator = new BlockEntityStaticTranslocator { Api = api, repairState = 4, tpLocation = new BlockPos(1234, 55, 654, 0) };
            string Destination()
            {
                var text = new StringBuilder();
                translocator.GetBlockInfo(player, text);
                return text.ToString();
            }
            Check(Destination().Contains("Teleports to Hidden") && !Destination().Contains("234, 55, -346"), "Extra Info destination hidden after its postfix");

            harmony.Patch(AccessTools.Method(typeof(GuiElementDynamicText), "RecomposeText"),
                prefix: new HarmonyMethod(typeof(InformationModChecks), nameof(SkipDrawing)));
            GuiElementDynamicText Dynamic(string name, string key, string text)
            {
                var composer = (GuiComposer)AccessTools.Constructor(typeof(GuiComposer), [typeof(ICoreClientAPI), typeof(ElementBounds), typeof(string)])
                    .Invoke([api, ElementBounds.Empty, name]);
                composer.AddDynamicText("", new CairoFont(), ElementBounds.Fixed(0, 0, 200, 20), key);
                var element = composer.GetDynamicText(key);
                element.SetNewText(text);
                return element;
            }
            var clock = fireworks.GetType("VintageFireworks.ShowClock", true)!;
            string serverTime = (string)AccessTools.Method(clock, "Format").Invoke(null, [45000000L, 0])!;
            string duration = (string)AccessTools.Method(clock, "Span").Invoke(null, [150000L])!;
            const string machine = "vfshow10, 100, 20";
            Check(Dynamic(machine, "clock", serverTime).GetText() == "12:30:00", "fireworks server clock");
            Check(Dynamic(machine, "durationText", duration + " min").GetText() == "2:30 min", "fireworks duration");
            Check(Dynamic(machine, "status", serverTime + " / " + duration).GetText() == "12:30:00 / 2:30", "scheduled show status");
            Check(Dynamic(machine, "status", "12:30:00 at 1, 2, 3").GetText() == "12:30:00 at Hidden", "show times do not exempt coordinate notifications");
            Check(Dynamic("vfshoweditor", "info", duration).GetText() == "2:30", "editor timeline");
            var other = Dynamic("other", "clock", serverTime);
            Check(other.GetText() == "", "unrelated clock still filtered");

            Access(false, true);
            Check(Sky() == clockLine && Sightings().Contains("12:30") && other.GetText() == serverTime, "time restored without waiting for a new minute");
            Check(Destination().Contains("Hidden"), "coordinate setting independent from time");
            Access(true, false);
            Check(Destination().Contains("234, 55, -346") && Sky() == "白昼", "coordinates restored independently of notifications");
            Access(true, true, exempt: true);
            _ = new GuiDialogReadonlyBook(book, api);
            Check(pageText.Contains("12:30") && Destination().Contains("234, 55, -346"), "exempt players see the original data");
        }
        finally
        {
            AccessTools.Field(restrictions, "client").SetValue(null, null);
            harmony.UnpatchAll(harmony.Id);
            extraHarmony.UnpatchAll(extraHarmony.Id);
        }
    }

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name);
    }
}
