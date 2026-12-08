using System.Globalization;

namespace SkillPointRewards;

public sealed partial class SkillPointRewardsMod
{
    internal const string ColdHeightsOverride = "cold-heights";
    internal const string KnowledgePrefix = "game:knowledge_";

    internal static bool TryKnowledgeId(string text, out uint flag)
    {
        flag = 0;
        return text.Length == KnowledgePrefix.Length + 8
            && text.StartsWith(KnowledgePrefix, StringComparison.Ordinal)
            && uint.TryParse(text.AsSpan(KnowledgePrefix.Length), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out flag);
    }

    internal static Dictionary<string, int> ParseLocationOverrides(IEnumerable<string> entries, Action<string> warn)
    {
        var overrides = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var fields = (entry ?? "").Split('=', 2, StringSplitOptions.TrimEntries);
            var id = fields[0].ToLowerInvariant();
            if (fields.Length != 2
                || (id != ColdHeightsOverride && !TryKnowledgeId(id, out _))
                || !byte.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                warn($"Ignored invalid location override '{entry}'. Use game:knowledge_XXXXXXXX=0…255 or cold-heights=0…255.");
                continue;
            }

            if (ColdHeightsRoots.Contains(id))
                warn($"Ignored individual Cold Heights plant override '{id}'. Set the whole well with '{ColdHeightsOverride}'.");
            else if (!overrides.TryAdd(id, value))
                warn($"Ignored duplicate location override '{id}'. The first value is used.");
        }
        return overrides;
    }
}
