using System.Runtime.CompilerServices;
using SeraphCivilizationPatches;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

internal static class ChiselRecoveryChecks
{
    public static void Run()
    {
        ChunkColumnLoadedDelegate? loaded = null;
        var events = Proxy.Create<IServerEventAPI>((m, a) =>
        {
            if (m.Name == "add_ChunkColumnLoaded") loaded += (ChunkColumnLoadedDelegate)a![0]!;
            if (m.Name == "remove_ChunkColumnLoaded") loaded -= (ChunkColumnLoadedDelegate)a![0]!;
            return null;
        });
        OnCommandDelegate? refresh = null;
        bool playerOnly = false, adminOnly = false, subcommand = false;
        IChatCommand command = null!;
        command = Proxy.Create<IChatCommand>((m, a) =>
        {
            if (m.Name == "BeginSubCommand") subcommand = (string)a![0]! == "chiselrefresh";
            if (subcommand && m.Name == "RequiresPlayer") playerOnly = true;
            if (subcommand && m.Name == "RequiresPrivilege") adminOnly = (string)a![0]! == Privilege.controlserver;
            if (subcommand && m.Name == "HandleWith") refresh = (OnCommandDelegate)a![0]!;
            return m.ReturnType == typeof(IChatCommand) ? command : null;
        });
        var commands = Proxy.Create<IChatCommandApi>((m, _) => m.Name == "GetOrCreate" ? command : null);
        var chunks = new Dictionary<(int, int, int), IWorldChunk>();
        var redraw = new List<BlockPos>();
        var resend = new List<BlockPos>();
        int queries = 0, saves = 0;
        var blocks = Proxy.Create<IBlockAccessor>((m, a) =>
        {
            switch (m.Name)
            {
                case "GetChunk":
                    queries++;
                    return chunks.GetValueOrDefault(((int)a![0]!, (int)a[1]!, (int)a[2]!));
                case "MarkBlockDirty": redraw.Add((BlockPos)a![0]!); break;
                case "MarkBlockEntityDirty": resend.Add((BlockPos)a![0]!); break;
                default: throw new Exception("Unexpected live world access: " + m.Name);
            }
            return null;
        });
        var world = Proxy.Create<IServerWorldAccessor>((m, _) => m.Name == "get_BlockAccessor" ? blocks : null);
        var api = Proxy.Create<ICoreServerAPI>((m, _) => m.Name switch
        {
            "get_Event" => events, "get_ChatCommands" => commands, "get_World" => world,
            "get_Side" => EnumAppSide.Server, _ => null
        });

        var plain = new BlockChisel { Code = new("game:chiseledblock"), BlockId = 1 };
        var snow = new BlockChisel { Code = new("game:chiseledblock-snow"), BlockId = 2, snowLevel = 1 };
        var micro = new BlockMicroBlock { Code = new("game:microblock"), BlockId = 3 };
        var microSnow = new BlockMicroBlock { Code = new("game:microblock-snow"), BlockId = 4, snowLevel = 1 };
        var road = new BlockChisel { Code = new("chiseltools:pathedchiseledblock"), BlockId = 5 };
        var actual = new Dictionary<BlockPos, Block>();
        var all = new List<BlockEntityMicroBlock>();
        uint shape = BlockEntityMicroBlock.ToUint(0, 0, 0, 16, 8, 16, 0);
        BlockEntityMicroBlock Add(int x, Block saved, Block solid, int dimension = 0)
        {
            var pos = new BlockPos(x, 12, 12, dimension);
            BlockEntityMicroBlock entity = saved is BlockChisel ? new BlockEntityChisel() : new BlockEntityMicroBlock();
            entity.Pos = pos;
            entity.Block = saved;
            entity.BlockIds = [42];
            entity.VoxelCuboids = [shape];
            var index = (x / 32, dimension * 1024, 0);
            if (!chunks.TryGetValue(index, out var chunk))
            {
                var entities = new Dictionary<BlockPos, BlockEntity>();
                chunk = Proxy.Create<IWorldChunk>((m, a) =>
                {
                    switch (m.Name)
                    {
                        case "get_BlockEntities": return entities;
                        case "GetLocalBlockAtBlockPos":
                            Check((int)a![4]! == BlockLayersAccess.Solid, "solid layer only");
                            return actual[new BlockPos((int)a[1]!, (int)a[2]!, (int)a[3]!, dimension)];
                        case "MarkModified": saves++; break;
                    }
                    return null;
                });
                chunks[index] = chunk;
            }
            chunk.BlockEntities[pos] = entity;
            actual[pos] = solid;
            all.Add(entity);
            return entity;
        }
        var melted = Add(30, snow, plain);
        var covered = Add(31, micro, microSnow);
        var healthy = Add(32, plain, plain);
        var edge = Add(47, plain, plain);
        Add(48, plain, plain);
        var otherDimension = Add(32, plain, plain, 1);
        var missing = Add(33, snow, new Block { Code = new("game:air") });
        var wrongType = Add(34, plain, micro);
        var custom = Add(35, road, plain);
        var empty = Add(36, snow, plain);
        empty.VoxelCuboids.Clear();
        var noMaterial = Add(37, plain, snow);
        noMaterial.BlockIds = [];
        using var system = new ChiselRecoverySystem();
        Check(system.ShouldLoad(EnumAppSide.Server) && !system.ShouldLoad(EnumAppSide.Client), "server only");
        system.StartServerSide(api);
        Check(loaded != null && refresh != null && playerOnly && adminOnly, "admin player command and load hook");
        loaded!(new Vec2i(0, 0), [chunks[(0, 0, 0)]]);
        loaded(new Vec2i(1, 0), [chunks[(1, 0, 0)]]);
        Check(melted.Block == plain && covered.Block == microSnow && saves == 1, "both directions, save once");
        var saved = new TreeAttribute();
        melted.ToTreeAttributes(saved);
        Check(saved.GetString("blockCode") == "chiseledblock", "corrected block code survives serialization");
        loaded(new Vec2i(0, 0), [chunks[(0, 0, 0)]]);
        Check(saves == 1 && queries == 0 && redraw.Count == 0 && resend.Count == 0, "idempotent before initialization");

        foreach (var entity in all) entity.Api = api;
        melted.Block = snow;
        var cover = new BEBehaviorMicroblockSnowCover(melted) { SnowLevel = 1 };
        melted.Behaviors.Add(cover);
        var player = (TestServerPlayer)RuntimeHelpers.GetUninitializedObject(typeof(TestServerPlayer));
        player.Entity = new EntityPlayer();
        player.Entity.Pos.SetPos(31, 12, 12);
        var args = new TextCommandCallingArgs { Caller = new Caller { Player = player }, LanguageCode = "test-chisel" };
        Lang.AvailableLanguages[args.LanguageCode] = Proxy.Create<ITranslationService>((m, a) => m.Name switch
        {
            "HasTranslation" => true, "Get" => string.Join(",", (object[])a![1]!), _ => null
        });
        try
        {
            var result = refresh!(args);
            Check(result.Status == EnumCommandStatus.Success && result.StatusMessage == "16,4,1,2", "refresh summary");
            Check(resend.Count == 4 && resend.ToHashSet().SetEquals([melted.Pos, covered.Pos, healthy.Pos, edge.Pos])
                && resend.SequenceEqual(redraw), "refresh healthy and stale blocks within radius and dimension");
            Check(melted.Block == plain && cover.SnowLevel == 0 && melted.BlockIds is [42]
                && melted.VoxelCuboids.SequenceEqual([shape]), "correct snow without changing material or shape");
            Check(missing.Block == snow && wrongType.Block == plain && custom.Block == road &&
                empty.Block == snow && noMaterial.Block == plain, "skip air, incompatible blocks and incomplete data");

            var client = new BlockEntityChisel { Block = plain, Pos = healthy.Pos };
            var clientBlocks = Proxy.Create<IBlockAccessor>((_, _) => null);
            var materials = new Block[43];
            materials[42] = new Block { BlockId = 42 };
            var clientWorld = Proxy.Create<IWorldAccessor>((m, _) => m.Name switch
            {
                "get_Side" => EnumAppSide.Client, "get_Blocks" => materials,
                "get_BlockAccessor" => clientBlocks, _ => null
            });
            Check(client.GetCollisionBoxes(clientBlocks, healthy.Pos).Length == 0, "empty client has no collision");
            var packet = new TreeAttribute();
            healthy.ToTreeAttributes(packet);
            client.FromTreeAttributes(packet, clientWorld);
            Check(client.GetCollisionBoxes(clientBlocks, healthy.Pos).Length == 1, "full data restores client collision");

            resend.Clear();
            player.Entity.Pos.Dimension = 1;
            refresh(args);
            Check(resend.SequenceEqual([otherDimension.Pos]), "refresh from a nonzero dimension");
        }
        finally { Lang.AvailableLanguages.Remove(args.LanguageCode); }
        system.Dispose();
        Check(loaded == null, "unhook on shutdown");
        Console.WriteLine("Chisel recovery checks passed.");
    }

    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception("Chisel recovery: " + description);
    }
}
