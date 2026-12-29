using Kiln;

namespace EnemyWeaknessHud;

internal readonly record struct InspectRequest(uint Session, uint Sequence, EntityId Aim, bool Crosshair, bool Overhead,
    bool IncludeCrosshairLevel = false, bool IncludeHealthTotals = false, bool IncludePlayerReadings = false,
    bool IncludeTamingProgress = false, bool IncludeTamingAlert = false, byte VisibleEnemyAspect = 0, bool IncludeMarks = false)
    : INetMessage<InspectRequest>
{
    public void Encode(NetWriter writer)
    {
        writer.UInt32(Session).UInt32(Sequence).Entity(Aim).Bool(Crosshair).Bool(Overhead);
        bool visible = VisibleEnemyAspect != 0 || IncludeMarks;
        if (IncludeCrosshairLevel || IncludeHealthTotals || IncludePlayerReadings || IncludeTamingProgress || IncludeTamingAlert || visible)
            writer.Byte(IncludeCrosshairLevel ? (byte)1 : (byte)0);
        if (IncludeHealthTotals || IncludePlayerReadings || IncludeTamingProgress || IncludeTamingAlert || visible)
            writer.Byte(IncludeHealthTotals ? (byte)1 : (byte)0);
        if (IncludePlayerReadings || IncludeTamingProgress || IncludeTamingAlert || visible)
            writer.Byte(IncludePlayerReadings ? (byte)1 : (byte)0);
        if (IncludeTamingProgress || IncludeTamingAlert || visible)
            writer.Byte(IncludeTamingProgress ? (byte)1 : (byte)0);
        if (IncludeTamingAlert || visible)
            writer.Byte(IncludeTamingAlert ? (byte)1 : (byte)0);
        if (visible)
            writer.Byte(VisibleEnemyAspect);
        if (IncludeMarks)
            writer.Byte(1);
    }

    public static InspectRequest Decode(ref NetReader reader)
    {
        uint session = reader.UInt32();
        uint sequence = reader.UInt32();
        var aim = reader.Entity();
        bool crosshair = reader.Bool();
        bool overhead = reader.Bool();
        // A legacy request may have zero padding here.
        bool includeCrosshairLevel = !reader.End && reader.Byte() == 1;
        bool includeHealthTotals = !reader.End && reader.Byte() == 1;
        bool includePlayerReadings = !reader.End && reader.Byte() == 1;
        bool includeTamingProgress = !reader.End && reader.Byte() == 1;
        bool includeTamingAlert = !reader.End && reader.Byte() == 1;
        byte visibleEnemyAspect = reader.End ? (byte)0 : reader.Byte();
        bool includeMarks = !reader.End && reader.Byte() == 1;
        return new(session, sequence, aim, crosshair, overhead, includeCrosshairLevel, includeHealthTotals, includePlayerReadings,
            includeTamingProgress, includeTamingAlert, visibleEnemyAspect, includeMarks);
    }
}

internal sealed record EnemyReading(EntityId Entity, string Name, WorldPosition Head, float Distance, float Health, float Stun, float[] Factors,
    bool IsSpawner = false, int Level = 0, int CurrentHealth = 0, int MaxHealth = 0, bool IsPassiveWildlife = false)
{
    internal const int DamageTypes = 8;
    internal bool IsPlayer => Entity.IsPlayer;
    // The health float carries the unavailable marker through the existing wire format.
    internal bool WildlifeWithoutHealth => !IsPlayer && !IsSpawner && float.IsNaN(Health);
    internal TamingProgress? Taming { get; init; }
    internal EnemyMarks Marks { get; init; }

    internal void Encode(NetWriter writer)
    {
        writer.Entity(Entity).String(Name).Position(Head).Single(Distance).Single(Health).Single(Stun);
        foreach (float factor in Factors)
            writer.Single(factor);
        writer.Bool(IsSpawner);
    }

    internal static EnemyReading Decode(ref NetReader reader)
    {
        var entity = reader.Entity();
        var name = reader.String(192);
        var head = reader.Position3();
        float distance = reader.Single();
        float health = reader.Single();
        float stun = reader.Single();
        var factors = new float[DamageTypes];
        for (int i = 0; i < factors.Length; i++)
            factors[i] = reader.Single();
        return new(entity, name, head, distance, health, stun, factors, reader.Bool());
    }
}

internal enum TamingStatus { Wild = 1, PursuingBait, EatingBait, Tamed }
internal enum TamingAlert { Unavailable, Relaxed, Alert, Danger }

internal readonly record struct TamingProgress(int Completed, int Required, TamingStatus Status)
{
    internal TamingAlert Alert { get; init; }
    internal bool IsValid => Required is > 0 and <= byte.MaxValue && Completed >= 0 && Completed <= Required &&
        Status is >= TamingStatus.Wild and <= TamingStatus.Tamed && Alert is >= TamingAlert.Unavailable and <= TamingAlert.Danger;
}

internal sealed record EnemySnapshot(uint Session, uint Sequence, EntityId Aim, bool InCombat, EnemyReading? Crosshair,
    EnemyReading[] Overhead, int PlayerLevel = 0, bool IncludeHealthTotals = false) : INetMessage<EnemySnapshot>
{
    internal const int MaxTargets = 8;
    // Negative values cannot be player levels in the legacy trailer.
    private const int HealthTrailer = -1;
    private const int TamingTrailer = -2;
    private const int MarksTrailer = -3;

    public void Encode(NetWriter writer)
    {
        writer.UInt32(Session).UInt32(Sequence).Entity(Aim).Bool(InCombat).Bool(Crosshair is not null);
        Crosshair?.Encode(writer);
        writer.Byte((byte)Overhead.Length);
        foreach (var reading in Overhead)
            reading.Encode(writer);

        bool includeMarks = Crosshair?.Marks.Any == true || Array.Exists(Overhead, reading => reading.Marks.Any);
        bool includeTaming = Crosshair?.Taming is not null || Array.Exists(Overhead, reading => reading.Taming is not null);
        bool includeTotals = IncludeHealthTotals || includeTaming;
        if ((includeTotals || includeMarks) && (Crosshair is not null || Overhead.Length > 0))
        {
            writer.Int32(includeMarks ? MarksTrailer : includeTaming ? TamingTrailer : HealthTrailer).Int32(PlayerLevel);
            if (includeMarks)
                writer.Int32((includeTotals ? 1 : 0) | (includeTaming ? 2 : 0));
            if (Crosshair is { } panel)
                EncodeVitals(writer, panel, includeTotals, includeTaming, includeMarks);
            foreach (var reading in Overhead)
                EncodeVitals(writer, reading, includeTotals, includeTaming, includeMarks);
            return;
        }

        // Keep the overhead level trailer intact for clients without crosshair level support.
        int crosshairLevel = Crosshair?.Level ?? 0;
        if (Overhead.Length > 0 || crosshairLevel > 0)
            writer.Int32(PlayerLevel);
        foreach (var reading in Overhead)
            writer.Int32(reading.Level);
        if (crosshairLevel > 0)
            writer.Int32(crosshairLevel);
    }

    public static EnemySnapshot Decode(ref NetReader reader)
    {
        uint session = reader.UInt32();
        uint sequence = reader.UInt32();
        var aim = reader.Entity();
        bool inCombat = reader.Bool();
        var crosshair = reader.Bool() ? EnemyReading.Decode(ref reader) : null;
        int count = reader.Byte();
        if (count > MaxTargets)
            throw new FormatException("Too many enemy readings.");
        var overhead = new EnemyReading[count];
        for (int i = 0; i < overhead.Length; i++)
            overhead[i] = EnemyReading.Decode(ref reader);
        int playerLevel = 0;
        bool includeHealthTotals = false;
        // Kiln can add up to three zero bytes to a message. Level fields are whole Int32s.
        int levelWords = reader.Remaining / sizeof(int);
        if (levelWords > 0)
        {
            playerLevel = reader.Int32();
            if (playerLevel is HealthTrailer or TamingTrailer or MarksTrailer)
            {
                includeHealthTotals = true;
                bool includeMarks = playerLevel == MarksTrailer;
                bool includeTaming = playerLevel == TamingTrailer;
                int readings = count + (crosshair is null ? 0 : 1);
                if (readings == 0 || levelWords < (includeMarks ? 3 : 2))
                    throw new FormatException("Invalid enemy vitals data.");
                playerLevel = reader.Int32();
                if (includeMarks)
                {
                    int flags = reader.Int32();
                    if ((uint)flags > 3)
                        throw new FormatException("Invalid enemy vitals flags.");
                    includeHealthTotals = (flags & 1) != 0;
                    includeTaming = (flags & 2) != 0;
                }
                int wordsPerReading = 3 + (includeTaming ? 3 : 0) + (includeMarks ? 1 : 0);
                if (levelWords != (includeMarks ? 3 : 2) + readings * wordsPerReading)
                    throw new FormatException("Invalid enemy vitals data.");
                if (crosshair is not null)
                    crosshair = DecodeVitals(crosshair, ref reader, includeTaming, includeMarks);
                for (int i = 0; i < overhead.Length; i++)
                    overhead[i] = DecodeVitals(overhead[i], ref reader, includeTaming, includeMarks);
            }
            else
            {
                bool hasCrosshairLevel = crosshair is not null && levelWords == count + 2;
                if (!hasCrosshairLevel && (count == 0 || levelWords != count + 1))
                    throw new FormatException("Invalid enemy level data.");
                for (int i = 0; i < overhead.Length; i++)
                    overhead[i] = overhead[i] with { Level = reader.Int32() };
                if (hasCrosshairLevel)
                    crosshair = crosshair! with { Level = reader.Int32() };
            }
        }
        if (reader.Rest().IndexOfAnyExcept((byte)0) >= 0)
            throw new FormatException("Invalid enemy level padding.");
        return new(session, sequence, aim, inCombat, crosshair, overhead, playerLevel, includeHealthTotals);
    }

    private static void EncodeVitals(NetWriter writer, EnemyReading reading, bool includeTotals, bool includeTaming, bool includeMarks)
    {
        writer.Int32(reading.Level).Int32(includeTotals ? reading.CurrentHealth : 0).Int32(includeTotals ? reading.MaxHealth : 0);
        if (includeTaming)
        {
            var taming = reading.Taming.GetValueOrDefault();
            // Older clients opt out of the alert byte and receive the original phase value.
            writer.Int32(taming.Completed).Int32(taming.Required).Int32((int)taming.Status | ((int)taming.Alert << 8));
        }
        if (includeMarks)
            writer.Int32(reading.Marks.Packed);
    }

    private static EnemyReading DecodeVitals(EnemyReading reading, ref NetReader reader, bool includeTaming, bool includeMarks)
    {
        int level = reader.Int32();
        int current = reader.Int32();
        int max = reader.Int32();
        if (current < 0 || max < 0)
            throw new FormatException("Invalid enemy health totals.");
        TamingProgress? taming = null;
        if (includeTaming)
        {
            int completed = reader.Int32();
            int required = reader.Int32();
            int status = reader.Int32();
            var value = new TamingProgress(completed, required, (TamingStatus)(status & byte.MaxValue))
            {
                Alert = (TamingAlert)(status >> 8),
            };
            if (value != default)
            {
                if (!value.IsValid || reading.IsPlayer || reading.IsSpawner)
                    throw new FormatException("Invalid animal taming data.");
                taming = value;
            }
        }
        var marks = includeMarks ? EnemyMarks.Decode(reader.Int32()) : default;
        if (marks.Any && (reading.IsPlayer || reading.IsSpawner))
            throw new FormatException("Invalid target for enemy marks.");
        return reading with { Level = level, CurrentHealth = current, MaxHealth = max, Taming = taming, Marks = marks };
    }
}
