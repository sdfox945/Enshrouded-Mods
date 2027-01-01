using System.Numerics;
using System.Text.Json.Nodes;
using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private const string GroundCapability = "queries.ground";
    private const int MaxSurveys = 8;
    private const int CellsPerTick = 8;
    private const double MaxSurveyDistance = 32;
    private const double MaxAnchorDistance = 32;
    private const double MaxSlopeRise = 0.16;
    // Build_TerrainMaterial_T1_Dirt_Grassland and Build_TerrainMaterial_T1_Grassland_fertile_Highgrass.
    private static readonly ItemId RegularSpringlandsDirt = new(1558115984);
    private static readonly ItemId FertileSpringlandsDirt = new(2517406505);

    private sealed class Survey(EntityId player, SurveyRequest request, GridLayout layout, CropSite[]? crops,
        bool estimatedSpacing, double? reach, double nearbyCropRadius, SpringlandsDirt? mixedDirt, Action<SurveyReply> reply,
        Action<PlacementFeedback>? placementFeedback, bool reportReach, bool reportStock, int reachRevision,
        bool itemDistanceCheckDisabled)
    {
        internal readonly EntityId Player = player;
        internal readonly SurveyRequest Request = request;
        internal readonly Action<SurveyReply> Reply = reply;
        internal readonly Action<PlacementFeedback>? Feedback = placementFeedback;
        internal readonly GridSettings Spacing = layout.Settings;
        internal readonly WorldPosition[] Positions = layout.Positions();
        internal readonly SurveyCell[] Cells = new SurveyCell[layout.Settings.Count];
        internal readonly CropSite[]? Crops = crops;
        internal readonly bool EstimatedSpacing = estimatedSpacing;
        internal readonly double? Reach = reach;
        internal readonly bool ReportReach = reportReach;
        internal readonly bool ReportStock = reportStock;
        internal readonly int ReachRevision = reachRevision;
        internal readonly bool ItemDistanceCheckDisabled = itemDistanceCheckDisabled;
        internal readonly double NearbyCropRadius = nearbyCropRadius;
        internal readonly SpringlandsDirt? MixedDirt = mixedDirt;
        internal readonly long Deadline = Environment.TickCount64 + 5000;
        internal byte? Material;
        internal int Next;
    }

    private readonly List<Survey> _surveys = new(MaxSurveys);
    private sealed record CropSnapshot(WorldPosition Anchor, CropSite[] Points, long SampledAt);
    private CropSnapshot? _recentCrops;
    private readonly record struct PlacementProfile(double Clearance, bool Estimated, double? Reach, bool ItemDistanceCheckDisabled);
    private readonly Dictionary<uint, PlacementProfile> _footprints = [];

    private void OnSurveyRequest(SurveyRequest request, NetContext context, NetChannel channel, bool reportReach, bool reportStock)
    {
        if (context.Player.IsNone)
            return;

        var peer = context.Sender;
        StartSurvey(context.Player, request, reply =>
        {
            if (Network.Available)
                channel.SendTo(peer, reply);
        }, request.Mode == SurveyMode.Confirm ? feedback =>
        {
            if (Network.Available)
                channel.SendTo(peer, feedback);
        } : null, reportReach, reportStock);
    }

    private void StartSurvey(EntityId playerId, SurveyRequest request, Action<SurveyReply> reply,
        Action<PlacementFeedback>? placementFeedback, bool reportReach, bool reportStock)
    {
        var status = ValidateSurvey(playerId, request, out _);
        if (status == SurveyStatus.Ready)
        {
            if (request.Mode == SurveyMode.Confirm)
                _surveys.RemoveAll(survey => survey.Player == playerId && survey.Request.Mode == SurveyMode.Preview);
            if (_surveys.Count >= MaxSurveys || _surveys.Any(survey => survey.Player == playerId))
                status = SurveyStatus.Busy;
        }

        if (status != SurveyStatus.Ready)
        {
            reply(new SurveyReply(request.Id, status, []));
            return;
        }

        // Re-arm only after the stock catalog can positively identify a selected seedling.
        if (request.Mode != SurveyMode.CheckBatch)
            RecheckReachForStockSelection(request.Item);
        var placement = ReadPlacement(request.Item, request.Layout.Anchor);
        var fitSpacing = request.Mode != SurveyMode.CheckBatch && request.Layout.Settings.AutoSpacing;
        var layout = fitSpacing
            ? request.Layout with { Settings = request.Layout.Settings.WithMinimumClearance(placement.Clearance) }
            : request.Layout;
        var reach = AppliedItemReach(playerId, placement.Reach);
        var crops = ReadCrops(layout.Anchor, request.Mode != SurveyMode.Preview);
        var nearbyCropRadius = GridSoil.NearbyCropRadius(layout.Settings, placement.Clearance);
        var mixedDirt = ReadSpringlandsDirt(request.Item);
        _surveys.Add(new Survey(playerId, request, layout, crops, fitSpacing && placement.Estimated, reach, nearbyCropRadius,
            mixedDirt, reply, placementFeedback, reportReach, reportStock, _plantingReachRevision, placement.ItemDistanceCheckDisabled));
    }

    private static SpringlandsDirt? ReadSpringlandsDirt(uint item)
    {
        if (!PlantableItem.IsTreeSeedling(new ItemId(item)) ||
            !Capabilities.Is(Content.VoxelMaterialsCapability) ||
            Content.TryGetVoxelMaterials() is not { Available: true } materials ||
            materials.PlacedBy(RegularSpringlandsDirt) is not { CellId: > 0 and < 128 } regular ||
            materials.PlacedBy(FertileSpringlandsDirt) is not { CellId: > 0 and < 128 } fertile)
            return null;

        return new SpringlandsDirt((byte)regular.CellId, (byte)fertile.CellId);
    }

    private SurveyStatus ValidateSurvey(EntityId playerId, SurveyRequest request, out PlacementOrigin origin)
    {
        origin = default;
        if (!Capabilities.Is(GroundCapability) || !Players.Available)
            return SurveyStatus.Unavailable;
        if (Mods.Get("multi-planter") is { State: ModState.Loaded } ||
            Mods.Get(PreferenceMigration.LegacyId) is { State: ModState.Loaded })
            return SurveyStatus.ModConflict;

        var layout = request.Layout;
        if (!layout.Settings.Valid || !ValidWorldPosition(layout.Anchor) || !double.IsFinite(layout.Heading) ||
            layout.Heading is < 0 or >= 360 || request.Material == 0 || !Enum.IsDefined(request.Mode))
            return SurveyStatus.Invalid;

        var player = Players.Find(playerId);
        if (player is not { IsDead: false, Position: { } playerPosition } || !PlantableItem.IsSeedling(new ItemId(request.Item)))
            return SurveyStatus.SeedlingChanged;

        if (request.Mode != SurveyMode.CheckBatch)
        {
            var buildingItem = _gameCursor.ServerItem(playerId);
            if ((buildingItem.IsNone ? player.HeldItem.Id : buildingItem.Value) != request.Item)
                return SurveyStatus.SeedlingChanged;
        }

        origin = ReadPlacementOrigin(playerId, playerPosition);
        return origin.WithinGridSurvey(layout.Anchor) ? SurveyStatus.Ready :
            request.Mode == SurveyMode.CheckBatch ? SurveyStatus.OutsideRange : SurveyStatus.Invalid;
    }

    private PlacementOrigin ReadPlacementOrigin(EntityId playerId, WorldPosition playerPosition)
    {
        if (Capabilities.Is("kiln.world"))
        {
            // Airborne Architect leaves the character behind and moves the player's own building Spark.
            var spark = _gameCursor.ServerSpark(playerId);
            if (!spark.IsNone && World.TryGetPosition(spark, out var sparkPosition) && ValidWorldPosition(sparkPosition))
                return new PlacementOrigin(sparkPosition, UsesSpark: true);
        }
        return new PlacementOrigin(playerPosition);
    }

    private static double? AppliedItemReach(EntityId player, double? reach)
    {
        if (reach.HasValue && Capabilities.Is("kiln.rules"))
        {
            var rules = Rules.Of(player);
            if (rules.IgnoreTooFarAway || (rules.ActiveAltarPlacement & ActiveAltarPlacementRules.IgnoreTooFarAway) != 0)
                return null;
        }
        return reach;
    }

    private GridOriginReply? ReadActiveReach(EntityId playerId, GridOriginRequest request)
    {
        if (!Players.Available ||
            Players.Find(playerId) is not { IsDead: false, Position: { } position } player)
            return null;
        var selected = _gameCursor.ServerItem(playerId);
        if ((selected.IsNone ? player.HeldItem.Id : selected.Value) != request.Item ||
            !PlantableItem.IsSeedling(new ItemId(request.Item)))
            return null;
        var origin = ReadPlacementOrigin(playerId, position);
        var profile = ReadPlacement(request.Item, origin.Position);
        var limit = AppliedItemReach(playerId, profile.Reach);
        var reading = new SurveyReach(origin, limit is double reach ? origin.PreviewReach(reach, request.Item) : null);
        var aim = request.TraceAim && Capabilities.Is("players.aim") ? player.Aim?.Direction : null;
        return new GridOriginReply(request.Batch, reading, request.TraceAim ? position : null, aim);
    }

    private void OnGridOriginRequest(GridOriginRequest request, NetContext context)
    {
        if (!context.Player.IsNone && ReadActiveReach(context.Player, request) is { } reply &&
            Network.Available && _originChannel is { } channel)
            channel.SendTo(context.Sender, reply);
    }

    private static bool ValidWorldPosition(WorldPosition point) =>
        Math.Abs(point.X) < 1_000_000 && Math.Abs(point.Y) < 1_000_000 && Math.Abs(point.Z) < 1_000_000;

    private PlacementProfile ReadPlacement(uint item, WorldPosition anchor)
    {
        if (!_footprints.TryGetValue(item, out var footprint))
        {
            footprint = ReadPlacementProfile(item, anchor);
            _footprints.Add(item, footprint);
            if (footprint.Estimated)
                Log.Info($"No placement dimensions were available for 0x{item:x8}. Using an estimated minimum of {footprint.Clearance:0.##} m.");
        }
        return footprint;
    }

    private PlacementProfile ReadPlacementProfile(uint item, WorldPosition anchor)
    {
        double? maximumDistance = null;
        bool itemDistanceCheckDisabled = false;
        if (Content.GameDataAvailable)
        {
            try
            {
                var entry = Content.ItemData.Get($"0x{item:x8}");
                if (entry is not null)
                {
                    try
                    {
                        if (entry.Get(ReachRestrictionField) is { Type: ContentValueType.Bool } restriction)
                        {
                            itemDistanceCheckDisabled = !restriction.Bool;
                            if (restriction.Bool)
                            {
                                var distance = entry.Get("equipment.maxDistance").AsDouble;
                                if (double.IsFinite(distance) && distance > 0)
                                    maximumDistance = distance;
                            }
                        }
                    }
                    catch (Exception failure) when (failure is ArgumentException or KeyNotFoundException)
                    {
                        // Older game data may omit the placement-distance fields.
                    }

                    double collider = 0;
                    try
                    {
                        collider = PlantFootprint.ColliderClearance(entry.GetJson("equipment.placementColliders[*].dataArray[*]") as JsonArray);
                    }
                    catch (KeyNotFoundException)
                    {
                        // Some items have only a placement box.
                    }
                    if (collider > 0)
                        return new(collider, false, maximumDistance + collider * 0.5, itemDistanceCheckDisabled);
                }

                if (Build.PlacementAvailable)
                {
                    var placement = Build.CheckPlacement($"0x{item:x8}", anchor, Quaternion.Identity);
                    var lo = placement.BoundsMin;
                    var hi = placement.BoundsMax;
                    double x = Math.Max(Math.Abs(lo.X - anchor.X), Math.Abs(hi.X - anchor.X));
                    double z = Math.Max(Math.Abs(lo.Z - anchor.Z), Math.Abs(hi.Z - anchor.Z));
                    if (hi.X > lo.X && hi.Z > lo.Z && double.IsFinite(x) && double.IsFinite(z))
                    {
                        var radius = Math.Sqrt(x * x + z * z);
                        return new(2 * radius + 0.125, false, maximumDistance + radius, itemDistanceCheckDisabled);
                    }
                }
            }
            catch (Exception failure) when (failure is ArgumentException or KeyNotFoundException or KilnUnavailableException or BuildException)
            {
                Log.Info($"Could not read the planting footprint for 0x{item:x8}. {failure.Message}");
            }
        }

        var info = Items.Get(new ItemId(item));
        return new(PlantFootprint.EstimatedClearance($"{info?.Name} {info?.DisplayName}"), true, null,
            itemDistanceCheckDisabled);
    }

    private CropSite[]? ReadCrops(WorldPosition anchor, bool fresh)
    {
        if (!Capabilities.Is(Crops.Capability) || !Capabilities.Is("kiln.world"))
            return null;

        var now = Environment.TickCount64;
        if (!fresh && _recentCrops is { } known && now - known.SampledAt < 800 && known.Anchor.DistanceTo(anchor) < 4)
            return known.Points;

        var points = new List<CropSite>();
        foreach (var plant in Crops.All(anchor, MaxAnchorDistance + MaxSurveyDistance + 5))
        {
            WorldPosition? root = World.TryGetPosition(plant.Crop, out var rootPosition) ? rootPosition : null;
            WorldPosition? stage = !plant.Stage.IsNone && World.TryGetPosition(plant.Stage, out var stagePosition)
                ? stagePosition : null;
            if (root.HasValue || stage.HasValue)
                points.Add(new CropSite(root, stage == root ? null : stage));
        }
        _recentCrops = new CropSnapshot(anchor, points.ToArray(), now);
        return _recentCrops.Points;
    }

    private void ProcessSurveys(in TickInfo _)
    {
        if (_surveys.Count == 0)
            return;

        var survey = _surveys[0];
        _surveys.RemoveAt(0);
        PlacementOrigin origin = default;
        var status = survey.ReachRevision != _plantingReachRevision ? SurveyStatus.Busy :
            Environment.TickCount64 < survey.Deadline
                ? ValidateSurvey(survey.Player, survey.Request, out origin) : SurveyStatus.Unavailable;
        if (status != SurveyStatus.Ready)
        {
            survey.Reply(new SurveyReply(survey.Request.Id, status, []));
            return;
        }

        if (survey.Material is null)
        {
            var anchor = survey.Request.Layout.Anchor;
            if (!ReadGround(anchor with { Y = anchor.Y + 1.75 }, 4.25, out var surface))
            {
                _surveys.Add(survey);
                return;
            }
            survey.Material = GridSoil.ReferenceId(surface, survey.Request.Material);
        }

        var limit = survey.Reach is double reach ? origin.PreviewReach(reach, survey.Request.Item) : (double?)null;
        for (int i = 0; i < CellsPerTick && survey.Next < survey.Positions.Length; i++)
        {
            if (!TrySurveyCell(survey.Positions[survey.Next], origin, survey.Material.Value, survey.Crops,
                    limit, survey.NearbyCropRadius, survey.MixedDirt, survey.Request.IncludeSlopes, out var cell))
                break;
            survey.Cells[survey.Next++] = cell;
        }

        if (survey.Next != survey.Positions.Length)
        {
            _surveys.Add(survey);
            return;
        }

        var stock = ReadSelectedStock(survey.Player, survey.Request.Item);
        var tracksPlacements = WatchPlacements(survey);
        // Diagnostics report the origin sampled on the last tick of this survey, not the native placement verdict.
        SurveyReach? reading = survey.ReportReach
            ? new SurveyReach(origin, limit) : null;
        survey.Reply(new SurveyReply(survey.Request.Id, SurveyStatus.Ready, survey.Cells,
            (byte)survey.Spacing.PlantSpacing, (byte)survey.Spacing.RowSpacing, survey.Crops is not null,
            survey.EstimatedSpacing, stock?.Count, tracksPlacements, reading, survey.ReportStock ? stock?.Slot ?? 0 : 0,
            IncludeSlopes: survey.ReportStock && survey.Request.IncludeSlopes,
            ItemDistanceCheckDisabled: survey.ReportStock && survey.ItemDistanceCheckDisabled));
    }

    private static bool TrySurveyCell(WorldPosition point, PlacementOrigin origin, byte material, ReadOnlySpan<CropSite> crops,
        double? reach, double nearbyCropRadius, SpringlandsDirt? mixedDirt, bool inspectBeyondReach, out SurveyCell cell)
    {
        cell = new(point.Y, CellState.OutsideSurvey);
        if (origin.OutsideSurvey(point, MaxSurveyDistance))
            return true;

        cell = new(point.Y, CellState.Unavailable);
        if (!ReadGround(point with { Y = point.Y + 1.75 }, 4.25, out var surface))
            return false;
        if (surface is null)
            return true;

        var surfacePoint = point with { Y = surface.Position.Y };
        var state = GridSoil.CropState(surfacePoint, crops, nearbyCropRadius) ?? GridSoil.Classify(surface, material, mixedDirt);
        cell = new(surface.Position.Y, state);
        if (state != CellState.MatchingGround)
            return true;

        bool outsideReach = reach is double maximum && origin.OutsidePlantingReach(surfacePoint, maximum);
        if (outsideReach && !inspectBeyondReach)
        {
            cell = new(surface.Position.Y, CellState.OutsideSurvey);
            return true;
        }

        var start = surface.Position with { Y = surface.Position.Y + 0.4 };
        if (!ReadGround(start with { X = start.X + SurfaceSlope.SampleDistance }, 0.8, out var east) ||
            !ReadGround(start with { Z = start.Z + SurfaceSlope.SampleDistance }, 0.8, out var north))
            return false;

        if (east is null || north is null)
        {
            cell = new(surface.Position.Y, CellState.Unavailable);
            return true;
        }

        double eastRise = east.Position.Y - surface.Position.Y, northRise = north.Position.Y - surface.Position.Y;
        bool level = Math.Abs(eastRise) <= MaxSlopeRise && Math.Abs(northRise) <= MaxSlopeRise;
        cell = new(surface.Position.Y, !level ? CellState.SteepSlope :
            outsideReach ? CellState.OutsideSurvey : CellState.MatchingGround,
            level ? SurfaceSlope.FromRise(eastRise, northRise) : null);
        return true;
    }

    private static bool ReadGround(WorldPosition start, double depth, out VoxelRayHit? hit)
    {
        hit = null;
        if (!Capabilities.Is(GroundCapability))
            return true;

        var result = Queries.GroundBelow(start, depth);
        hit = result.Ok && result.Hit is { Distance: > 0.01 } surface ? surface : null;
        return result.Ok || !GridSoil.ShouldRetry(result.Reason);
    }

    [Subscribe]
    private void OnServerStopping(ServerStoppingEvent _)
    {
        _surveys.Clear();
        _placementWatches.Clear();
        _recentCrops = null;
        _footprints.Clear();
    }
}
