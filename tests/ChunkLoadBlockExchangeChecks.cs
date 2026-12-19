using System.Runtime.CompilerServices;
using HarmonyLib;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Common;
using Vintagestory.GameContent;
using Vintagestory.Server;

internal static class ChunkLoadBlockExchangeChecks
{
    private sealed class Chisel : BlockEntityChisel
    {
        public int Notifications;
        public override void MarkDirty(bool redrawOnClient = false, IPlayer? skipPlayer = null) => Notifications++;
    }

    public static void Run()
    {
        var plain = new BlockChisel { BlockId = 1, Code = new AssetLocation("chiseledblock") };
        var snow = new BlockChisel { BlockId = 2, Code = new AssetLocation("chiseledblock-snow") };
        var server = (ServerMain)RuntimeHelpers.GetUninitializedObject(typeof(ServerMain));
        server.Blocks = [new Block(), plain, snow, new Block { BlockId = 3 }];
        var map = (ServerWorldMap)RuntimeHelpers.GetUninitializedObject(typeof(ServerWorldMap));
        AccessTools.Field(typeof(ServerWorldMap), "server").SetValue(map, server);
        AccessTools.Field(typeof(ServerWorldMap), "mapsize").SetValue(map, new Vec3i(64, 64, 64));
        var accessor = new BlockAccessorMapChunkLoading(map, server, false, false);
        var pos = new BlockPos(3, 12, 7, 0);
        uint shape = BlockEntityMicroBlock.ToUint(0, 0, 0, 16, 8, 16, 0);
        var entity = new Chisel { Pos = pos, Block = snow, BlockIds = [42], VoxelCuboids = [shape] };
        int solid = snow.Id, fluid = 0, lookups = 0;
        var data = Proxy.Create<IChunkBlocks>((method, args) =>
        {
            switch (method.Name)
            {
                case "get_Item": return solid;
                case "set_Item": solid = (int)args![1]!; break;
                case "GetFluid": return fluid;
                case "SetFluid": fluid = (int)args![1]!; break;
            }
            return null;
        });
        var chunk = Proxy.Create<IWorldChunk>((method, args) =>
        {
            if (method.Name == "get_Data") return data;
            if (method.Name != "GetLocalBlockEntityAtBlockPos") return null;
            lookups++;
            return pos.Equals(args![0]) ? entity : null;
        });
        accessor.SetChunks(new Vec2i(0, 0), [chunk]);
        var logger = Proxy.Create<ILogger>((method, args) =>
        {
            if (method.Name == "Warning") throw new Exception(string.Format((string)args![0]!, (object[])args[1]!));
            return null;
        });
        var api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name == "get_Logger" ? logger : null);
        var method = AccessTools.Method(typeof(BlockAccessorMapChunkLoading), "FastCommit");
        bool Patched() => Harmony.GetPatchInfo(method)?.Owners.Contains("vsscpmod.chunk-load-exchange") == true;

        // Exercise the game's actual snow update and commit with a chunk still outside the live world.
        void Melt()
        {
            snow.PerformSnowLevelUpdate(accessor, pos, plain, 0);
            accessor.Commit();
            Check(solid == plain.Id, "snow variant changed");
        }
        Melt();
        bool native = entity.Block == plain;
        solid = snow.Id;
        entity.Block = snow;
        using (var system = new ChunkLoadBlockExchangeSystem())
        {
            Check(system.ShouldLoad(EnumAppSide.Server) && !system.ShouldLoad(EnumAppSide.Client), "server only");
            system.StartServerSide(api);
            Check(Patched() == !native, "patch only when native sync is missing");
            Melt();
            Check(entity.Block == plain && entity.Notifications == 0, "melt keeps entity current without live notifications");
            entity.OnExchanged(snow);
            Check(entity.Notifications == 1, "next live exchange requests a client refresh");

            entity.Block = plain;
            plain.PerformSnowLevelUpdate(accessor, pos, snow, 1);
            accessor.SetFluidBlock(3, pos);
            accessor.Commit();
            Check(solid == snow.Id && entity.Block == snow && fluid == 3, "mixed update keeps the solid variant");
            Check(entity.BlockIds is [42] && entity.VoxelCuboids.SequenceEqual([shape]), "chisel materials and shape preserved");

            lookups = 0;
            accessor.SetBlock(plain.Id, pos);
            accessor.Commit();
            accessor.SetFluidBlock(0, pos);
            accessor.Commit();
            Check(lookups == 0 && entity.Block == snow && fluid == 0, "placement and fluid-only writes untouched");
            accessor.ExchangeBlock(plain.Id, pos.EastCopy());
            accessor.Commit();
            Check(lookups == 1 && entity.Block == snow, "missing entity ignored");
        }
        Check(!Patched(), "removed patch on disposal");
        solid = snow.Id;
        Melt();
        Check((entity.Block == plain) == native, "restored original exchange behavior");
        Console.WriteLine($"Chunk load exchange checks passed (native fix: {native}).");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Chunk load exchange: " + message);
    }
}
