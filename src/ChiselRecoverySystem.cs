using System.Collections;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace SeraphCivilizationPatches;

public sealed class ChiselRecoverySystem : ModSystem, IDisposable
{
    private const int Radius = 16;
    private ICoreServerAPI? server;

    // The chunk dictionary key changed from BlockPos to int in 1.23. Only its values are needed.
    private static readonly System.Func<IWorldChunk, IDictionary> Entities =
        typeof(IWorldChunk).GetProperty(nameof(IWorldChunk.BlockEntities))!.GetMethod!
            .CreateDelegate<System.Func<IWorldChunk, IDictionary>>();

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

    public override void StartServerSide(ICoreServerAPI api)
    {
        if (server != null) return;
        server = api;
        ModCommands.Root(api).BeginSubCommand("chiselrefresh")
            .WithDescription($"Refresh loaded chiseled blocks within {Radius} blocks of your position")
            .RequiresPrivilege(Privilege.controlserver).RequiresPlayer()
            .HandleWith(Refresh).EndSubCommand();
        api.Event.ChunkColumnLoaded += OnColumnLoaded;
    }

    public override void Dispose()
    {
        if (server != null) server.Event.ChunkColumnLoaded -= OnColumnLoaded;
        server = null;
        base.Dispose();
    }

    private void OnColumnLoaded(Vec2i coord, IWorldChunk[] chunks)
    {
        // The column isn't in the live world yet. Initialize and the first chunk packet
        // will both use the corrected reference. Save the change once per affected chunk.
        foreach (var chunk in chunks)
        {
            if (chunk == null) continue;
            var result = Process(chunk, null);
            if (result.repaired > 0) chunk.MarkModified();
        }
    }

    private TextCommandResult Refresh(TextCommandCallingArgs args)
    {
        if (server == null || args.Caller.Player?.Entity?.Pos.AsBlockPos is not { } center)
            return TextCommandResult.Error(Lang.GetL(args.LanguageCode, "vsscpmod:chisel-refresh-player"));

        const int size = GlobalConstants.ChunkSize;
        int refreshed = 0, repaired = 0, empty = 0;
        var blocks = server.World.BlockAccessor;
        int minY = Math.Max(0, center.Y - Radius);
        int maxY = Math.Min(BlockPos.DimensionBoundary - 1, center.Y + Radius);
        int dimensionOffset = center.dimension * (BlockPos.DimensionBoundary / size);
        for (int x = Math.Max(0, center.X - Radius) / size; x <= (center.X + Radius) / size; x++)
        for (int z = Math.Max(0, center.Z - Radius) / size; z <= (center.Z + Radius) / size; z++)
        for (int y = minY / size; y <= maxY / size; y++)
        {
            var chunk = blocks.GetChunk(x, y + dimensionOffset, z);
            if (chunk == null) continue;
            var result = Process(chunk, center);
            refreshed += result.refreshed;
            repaired += result.repaired;
            empty += result.empty;
        }
        return TextCommandResult.Success(Lang.GetL(args.LanguageCode, "vsscpmod:chisel-refresh-result",
            Radius, refreshed, repaired, empty));
    }

    private (int refreshed, int repaired, int empty) Process(IWorldChunk chunk, BlockPos? center)
    {
        var entities = Entities(chunk);
        if (entities.Count == 0) return default;
        int refreshed = 0, repaired = 0, empty = 0;
        foreach (var value in entities.Values)
        {
            if (value is not BlockEntityMicroBlock { Pos: { } pos } entity ||
                !Matches(entity, entity.Block)) continue;
            if (center != null && (entity.Api == null || center.DistanceTo(pos) > Radius)) continue;

            var actual = chunk.GetLocalBlockAtBlockPos(server!.World, pos.X, pos.Y, pos.Z, BlockLayersAccess.Solid);
            if (!Matches(entity, actual)) continue;
            if (entity.BlockIds is not { Length: > 0 } || entity.VoxelCuboids is not { Count: > 0 })
            {
                empty++;
                continue;
            }
            if (entity.Block != actual)
            {
                entity.Block = actual;
                repaired++;
            }
            if (center == null) continue;

            // A client may have lost its mesh and collision boxes even when the server is consistent.
            if (entity.GetBehavior<BEBehaviorMicroblockSnowCover>() is { } cover)
                cover.SnowLevel = (int)actual.snowLevel;
            entity.MarkDirty(redrawOnClient: true);
            refreshed++;
        }
        return (refreshed, repaired, empty);
    }

    private static bool Matches(BlockEntityMicroBlock entity, Block block) =>
        block is BlockMicroBlock { Code: { Domain: "game" } code } &&
        (entity is BlockEntityChisel ? code.Path is "chiseledblock" or "chiseledblock-snow"
                                     : code.Path is "microblock" or "microblock-snow");
}
