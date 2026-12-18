using System.IO.Compression;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SeraphCivilizationPatches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Data = Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.Client.NoObf;
using Vintagestory.Common;
using Vintagestory.ServerMods.NoObf;

static class ScaffoldingChecks
{
    private sealed class TestMod : Mod { }

    public static void Run(string game, string zipPath)
    {
        static void Check(bool ok, string description)
        {
            if (!ok) throw new Exception("FAIL: " + description);
        }

        using var zip = ZipFile.OpenRead(zipPath);
        byte[] Read(string path)
        {
            using var stream = zip.GetEntry(path)!.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        var metadata = JsonUtil.FromBytes<ModInfo>(Read("modinfo.json"))!;
        Check(metadata.ModID == "scaffolding" && metadata.Version == "1.4.1", "requires Scaffolding 1.4.1");
        var block = JsonUtil.FromBytes<JObject>(Read("assets/scaffolding/blocktypes/scaffolding.json"))!;
        var assets = new Dictionary<AssetLocation, Asset>();
        foreach (var part in new[] { "plain", "top3", "bot" })
        {
            var loc = new AssetLocation($"scaffolding:shapes/block/scaffolding/{part}.json");
            assets[loc] = new Asset(Read("assets/scaffolding/" + loc.Path), loc, null);
        }
        var shapes = new Data.OrderedDictionary<AssetLocation, UnloadableShape>();
        void Load()
        {
            foreach (var asset in assets.Values)
            {
                var shape = asset.ToObject<UnloadableShape>();
                shape.Loaded = true;
                shapes[new AssetLocation("scaffolding:block/scaffolding/" + Path.GetFileNameWithoutExtension(asset.Name))] = shape;
            }
        }
        var tess = new ShapeTesselator(null, shapes, null, null);
        var atlas = new TextureAtlasPosition { atlasTextureId = 42, x1 = 0.25f, x2 = 0.75f, y1 = 0.25f, y2 = 0.75f };
        var requested = new HashSet<string>();
        var textures = Proxy.Create<ITexPositionSource>((m, a) => {
            if (m.Name == "get_AtlasSize") return new Size2i(64, 64);
            if (m.Name == "get_Item") { requested.Add((string)a![0]!); return atlas; }
            return null;
        });
        var resolver = AccessTools.Method(typeof(RegistryObjectType), "solveByType");
        MeshData Mesh(string variant)
        {
            var resolved = (JObject)block.DeepClone();
            resolver.Invoke(null, [resolved, variant, new Data.OrderedDictionary<string, string>()]);
            var composite = JsonUtil.ToObject<CompositeShape>(resolved["shape"]!.ToString(), "scaffolding");
            requested.Clear();
            tess.TesselateShape("block", new AssetLocation("scaffolding", variant), composite, out var mesh, textures);
            foreach (string key in requested)
            {
                var path = (string)resolved["textures"]![key]!["base"]!;
                string material = variant.Contains("-wood-") ? "generic" : "bamboosmooth";
                Check(path == "game:block/wood/planks/" + material &&
                    File.Exists(Path.Combine(game, "assets/survival/textures/block/wood/planks", material + ".png")),
                    "material binding " + variant);
            }
            return mesh;
        }

        Load();
        const string example = "scaffolding-wood-top-none-we";
        Mesh(example);
        Check(requested.SetEquals(["sticks", "planks"]), "original grouping faces are ignored by the tesselator");
        shapes[new AssetLocation("scaffolding:block/scaffolding/top3")].Unload();
        bool failed = false;
        try { Mesh(example); } catch (NullReferenceException) { failed = true; }
        Check(failed, "an unloaded overlay reproduces the invisible block failure");

        var mod = new TestMod();
        AccessTools.Property(typeof(Mod), "Info").SetValue(mod, metadata);
        bool enabled = false;
        var loader = Proxy.Create<IModLoader>((m, _) => m.Name switch {
            "IsModEnabled" => enabled, "GetMod" => mod, _ => null
        });
        var manager = new ShapeTesselatorManager((Vintagestory.Server.ServerMain)null!) { shapes = shapes };
        Action? loaded = null, reload = null;
        var events = Proxy.Create<IClientEventAPI>((m, a) => {
            if (m.Name == "add_BlockTexturesLoaded") loaded += (Action)a![0]!;
            if (m.Name == "remove_BlockTexturesLoaded") loaded -= (Action)a![0]!;
            if (m.Name == "add_ReloadShapes") reload += (Action)a![0]!;
            if (m.Name == "remove_ReloadShapes") reload -= (Action)a![0]!;
            return null;
        });
        var api = Proxy.Create<ICoreClientAPI>((m, _) => m.Name switch {
            "get_ModLoader" => loader, "get_TesselatorManager" => manager,
            "get_Event" => events, "get_Side" => EnumAppSide.Client, _ => null
        });
        var fix = new ScaffoldingCompatibilitySystem();
        fix.StartClientSide(api);
        enabled = true;
        metadata.Version = "1.3.1";
        fix.StartClientSide(api);
        Check(!fix.ShouldLoad(EnumAppSide.Server) && loaded == null && reload == null,
            "server, disabled mod and older releases skipped");
        metadata.Version = "1.4.1";
        fix.StartClientSide(api);
        fix.StartClientSide(api);
        Load();
        loaded!();
        Check(shapes.Values.All(s => s.keepLoaded), "all parts retained before the initial cache trim");
        Load();
        Check(shapes.Values.All(s => !s.keepLoaded), "reloading replaces the cached shapes");
        reload!();
        foreach (var shape in shapes.Values)
            if (!shape.keepLoaded) shape.Unload();
        foreach (string material in new[] { "wood", "bamboo" })
        foreach (string top in new[] { "none", "top" })
        foreach (string bottom in new[] { "none", "bot" })
        foreach (string direction in new[] { "ns", "we" })
        {
            string variant = $"scaffolding-{material}-{top}-{bottom}-{direction}";
            var mesh = Mesh(variant);
            int faces = 56 + (top == "top" ? 42 : 0) + (bottom == "bot" ? 12 : 0);
            Check(mesh.VerticesCount == faces * 4 && mesh.IndicesCount == faces * 6, "complete geometry " + variant);
            Check(requested.SetEquals(faces == 56 ? ["sticks"] : ["sticks", "planks"]), "texture keys " + variant);
            Check(mesh.Uv.Take(mesh.VerticesCount * 2).All(x => x >= 0.25f && x <= 0.75f)
                && Enumerable.Range(0, mesh.VerticesCount).All(i => mesh.Rgba[4 * i + 3] == 255),
                "opaque vertices and UVs inside atlas tile " + variant);
        }
        fix.Dispose();
        Check(loaded == null && reload == null, "client listeners removed on dispose");
        Console.WriteLine("Scaffolding 1.4.1: original unloaded overlay failure reproduced, all 16 patched variants passed.");
    }
}
