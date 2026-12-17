using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

static class QuarryCarryOnChecks
{
    public static void Run()
    {
        int checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new Exception("FAIL: " + message);
            checks++;
            Console.WriteLine("PASS: " + message);
        }

        var system = new SeraphCivilizationPatches.QuarryCarryOnCompatibilitySystem();
        Check(system.ExecuteOrder() < 0.1, "Carry On compatibility registers slab behaviors before Carry On asset conditioning");

        Block selected = new() { Code = new("stonequarry:stoneslab-medium-north") };
        var accessor = Proxy.Create<IBlockAccessor>((method, _) => method.Name == "GetBlock" ? selected : null);
        var world = Proxy.Create<IWorldAccessor>((method, _) => method.Name == "get_BlockAccessor" ? accessor : null);
        var entity = new EntityPlayer { World = world };
        IServerPlayer serverPlayer = Proxy.Create<IServerPlayer>((method, _) => method.Name == "get_Entity" ? entity : null);
        var selection = new BlockSelection { Position = new BlockPos(1, 2, 3) };
        var guard = AccessTools.Method(typeof(SeraphCivilizationPatches.QuarryCarryOnCompatibilitySystem), "PreventBreakingSlab")!;
        object?[] arguments = [serverPlayer, selection, null];
        Check(!(bool)guard.Invoke(null, arguments)!, "normal player block breaking is denied for Quarry slabs");
        Check((string)arguments[2]! == "custommessage-vsscpmod-quarry-carryon-only", "slab break denial tells players to use Carry On");

        selected = new Block { Code = new("game:stone") };
        arguments = [serverPlayer, selection, null];
        Check((bool)guard.Invoke(null, arguments)!, "ordinary blocks keep native break behavior");
        Console.WriteLine($"Quarry Carry On: {checks} checks passed.");
    }
}
