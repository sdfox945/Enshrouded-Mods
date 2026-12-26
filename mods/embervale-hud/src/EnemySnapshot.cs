using Kiln;

namespace EmbervaleHud;

internal readonly record struct InspectRequest(uint Session, uint Sequence, EntityId Aim, bool Crosshair, bool Overhead,
    bool IncludeCrosshairLevel = false, bool IncludeHealthTotals = false, bool IncludePlayerReadings = false)
    : INetMessage<InspectRequest>
{
    public void Encode(NetWriter writer)
    {
        writer.UInt32(Session).UInt32(Sequence).Entity(Aim).Bool(Crosshair).Bool(Overhead);
        if (IncludeCrosshairLevel || IncludeHealthTotals || IncludePlayerReadings)
            writer.Byte(IncludeCrosshairLevel ? (byte)1 : (byte)0);
        if (IncludeHealthTotals || IncludePlayerReadings)
            writer.Byte(IncludeHealthTotals ? (byte)1 : (byte)0);
        if (IncludePlayerReadings)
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
        return new(session, sequence, aim, crosshair, overhead, includeCrosshairLevel, includeHealthTotals, includePlayerReadings);
    }
}

internal sealed record EnemyReading(EntityId Entity, string Name, WorldPosition Head, float Distance, float Health, float Stun, float[] Factors,
    bool IsSpawner = false, int Level = 0, int CurrentHealth = 0, int MaxHealth = 0, bool IsPassiveWildlife = false)
{
    // These authority-only bits never enter the Classic serializer.
    internal bool Boss {get;init;}
    internal bool TargetsViewer {get;init;}
    internal const int DamageTypes = 8;
    internal bool IsPlayer => Entity.IsPlayer;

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

internal sealed record EnemySnapshot(uint Session, uint Sequence, EntityId Aim, bool InCombat, EnemyReading? Crosshair,
    EnemyReading[] Overhead, int PlayerLevel = 0, bool IncludeHealthTotals = false) : INetMessage<EnemySnapshot>
{
    internal const int MaxTargets = 8;
    // Negative values cannot be player levels in the legacy trailer.
    private const int HealthTrailer = -1;

    public void Encode(NetWriter writer)
    {
        writer.UInt32(Session).UInt32(Sequence).Entity(Aim).Bool(InCombat).Bool(Crosshair is not null);
        Crosshair?.Encode(writer);
        writer.Byte((byte)Overhead.Length);
        foreach (var reading in Overhead)
            reading.Encode(writer);

        if (IncludeHealthTotals && (Crosshair is not null || Overhead.Length > 0))
        {
            writer.Int32(HealthTrailer).Int32(PlayerLevel);
            if (Crosshair is { } panel)
                EncodeVitals(writer, panel);
            foreach (var reading in Overhead)
                EncodeVitals(writer, reading);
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
            if (playerLevel == HealthTrailer)
            {
                includeHealthTotals = true;
                int readings = count + (crosshair is null ? 0 : 1);
                if (readings == 0 || levelWords != 2 + readings * 3)
                    throw new FormatException("Invalid enemy health data.");
                playerLevel = reader.Int32();
                if (crosshair is not null)
                    crosshair = DecodeVitals(crosshair, ref reader);
                for (int i = 0; i < overhead.Length; i++)
                    overhead[i] = DecodeVitals(overhead[i], ref reader);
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

    private static void EncodeVitals(NetWriter writer, EnemyReading reading) =>
        writer.Int32(reading.Level).Int32(reading.CurrentHealth).Int32(reading.MaxHealth);

    private static EnemyReading DecodeVitals(EnemyReading reading, ref NetReader reader)
    {
        int level = reader.Int32();
        int current = reader.Int32();
        int max = reader.Int32();
        if (current < 0 || max < 0)
            throw new FormatException("Invalid enemy health totals.");
        return reading with { Level = level, CurrentHealth = current, MaxHealth = max };
    }
}
