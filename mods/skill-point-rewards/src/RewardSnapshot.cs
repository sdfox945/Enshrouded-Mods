using Kiln;
using Kiln.Registry;
using static SkillPointRewards.SkillPointRewardsMod;

namespace SkillPointRewards;

internal enum RewardKind : byte { Root, Well, ColdHeights }

internal readonly record struct WorldReward(byte Points, RewardKind Kind);

internal sealed class RewardSnapshot(int level, Dictionary<uint, WorldReward> world) : INetMessage<RewardSnapshot>
{
    private const int MaxWireRows = 512;
    private static readonly Guid GameKnowledge = Guid.Parse("cb1eeb8b-f58a-4785-bf0f-6dd5437e9a5b");
    private static readonly uint[] ColdFlags = ColdHeightsRoots.Select(id =>
    {
        TryKnowledgeId(id, out var flag);
        return flag;
    }).ToArray();

    internal int Level { get; } = level;
    private readonly Dictionary<uint, WorldReward> _world = world;
    internal bool FitsChannel => _world.Count <= MaxWireRows;
    internal bool TryWorldReward(uint flag, out WorldReward reward) => _world.TryGetValue(flag, out reward);

    internal static RewardSnapshot? ReadApplied()
    {
        if (!Registries.Available || !ReflectedResources.Available)
            return null;

        var resource = ReflectedResources.Get(GameKnowledge, "keen::GameKnowledgeResource");
        if (resource is null)
            return null;

        var kinds = new Dictionary<uint, RewardKind>();
        var levelRate = 0;
        Registries.Read(stage =>
        {
            levelRate = stage.Balance.SkillPointsPerLevel;
            foreach (var entry in stage.Knowledge.Select("*"))
            {
                if (!TryKnowledgeId(entry.Id.ToString(), out var flag))
                    continue;
                kinds[flag] = ColdFlags.Contains(flag) ? RewardKind.ColdHeights
                    : entry.Kind == KnowledgeRewardKind.ElixirWell ? RewardKind.Well : RewardKind.Root;
            }
        });

        // The served list is what the game counts, including other mods' award edits.
        var rewards = new Dictionary<uint, WorldReward>();
        var count = resource.Count("skillPoints");
        for (var row = 0; row < count; row++)
        {
            var flag = resource.Get<uint>($"skillPoints[{row}].knowledgeId.id.value");
            if (!kinds.TryGetValue(flag, out var kind))
                return null;
            rewards.Add(flag, new WorldReward(resource.Get<byte>($"skillPoints[{row}].amount"), kind));
        }

        return levelRate is >= 0 and <= 1000 && rewards.Count > 0 ? new RewardSnapshot(levelRate, rewards) : null;
    }

    internal string Describe(RewardKind kind)
    {
        var points = _world.Values.Where(reward => reward.Kind == kind).Select(reward => reward.Points).ToArray();
        if (points.Length == 0)
            return "Unavailable";
        var min = points.Min();
        var max = points.Max();
        return min == max ? $"+{min}" : $"+{min} to +{max}";
    }

    internal string ColdSplit() => ColdFlags.All(_world.ContainsKey)
        ? string.Join(" + ", ColdFlags.Select(flag => _world[flag].Points))
        : "Unavailable";

    internal string CompareTo(RewardSnapshot server)
    {
        var changes = new List<string>();
        if (Level != server.Level)
            changes.Add("level-up");
        foreach (var (kind, label) in new[]
        {
            (RewardKind.Root, "roots"), (RewardKind.Well, "wells"), (RewardKind.ColdHeights, "Cold Heights")
        })
        {
            var localRows = _world.Where(entry => entry.Value.Kind == kind).OrderBy(entry => entry.Key);
            var serverRows = server._world.Where(entry => entry.Value.Kind == kind).OrderBy(entry => entry.Key);
            if (!localRows.SequenceEqual(serverRows))
                changes.Add(label);
        }
        return changes.Count == 0 ? "Matches client" : $"Differs: {string.Join(", ", changes)}";
    }

    internal string FirstWorldDifference(RewardSnapshot server)
    {
        foreach (var flag in _world.Keys.Union(server._world.Keys).Order())
        {
            var localKnown = _world.TryGetValue(flag, out var local);
            var serverKnown = server._world.TryGetValue(flag, out var remote);
            if (localKnown && serverKnown && local == remote)
                continue;
            var localPoints = localKnown ? $"+{local.Points}" : "unavailable";
            var serverPoints = serverKnown ? $"+{remote.Points}" : "unavailable";
            return $"{flag:x8} · client {localPoints} / server {serverPoints}";
        }
        return "";
    }

    public void Encode(NetWriter writer)
    {
        writer.UInt16((ushort)Level).UInt16((ushort)_world.Count);
        foreach (var (flag, reward) in _world.OrderBy(entry => entry.Key))
            writer.UInt32(flag).Byte(reward.Points).Byte((byte)reward.Kind);
    }

    public static RewardSnapshot Decode(ref NetReader reader)
    {
        var level = reader.UInt16();
        var count = reader.UInt16();
        var padding = reader.Remaining - count * 6;
        if (level > 1000 || count is 0 or > MaxWireRows || padding is < 0 or > 3)
            throw new NetFormatException("Invalid skill-point reward snapshot.");

        var rewards = new Dictionary<uint, WorldReward>(count);
        for (var i = 0; i < count; i++)
        {
            var id = reader.UInt32();
            var points = reader.Byte();
            var kind = (RewardKind)reader.Byte();
            if (kind > RewardKind.ColdHeights || !rewards.TryAdd(id, new WorldReward(points, kind)))
                throw new NetFormatException("Duplicate or invalid skill-point reward entry.");
        }
        if (reader.Rest().IndexOfAnyExcept((byte)0) >= 0)
            throw new NetFormatException("Invalid padding in the skill-point reward snapshot.");
        return new RewardSnapshot(level, rewards);
    }
}
