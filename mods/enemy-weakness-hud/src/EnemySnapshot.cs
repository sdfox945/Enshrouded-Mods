using Kiln;

namespace EnemyWeaknessHud;

internal readonly record struct InspectRequest(uint Session, uint Sequence, EntityId Aim, bool Crosshair, bool Overhead,
    bool IncludeCrosshairLevel = false)
    : INetMessage<InspectRequest>
{
    public void Encode(NetWriter writer)
    {
        writer.UInt32(Session).UInt32(Sequence).Entity(Aim).Bool(Crosshair).Bool(Overhead);
        if (IncludeCrosshairLevel)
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
        return new(session, sequence, aim, crosshair, overhead, includeCrosshairLevel);
    }
}

internal sealed record EnemyReading(EntityId Entity, string Name, WorldPosition Head, float Distance, float Health, float Stun, float[] Factors,
    bool IsSpawner = false, int Level = 0)
{
    internal const int DamageTypes = 8;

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
    EnemyReading[] Overhead, int PlayerLevel = 0) : INetMessage<EnemySnapshot>
{
    internal const int MaxTargets = 8;

    public void Encode(NetWriter writer)
    {
        writer.UInt32(Session).UInt32(Sequence).Entity(Aim).Bool(InCombat).Bool(Crosshair is not null);
        Crosshair?.Encode(writer);
        writer.Byte((byte)Overhead.Length);
        foreach (var reading in Overhead)
            reading.Encode(writer);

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
        // Kiln can add up to three zero bytes to a message. Level fields are whole Int32s.
        int levelWords = reader.Remaining / sizeof(int);
        if (levelWords > 0)
        {
            bool hasCrosshairLevel = crosshair is not null && levelWords == count + 2;
            if (!hasCrosshairLevel && (count == 0 || levelWords != count + 1))
                throw new FormatException("Invalid enemy level data.");
            playerLevel = reader.Int32();
            for (int i = 0; i < overhead.Length; i++)
                overhead[i] = overhead[i] with { Level = reader.Int32() };
            if (hasCrosshairLevel)
                crosshair = crosshair! with { Level = reader.Int32() };
        }
        if (reader.Rest().IndexOfAnyExcept((byte)0) >= 0)
            throw new FormatException("Invalid enemy level padding.");
        return new(session, sequence, aim, inCombat, crosshair, overhead, playerLevel);
    }
}
