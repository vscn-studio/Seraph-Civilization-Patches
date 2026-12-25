using System.IO.Compression;
using System.Reflection;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

static class CommerciallyChecks
{
    private sealed class TestMod : Mod { }

    public static void Run(string modsDirectory)
    {
        const string key = "textureSwappableMeshes";
        using var zip = ZipFile.OpenRead(Path.Combine(modsDirectory, "Commercially-0.1.1.zip"));
        using var stream = zip.GetEntry("Commercially.dll")!.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var type = Assembly.Load(bytes.ToArray()).GetType("Commercially.Common.ModSystems.CommerciallyModSystem", true)!;
        var cache = new Dictionary<string, object>();
        var mod = new TestMod();
        AccessTools.Property(typeof(Mod), "Info").SetValue(mod, new ModInfo { ModID = "commercially", Version = "0.1.1" });
        bool enabled = true;
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name switch
        {
            "IsModEnabled" => enabled && (string)a![0]! == "commercially",
            "GetMod" => mod,
            _ => null
        });
        var api = Proxy.Create<ICoreClientAPI>((m, _) => m.Name switch
        {
            "get_ObjectCache" => cache, "get_ModLoader" => loader, _ => null
        });
        ModSystem Commercially()
        {
            var system = (ModSystem)Activator.CreateInstance(type)!;
            AccessTools.Field(type, "_CoreClientApi").SetValue(system, api);
            return system;
        }
        void Check(bool result, string message)
        {
            if (!result) throw new Exception(message);
            Console.WriteLine("PASS: " + message);
        }

        bool reproduced = false;
        try { Commercially().Dispose(); }
        catch (NullReferenceException) { reproduced = true; }
        Check(reproduced, "Commercially 0.1.1 alone reproduces the crash with an unused cache");
        foreach (bool populated in new[] { false, true })
        {
            var guard = new CommerciallyMeshCacheSystem();
            var commercial = Commercially();
            Check(guard.ShouldLoad(EnumAppSide.Client) && !guard.ShouldLoad(EnumAppSide.Server)
                && guard.ExecuteOrder() < commercial.ExecuteOrder(), "client guard runs before Commercially disposal");
            guard.StartClientSide(api);
            var mesh = new MeshData();
            if (populated) cache[key] = new Dictionary<string, MeshData> { ["stall"] = mesh };
            foreach (var system in new ModSystem[] { commercial, guard }.OrderBy(s => s.ExecuteOrder()))
                system.Dispose();
            guard.Dispose();
            Check(!cache.ContainsKey(key) && (!populated || mesh.xyz == null), "original cleanup completes, populated=" + populated);
        }
        foreach (var state in new[] { (false, "0.1.1"), (true, "0.1.2") })
        {
            (enabled, mod.Info.Version) = state;
            var guard = new CommerciallyMeshCacheSystem();
            guard.StartClientSide(api);
            guard.Dispose();
            Check(!cache.ContainsKey(key), "absent or unrelated version untouched: " + state);
        }
    }
}
