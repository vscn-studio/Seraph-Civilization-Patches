using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.Client.NoObf;

static class CatchLivestockChecks
{
    private sealed class Player : ClientPlayer, IClientPlayer
    {
        private Player() : base(null!) { }
        public new EntityPlayer Entity { get; set; } = null!;
        public new IPlayerInventoryManager InventoryManager { get; set; } = null!;
        public EntitySelection CurrentEntitySelection { get; set; } = null!;
    }

    public static void Run(string archive)
    {
        using var zip = ZipFile.OpenRead(archive);
        using var dll = zip.GetEntry("Catch Livestock.dll")!.Open();
        using var bytes = new MemoryStream();
        dll.CopyTo(bytes);
        var assembly = Assembly.Load(bytes.ToArray());
        Type Catch(string name) => assembly.GetType("CatchLivestock." + name, true)!;
        var type = typeof(SeraphCivilizationPatchesSystem).Assembly.GetType("SeraphCivilizationPatches.CatchLivestockCompatibility", true)!;
        IDisposable? Install(ICoreAPI api) => (IDisposable?)type.GetMethod("TryCreate")!.Invoke(null, [api]);
        var enabled = new HashSet<string> { "catchlivestock" };
        var loader = Proxy.Create<IModLoader>((m, a) => m.Name == "IsModEnabled" && enabled.Contains((string)a![0]!));
        var log = Proxy.Create<ILogger>((m, a) => {
            if (m.Name == "Warning") throw new Exception(string.Format((string)a![0]!, (object[])a[1]!));
            return null;
        });
        var target = new EntityAgent { EntityId = 55 };
        var player = (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player));
        player.Entity = new EntityPlayer();
        player.Entity.Controls.CtrlKey = true;
        player.CurrentEntitySelection = new EntitySelection { Entity = target };
        var hand = new DummySlot();
        player.InventoryManager = Proxy.Create<IPlayerInventoryManager>((m, _) => m.Name == "get_ActiveHotbarSlot" ? hand : null);
        var world = Proxy.Create<IClientWorldAccessor>((m, _) => m.Name == "get_Player" ? player : null);
        Delegate mouse = null!, hotkey = null!;
        var events = Proxy.Create<IClientEventAPI>((m, a) => {
            if (m.Name == "add_MouseDown") mouse = (Delegate)a![0]!;
            return null;
        });
        var input = Proxy.Create<IInputAPI>((m, a) => {
            if (m.Name == "SetHotKeyHandler") hotkey = (Delegate)a![1]!;
            return null;
        });
        var configType = Catch("CatchLivestockClientConfig");
        var config = Activator.CreateInstance(configType);
        void SetHotkey(bool value) => configType.GetField("EnableCatchHotkey")!.SetValue(config, value);
        var client = Proxy.Create<ICoreClientAPI>((m, _) => m.Name switch {
            "get_World" => world, "get_Event" => events, "get_Input" => input, "LoadModConfig" => config,
            "get_ModLoader" => loader, "get_Side" => EnumAppSide.Client, "get_Logger" => log, _ => null
        });
        var server = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch {
            "get_ModLoader" => loader, "get_Side" => EnumAppSide.Server, "get_Logger" => log, _ => null
        });
        if (Install(client) != null) throw new Exception("Installed without Equus");
        enabled.Add("equusferus");
        using var clientPatch = Install(client) ?? throw new Exception("Missing client patch");
        using var serverPatch = Install(server) ?? throw new Exception("Missing server patch");
        SetHotkey(true);
        using var keys = (IDisposable)Activator.CreateInstance(Catch("InputHandler"), client)!;
        using var clicks = (IDisposable)Activator.CreateInstance(Catch("MouseHandler"), client)!;
        int sent = 0, lookups = 0;
        var network = Catch("Network");
        AccessTools.Field(network, "clientChannel").SetValue(null, Proxy.Create<IClientNetworkChannel>((m, _) => {
            if (m.Name == "SendPacket") sent++;
            return null;
        }));
        var request = AccessTools.Method(network, "OnCatchRequest");
        var packet = Activator.CreateInstance(request.GetParameters()[1].ParameterType)!;
        packet.GetType().GetField("EntityId")!.SetValue(packet, target.EntityId);
        var sender = (TestServerPlayer)RuntimeHelpers.GetUninitializedObject(typeof(TestServerPlayer));
        sender.InventoryManager = player.InventoryManager;
        sender.Entity = new EntityPlayer { World = Proxy.Create<IWorldAccessor>((m, a) => {
            if (m.Name == "GetEntityById" && Equals(a![0], target.EntityId)) return target;
            if (m.Name == "GetItem") lookups++;
            return null;
        }) };
        void Check(string code, int generation, bool catches)
        {
            target.Code = new AssetLocation(code);
            target.WatchedAttributes.SetInt("generation", generation);
            sent = lookups = 0;
            SetHotkey(false);
            var e = new MouseEvent(1, 1, EnumMouseButton.Right, 0);
            mouse.DynamicInvoke(e);
            if (e.Handled != catches || sent != (catches ? 1 : 0)) throw new Exception("Mouse " + code);
            e.Handled = true;
            mouse.DynamicInvoke(e);
            if (!e.Handled) throw new Exception("Cleared previous handling");
            sent = 0;
            SetHotkey(true);
            if ((bool)hotkey.DynamicInvoke(new KeyCombination())! != catches || sent != (catches ? 1 : 0))
                throw new Exception("Hotkey " + code);
            request.Invoke(null, [sender, packet]);
            if (lookups != (catches ? 1 : 0)) throw new Exception("Server " + code);
            Console.WriteLine($"PASS: {code} generation {generation} handler active = {catches}");
        }
        foreach (var horse in new[] { "horse", "wildhorse", "unhandledhorse" })
            foreach (var sex in new[] { "male", "female" })
                Check($"equusferus:{horse}-adult-{sex}-ferus", 2, false);
        foreach (var age in new[] { "baby", "yearling", "juvenile" })
            Check($"equusferus:horse-{age}-male-ferus", 1, true);
        Check("game:chicken-hen", 0, false);
        Check("game:chicken-hen", 1, true);
        Check("other:horse-adult-male-ferus", 1, true);
    }
}
