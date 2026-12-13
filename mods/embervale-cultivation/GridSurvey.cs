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
    private const double SlopeSampleDistance = 0.22;
    private const double MaxSlopeRise = 0.16;

    private sealed class Survey(EntityId player, SurveyRequest request, GridLayout layout, WorldPosition[]? crops,
        bool estimatedSpacing, Action<SurveyReply> reply)
    {
        internal readonly EntityId Player = player;
        internal readonly SurveyRequest Request = request;
        internal readonly Action<SurveyReply> Reply = reply;
        internal readonly GridSettings Spacing = layout.Settings;
        internal readonly WorldPosition[] Positions = layout.Positions();
        internal readonly SurveyCell[] Cells = new SurveyCell[layout.Settings.Count];
        internal readonly WorldPosition[]? Crops = crops;
        internal readonly bool EstimatedSpacing = estimatedSpacing;
        internal readonly long Deadline = Environment.TickCount64 + 5000;
        internal byte? Material;
        internal int Next;
    }

    private readonly Queue<Survey> _surveys = new();
    private sealed record CropSnapshot(WorldPosition Anchor, WorldPosition[] Points, long SampledAt);
    private CropSnapshot? _recentCrops;
    private readonly Dictionary<uint, (double Clearance, bool Estimated)> _footprints = [];

    private void OnSurveyRequest(SurveyRequest request, NetContext context)
    {
        if (context.Player.IsNone)
            return;

        var peer = context.Sender;
        StartSurvey(context.Player, request, reply =>
        {
            if (Network.Available && _channel is { } channel)
                channel.SendTo(peer, reply);
        });
    }

    private void StartSurvey(EntityId playerId, SurveyRequest request, Action<SurveyReply> reply)
    {
        var status = ValidateSurvey(playerId, request, out _);
        if (status == SurveyStatus.Ready &&
            (_surveys.Count >= MaxSurveys || _surveys.Any(survey => survey.Player == playerId)))
            status = SurveyStatus.Busy;

        if (status != SurveyStatus.Ready)
        {
            reply(new SurveyReply(request.Id, status, []));
            return;
        }

        var layout = request.Layout;
        bool estimated = false;
        if (request.Mode != SurveyMode.CheckBatch)
        {
            var fit = ReadSpacing(request.Item, layout);
            layout = layout with { Settings = fit.Settings };
            estimated = fit.Estimated;
        }
        var crops = ReadCrops(layout.Anchor, request.Mode != SurveyMode.Preview);
        _surveys.Enqueue(new Survey(playerId, request, layout, crops, estimated, reply));
    }

    private SurveyStatus ValidateSurvey(EntityId playerId, SurveyRequest request, out WorldPosition position)
    {
        position = default;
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

        position = playerPosition;
        return position.DistanceTo(layout.Anchor) <= MaxAnchorDistance ? SurveyStatus.Ready : SurveyStatus.Invalid;
    }

    private static bool ValidWorldPosition(WorldPosition point) =>
        Math.Abs(point.X) < 1_000_000 && Math.Abs(point.Y) < 1_000_000 && Math.Abs(point.Z) < 1_000_000;

    private (GridSettings Settings, bool Estimated) ReadSpacing(uint item, GridLayout layout)
    {
        if (!layout.Settings.AutoSpacing)
            return (layout.Settings, false);

        if (!_footprints.TryGetValue(item, out var footprint))
        {
            footprint = ReadClearance(item, layout.Anchor);
            _footprints.Add(item, footprint);
            if (footprint.Estimated)
                Log.Info($"No placement dimensions were available for 0x{item:x8}. Using an estimated minimum of {footprint.Clearance:0.##} m.");
        }
        return (layout.Settings.WithMinimumClearance(footprint.Clearance), footprint.Estimated);
    }

    private (double Clearance, bool Estimated) ReadClearance(uint item, WorldPosition anchor)
    {
        if (Content.GameDataAvailable)
        {
            try
            {
                var entry = Content.ItemData.Get($"0x{item:x8}");
                if (entry is not null)
                {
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
                        return (collider, false);
                }

                if (Build.PlacementAvailable)
                {
                    var placement = Build.CheckPlacement($"0x{item:x8}", anchor, Quaternion.Identity);
                    var lo = placement.BoundsMin;
                    var hi = placement.BoundsMax;
                    double x = Math.Max(Math.Abs(lo.X - anchor.X), Math.Abs(hi.X - anchor.X));
                    double z = Math.Max(Math.Abs(lo.Z - anchor.Z), Math.Abs(hi.Z - anchor.Z));
                    if (hi.X > lo.X && hi.Z > lo.Z && double.IsFinite(x) && double.IsFinite(z))
                        return (2 * Math.Sqrt(x * x + z * z) + 0.125, false);
                }
            }
            catch (Exception failure) when (failure is ArgumentException or KeyNotFoundException or KilnUnavailableException or BuildException)
            {
                Log.Info($"Could not read the planting footprint for 0x{item:x8}. {failure.Message}");
            }
        }

        var info = Items.Get(new ItemId(item));
        return (PlantFootprint.EstimatedClearance($"{info?.Name} {info?.DisplayName}"), true);
    }

    private WorldPosition[]? ReadCrops(WorldPosition anchor, bool fresh)
    {
        if (!Capabilities.Is(Crops.Capability) || !Capabilities.Is("kiln.world"))
            return null;

        var now = Environment.TickCount64;
        if (!fresh && _recentCrops is { } known && now - known.SampledAt < 800 && known.Anchor.DistanceTo(anchor) < 4)
            return known.Points;

        var points = new List<WorldPosition>();
        foreach (var plant in Crops.All(anchor, MaxAnchorDistance + MaxSurveyDistance + 5))
        {
            if (World.TryGetPosition(plant.Crop, out var position))
                points.Add(position);
        }
        _recentCrops = new CropSnapshot(anchor, points.ToArray(), now);
        return _recentCrops.Points;
    }

    private void ProcessSurveys(in TickInfo _)
    {
        if (!_surveys.TryDequeue(out var survey))
            return;

        WorldPosition origin = default;
        var status = Environment.TickCount64 < survey.Deadline ?
            ValidateSurvey(survey.Player, survey.Request, out origin) : SurveyStatus.Unavailable;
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
                _surveys.Enqueue(survey);
                return;
            }
            survey.Material = GridSoil.ReferenceId(surface, survey.Request.Material);
        }

        for (int i = 0; i < CellsPerTick && survey.Next < survey.Positions.Length; i++)
        {
            if (!TrySurveyCell(survey.Positions[survey.Next], origin, survey.Material.Value, survey.Crops, out var cell))
                break;
            survey.Cells[survey.Next++] = cell;
        }

        if (survey.Next == survey.Positions.Length)
            survey.Reply(new SurveyReply(survey.Request.Id, SurveyStatus.Ready, survey.Cells,
                (byte)survey.Spacing.PlantSpacing, (byte)survey.Spacing.RowSpacing, survey.Crops is not null, survey.EstimatedSpacing));
        else
            _surveys.Enqueue(survey);
    }

    private static bool TrySurveyCell(WorldPosition point, WorldPosition player, byte material, ReadOnlySpan<WorldPosition> crops, out SurveyCell cell)
    {
        cell = new(point.Y, CellState.OutsideSurvey);
        if (point.DistanceTo(player) > MaxSurveyDistance)
            return true;

        cell = new(point.Y, CellState.Unavailable);
        if (!ReadGround(point with { Y = point.Y + 1.75 }, 4.25, out var surface))
            return false;
        if (surface is null)
            return true;

        var state = GridSoil.HasCrop(point with { Y = surface.Position.Y }, crops)
            ? CellState.Occupied : GridSoil.Classify(surface, material);
        cell = new(surface.Position.Y, state);
        if (state != CellState.MatchingGround)
            return true;

        var start = surface.Position with { Y = surface.Position.Y + 0.4 };
        if (!ReadGround(start with { X = start.X + SlopeSampleDistance }, 0.8, out var east) ||
            !ReadGround(start with { Z = start.Z + SlopeSampleDistance }, 0.8, out var north))
            return false;

        if (east is null || north is null)
        {
            cell = new(surface.Position.Y, CellState.Unavailable);
            return true;
        }

        bool level = Math.Abs(east.Position.Y - surface.Position.Y) <= MaxSlopeRise &&
            Math.Abs(north.Position.Y - surface.Position.Y) <= MaxSlopeRise;
        cell = new(surface.Position.Y, level ? CellState.MatchingGround : CellState.SteepSlope);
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
        _recentCrops = null;
        _footprints.Clear();
    }
}
