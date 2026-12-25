using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vintagestory.API.Common;

namespace SeraphCivilizationPatches;

/// <summary>Keep Ashes' seaweed drops when Wild Farming removes the base array.</summary>
public sealed class SeaweedPatchCompatibilitySystem : ModSystem
{
    private const string Seaweed = "game:blocktypes/plant/aquatic/seaweed.json";
    private const string Debris = "ashes:plantdebris-seaweed";

    // Vanilla applies every mod's JSON patches at 0.05. Fixing the block asset
    // afterwards cannot prevent an earlier /drops/- path-not-found error.
    public override double ExecuteOrder() => 0.04;

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

    public override void AssetsLoaded(ICoreAPI api)
    {
        if (api.Side != EnumAppSide.Server || !api.ModLoader.IsModEnabled("ashes")) return;
        IAsset? asset = api.Assets.TryGet(new AssetLocation("ashes:patches/survival-blocktypes-plant-aquatic-seaweed.json"));
        if (asset == null) return;

        try
        {
            if (JsonNode.Parse(asset.ToText(), documentOptions: new JsonDocumentOptions
                { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) is not JsonArray patches) return;
            bool changed = false;
            foreach (JsonNode? node in patches)
            {
                if (node is not JsonObject patch || patch["file"]?.GetValue<string>() != Seaweed) continue;

                // Merge the array at its root, retaining any conditions and unrelated drops.
                switch (patch["op"]?.GetValue<string>().ToLowerInvariant(), patch["path"]?.GetValue<string>())
                {
                    case ("addmerge", "/drops/-") when patch["value"] is JsonObject drop && IsDebris(drop):
                        patch["value"] = new JsonArray(drop.DeepClone());
                        patch["path"] = "/drops";
                        break;
                    case ("replace", "/drops") when patch["value"] is JsonArray { Count: 1 } items
                        && items[0] is JsonObject only && IsDebris(only):
                        patch["op"] = "addmerge";
                        if (api.ModLoader.IsModEnabled("longtermfood")) SyncTypedDrops(api, only);
                        break;
                    default:
                        continue;
                }
                changed = true;
            }
            if (!changed) return;
            asset.Data = Encoding.UTF8.GetBytes(patches.ToJsonString());
            api.Logger.Notification("[vsscpmod] Ashes seaweed patch now tolerates missing drops before JSON patch loading.");
        }
        catch (Exception error)
        {
            api.Logger.Warning("[vsscpmod] Could not prepare Ashes seaweed patch: {0}", error.Message);
        }
    }

    private static bool IsDebris(JsonObject drop) => drop["code"]?.GetValue<string>() == Debris;

    // dropsByType wins over drops. Use the installed Ashes quantity for both harvestable parts.
    private static void SyncTypedDrops(ICoreAPI api, JsonObject debris)
    {
        var asset = api.Assets.TryGet(new AssetLocation("vsscpmod:patches/compatibility/valley-of-ashes-long-term-food.json"));
        if (asset == null || JsonNode.Parse(asset.ToText()) is not JsonArray patches) return;
        foreach (var patch in patches.OfType<JsonObject>())
        {
            if (patch["file"]?.GetValue<string>() != Seaweed || patch["path"]?.GetValue<string>() != "/dropsByType"
                || patch["value"] is not JsonObject parts) continue;
            foreach (var part in parts)
                if (part.Value is JsonArray drops)
                    foreach (var drop in drops.OfType<JsonObject>().Where(IsDebris).ToArray())
                        drop.ReplaceWith(debris.DeepClone());
            asset.Data = Encoding.UTF8.GetBytes(patches.ToJsonString());
        }
    }
}
