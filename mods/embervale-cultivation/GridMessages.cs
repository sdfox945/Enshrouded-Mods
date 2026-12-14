using Kiln;

namespace EmbervaleCultivation;

internal enum SurveyMode : byte { Preview, Confirm, CheckBatch }

internal sealed record SurveyRequest(uint Id, uint Item, byte Material, GridLayout Layout, SurveyMode Mode = SurveyMode.Preview) : INetMessage<SurveyRequest>
{
    public void Encode(NetWriter writer)
    {
        var anchor = Layout.Anchor;
        var grid = Layout.Settings;
        writer.UInt32(Id).UInt32(Item).Byte(Material).Double(anchor.X).Double(anchor.Y).Double(anchor.Z)
            .Double(Layout.Heading).Byte((byte)grid.Rows).Byte((byte)grid.Columns)
            .Byte((byte)grid.PlantSpacing).Byte((byte)grid.RowSpacing).Byte(grid.AutoSpacing ? (byte)1 : (byte)0).Byte((byte)Mode);
    }

    public static SurveyRequest Decode(ref NetReader reader) => new(reader.UInt32(), reader.UInt32(), reader.Byte(),
        new GridLayout(new WorldPosition(reader.Double(), reader.Double(), reader.Double()), reader.Double(),
            new GridSettings(reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte(), reader.Byte() != 0)), (SurveyMode)reader.Byte());
}

internal enum SurveyStatus : byte
{
    Ready,
    Unavailable,
    Invalid,
    Busy,
    SeedlingChanged,
    ModConflict
}

internal sealed record SurveyReply(uint Id, SurveyStatus Status, SurveyCell[] Cells, byte PlantSpacing = 0, byte RowSpacing = 0,
    bool CropsChecked = false, bool EstimatedSpacing = false, int? Seedlings = null,
    bool TracksPlacements = false) : INetMessage<SurveyReply>
{
    public void Encode(NetWriter writer)
    {
        byte flags = (byte)((CropsChecked ? 1 : 0) | (EstimatedSpacing ? 2 : 0) | (TracksPlacements ? 4 : 0));
        writer.UInt32(Id).Byte((byte)Status).Byte(PlantSpacing).Byte(RowSpacing).Byte(flags)
            .Int32(Seedlings ?? -1).Byte((byte)Cells.Length);
        foreach (var cell in Cells)
            writer.Double(cell.Height).Byte((byte)cell.State);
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

        return new SurveyReply(id, status, cells, plantSpacing, rowSpacing, (flags & 1) != 0, (flags & 2) != 0,
            seedlings < 0 ? null : seedlings, (flags & 4) != 0);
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
