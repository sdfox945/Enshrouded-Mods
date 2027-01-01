using Kiln;

namespace EmbervaleCultivation;

internal enum SurveyMode : byte { Preview, Confirm, CheckBatch }

internal sealed record SurveyRequest(uint Id, uint Item, byte Material, GridLayout Layout, SurveyMode Mode = SurveyMode.Preview,
    bool TraceReach = false, bool IncludeSlopes = false) : INetMessage<SurveyRequest>
{
    public void Encode(NetWriter writer)
    {
        var anchor = Layout.Anchor;
        var grid = Layout.Settings;
        writer.UInt32(Id).UInt32(Item).Byte(Material).Double(anchor.X).Double(anchor.Y).Double(anchor.Z)
            .Double(Layout.Heading).Byte((byte)grid.Rows).Byte((byte)grid.Columns)
            .Byte((byte)grid.PlantSpacing).Byte((byte)grid.RowSpacing).Byte(grid.AutoSpacing ? (byte)1 : (byte)0)
            .Byte((byte)((byte)Mode | (TraceReach ? 128 : 0) | (IncludeSlopes ? 64 : 0)));
    }

    public static SurveyRequest Decode(ref NetReader reader)
    {
        var id = reader.UInt32();
        var item = reader.UInt32();
        var material = reader.Byte();
        var layout = new GridLayout(new WorldPosition(reader.Double(), reader.Double(), reader.Double()), reader.Double(),
            new GridSettings(reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte() != 0));
        var mode = reader.Byte();
        return new(id, item, material, layout, (SurveyMode)(mode & 63), (mode & 128) != 0, (mode & 64) != 0);
    }
}

internal enum SurveyStatus : byte
{
    Ready,
    Unavailable,
    Invalid,
    Busy,
    SeedlingChanged,
    ModConflict,
    OutsideRange
}

internal readonly record struct SurveyReach(PlacementOrigin Origin, double? EstimatedReach);

internal readonly record struct GridOriginRequest(uint Batch, uint Item, bool TraceAim = false) : INetMessage<GridOriginRequest>
{
    public void Encode(NetWriter writer) => writer.UInt32(Batch).UInt32(Item).Byte(TraceAim ? (byte)1 : (byte)0);
    public static GridOriginRequest Decode(ref NetReader reader) => new(reader.UInt32(), reader.UInt32(), reader.Byte() != 0);
}

internal readonly record struct GridOriginReply(uint Batch, SurveyReach Reach, WorldPosition? Character = null,
    System.Numerics.Vector3? CameraDirection = null) : INetMessage<GridOriginReply>
{
    public void Encode(NetWriter writer)
    {
        var position = Reach.Origin.Position;
        byte flags = (byte)((Reach.Origin.UsesSpark ? 1 : 0) | (Character.HasValue ? 2 : 0) | (CameraDirection.HasValue ? 4 : 0));
        writer.UInt32(Batch).Double(position.X).Double(position.Y).Double(position.Z)
            .Byte(flags).Double(Reach.EstimatedReach ?? 0);
        if (Character is { } body)
            writer.Double(body.X).Double(body.Y).Double(body.Z);
        if (CameraDirection is { } aim)
            writer.Double(aim.X).Double(aim.Y).Double(aim.Z);
    }

    public static GridOriginReply Decode(ref NetReader reader)
    {
        uint batch = reader.UInt32();
        var point = new WorldPosition(reader.Double(), reader.Double(), reader.Double());
        byte flags = reader.Byte();
        double range = reader.Double();
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.Z) ||
            flags > 7 || !double.IsFinite(range) || range < 0)
            throw new FormatException("Invalid active planting origin.");
        WorldPosition? character = (flags & 2) != 0 ? new WorldPosition(reader.Double(), reader.Double(), reader.Double()) : null;
        System.Numerics.Vector3? aim = (flags & 4) != 0
            ? new System.Numerics.Vector3((float)reader.Double(), (float)reader.Double(), (float)reader.Double()) : null;
        if ((character is { } body && (!double.IsFinite(body.X) || !double.IsFinite(body.Y) || !double.IsFinite(body.Z))) ||
            (aim is { } direction && (!float.IsFinite(direction.LengthSquared()) || direction.LengthSquared() is < 0.8f or > 1.2f)))
            throw new FormatException("Invalid planting aim reading.");
        return new(batch, new SurveyReach(new PlacementOrigin(point, (flags & 1) != 0), range > 0 ? range : null),
            character, aim);
    }
}

internal sealed record SurveyReply(uint Id, SurveyStatus Status, SurveyCell[] Cells, byte PlantSpacing = 0, byte RowSpacing = 0,
    bool CropsChecked = false, bool EstimatedSpacing = false, int? Seedlings = null,
    bool TracksPlacements = false, SurveyReach? Reach = null, ulong SelectedSlot = 0, bool IncludeSlopes = false,
    bool ItemDistanceCheckDisabled = false) : INetMessage<SurveyReply>
{
    internal const int MaximumSlopedReplyBytes = 54 + 11 * GridSettings.MaxCells;
    internal SelectedStack? Stock => SelectedSlot != 0 && Seedlings is int count ? new(SelectedSlot, count) : null;

    public void Encode(NetWriter writer)
    {
        byte flags = (byte)((CropsChecked ? 1 : 0) | (EstimatedSpacing ? 2 : 0) | (TracksPlacements ? 4 : 0) |
            (Reach.HasValue ? 8 : 0) | (SelectedSlot != 0 ? 16 : 0) | (IncludeSlopes ? 32 : 0) |
            (ItemDistanceCheckDisabled ? 64 : 0));
        writer.UInt32(Id).Byte((byte)Status).Byte(PlantSpacing).Byte(RowSpacing).Byte(flags)
            .Int32(Seedlings ?? -1).Byte((byte)Cells.Length);
        foreach (var cell in Cells)
            writer.Double(cell.Height).Byte((byte)cell.State);
        if (Reach is { } reach)
        {
            var origin = reach.Origin.Position;
            writer.Double(origin.X).Double(origin.Y).Double(origin.Z).Byte(reach.Origin.UsesSpark ? (byte)1 : (byte)0)
                .Double(reach.EstimatedReach ?? 0);
        }
        if (SelectedSlot != 0)
            writer.UInt64(SelectedSlot);
        if (IncludeSlopes)
        {
            foreach (var cell in Cells)
            {
                if (cell.Slope is { } slope)
                    writer.Byte((byte)(128 + slope.East)).Byte((byte)(128 + slope.North));
                else
                    writer.Byte(0).Byte(0);
            }
        }
    }

    public static SurveyReply Decode(ref NetReader reader)
    {
        var id = reader.UInt32();
        var status = (SurveyStatus)reader.Byte();
        var plantSpacing = reader.Byte();
        var rowSpacing = reader.Byte();
        byte flags = reader.Byte();
        int seedlings = reader.Int32();
        if (seedlings is < -1 or > ushort.MaxValue)
            throw new FormatException("Invalid selected seedling count.");

        int count = reader.Byte();
        if (count > GridSettings.MaxCells)
            throw new FormatException("Too many grid cells.");

        var cells = new SurveyCell[count];
        for (int i = 0; i < count; i++)
            cells[i] = new SurveyCell(reader.Double(), (CellState)reader.Byte());

        SurveyReach? reach = null;
        if ((flags & 8) != 0)
        {
            var position = new WorldPosition(reader.Double(), reader.Double(), reader.Double());
            var spark = reader.Byte();
            var limit = reader.Double();
            if (!double.IsFinite(position.X) || !double.IsFinite(position.Y) || !double.IsFinite(position.Z) ||
                spark > 1 || !double.IsFinite(limit) || limit < 0)
                throw new FormatException("Invalid planting reach reading.");
            reach = new SurveyReach(new PlacementOrigin(position, spark != 0), limit > 0 ? limit : null);
        }

        ulong slot = (flags & 16) != 0 ? reader.UInt64() : 0;
        bool slopes = (flags & 32) != 0;
        if (slopes)
        {
            for (int index = 0; index < cells.Length; index++)
            {
                int east = reader.Byte() - 128, north = reader.Byte() - 128;
                if (east == -128 && north == -128)
                    continue;
                if (east is < -80 or > 80 || north is < -80 or > 80)
                    throw new FormatException("Invalid planting surface slope.");
                cells[index] = cells[index] with { Slope = new SurfaceSlope((sbyte)east, (sbyte)north) };
            }
        }
        return new SurveyReply(id, status, cells, plantSpacing, rowSpacing, (flags & 1) != 0, (flags & 2) != 0,
            seedlings < 0 ? null : seedlings, (flags & 4) != 0, reach, slot, slopes, (flags & 64) != 0);
    }
}

internal enum PlacementOutcome : byte { Unknown, Placed, Refused, Protected }

internal readonly record struct PlacementFeedback(uint BatchId, byte Index, PlacementOutcome Outcome)
    : INetMessage<PlacementFeedback>
{
    public void Encode(NetWriter writer) => writer.UInt32(BatchId).Byte(Index).Byte((byte)Outcome);

    public static PlacementFeedback Decode(ref NetReader reader)
    {
        var result = new PlacementFeedback(reader.UInt32(), reader.Byte(), (PlacementOutcome)reader.Byte());
        if (result.Index >= GridSettings.MaxCells || result.Outcome is PlacementOutcome.Unknown || !Enum.IsDefined(result.Outcome))
            throw new FormatException("Invalid planting feedback.");
        return result;
    }
}
