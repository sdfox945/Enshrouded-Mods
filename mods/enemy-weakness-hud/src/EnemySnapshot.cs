using Kiln;

namespace EnemyWeaknessHud;

internal readonly record struct InspectRequest(uint Session, uint Sequence, EntityId Aim, bool Crosshair, bool Overhead)
    : INetMessage<InspectRequest>
{
    public void Encode(NetWriter writer) => writer.UInt32(Session).UInt32(Sequence).Entity(Aim).Bool(Crosshair).Bool(Overhead);
    public static InspectRequest Decode(ref NetReader reader) =>
        new(reader.UInt32(), reader.UInt32(), reader.Entity(), reader.Bool(), reader.Bool());
}

internal sealed record EnemyReading(EntityId Entity, string Name, WorldPosition Head, float Distance, float Health, float Stun, float[] Factors,
    bool IsSpawner = false)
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
    EnemyReading[] Overhead) : INetMessage<EnemySnapshot>
{
    internal const int MaxTargets = 8;

    public void Encode(NetWriter writer)
    {
        writer.UInt32(Session).UInt32(Sequence).Entity(Aim).Bool(InCombat).Bool(Crosshair is not null);
        Crosshair?.Encode(writer);
        writer.Byte((byte)Overhead.Length);
        foreach (var reading in Overhead)
            reading.Encode(writer);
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
        return new(session, sequence, aim, inCombat, crosshair, overhead);
    }
}
