using System.Text.Json;
using System.Text.Json.Serialization;

namespace Embervale.RisingThreat;

internal sealed record ThreatSettings
{
    public const int MinLevelsPerFlame = 1;
    public const int MaxLevelsPerFlame = 10;
    public const int MinOffset = -20;
    public const int MaxOffset = 20;
    public const int MinTarget = 1;
    public const int MaxTarget = 50;
    public const int MinDetectionRadius = 20;
    public const int MaxDetectionRadius = 120;
    public const int MaxCategoryOffset = 10;
    public const int MaxVariation = 10;

    public bool Enabled { get; init; } = true;
    public bool ScaleWeakerEnemies { get; init; } = true;
    public bool ScaleHigherEnemies { get; init; }
    public int LevelsPerFlame { get; init; } = 5;
    public int TargetLevelOffset { get; init; } = -2;
    public int MaximumScalingTarget { get; init; } = 48;
    public int DetectionRadius { get; init; } = 80;
    public bool ScaleFell { get; init; } = true;
    public bool ScaleScavengers { get; init; } = true;
    public bool ScaleVukah { get; init; } = true;
    public bool ScaleHostileWildlife { get; init; } = true;
    public bool ScaleOtherHostiles { get; init; } = true;
    public bool ScaleDungeonEnemies { get; init; } = true;
    public bool ScaleHostileSummons { get; init; } = true;
    public bool ScaleEliteEnemies { get; init; } = true;
    public bool ScaleBosses { get; init; } = true;
    public bool LowerBosses { get; init; }
    public int EliteLevelOffset { get; init; }
    public int BossLevelOffset { get; init; }
    public bool EnableLevelVariation { get; init; } = true;
    public int VariationChance { get; init; } = 100;
    public int MaximumLevelsBelow { get; init; } = 2;
    public int MaximumLevelsAbove { get; init; }
    public bool VaryEliteLevels { get; init; }
    public bool VaryBossLevels { get; init; }
    public bool EnableDiagnostics { get; init; }

    [JsonIgnore]
    public bool AdjustsEnemies => Enabled && (ScaleWeakerEnemies || ScaleHigherEnemies);

    public string? Validate()
    {
        if (LevelsPerFlame is < MinLevelsPerFlame or > MaxLevelsPerFlame)
            return $"Levels per Flame Strength must be {MinLevelsPerFlame} to {MaxLevelsPerFlame}.";
        if (TargetLevelOffset is < MinOffset or > MaxOffset)
            return $"Target Level Offset must be {MinOffset} to {MaxOffset}.";
        if (MaximumScalingTarget is < MinTarget or > MaxTarget)
            return $"Maximum Scaling Target must be {MinTarget} to {MaxTarget}.";
        if (DetectionRadius is < MinDetectionRadius or > MaxDetectionRadius)
            return $"Enemy Detection Radius must be {MinDetectionRadius} to {MaxDetectionRadius} metres.";
        if (EliteLevelOffset is < -MaxCategoryOffset or > MaxCategoryOffset ||
            BossLevelOffset is < -MaxCategoryOffset or > MaxCategoryOffset)
            return $"Rank offsets must be between {-MaxCategoryOffset} and {MaxCategoryOffset}.";
        if (VariationChance is < 0 or > 100)
            return "Variation chance must be 0 to 100 percent.";
        if (MaximumLevelsBelow is < 0 or > MaxVariation || MaximumLevelsAbove is < 0 or > MaxVariation)
            return $"Variation limits must be 0 to {MaxVariation} levels.";
        return null;
    }

    public static int? ValidFlame(int? flame) => flame is >= 1 and <= 11 ? flame : null;

    public int? Target(int? flame) => ValidFlame(flame) is { } level
        ? Math.Clamp(level * LevelsPerFlame + TargetLevelOffset, MinTarget, MaximumScalingTarget)
        : null;

    public static int BaseCeiling(int flame) => Math.Min(5 * flame, 50);
}

internal sealed class ThreatSettingsFile(string path)
{
    private const int SizeLimit = 16_384;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true,
    };

    private (DateTime Modified, long Length)? _seen;
    private bool _checked;
    private string? _source;
    public ThreatSettings Value { get; private set; } = new();
    public string? Error { get; private set; }
    public bool Usable { get; private set; }
    public ulong Revision { get; private set; }

    public void Refresh(bool force = false)
    {
        try
        {
            var stamp = Stamp();
            if (_checked && !force && _seen == stamp) return;
            _checked = true;
            _seen = stamp;
            var source = Read();
            if (_source != source || Error is not null)
            {
                var value = source is null ? new ThreatSettings() :
                    JsonSerializer.Deserialize<ThreatSettings>(source, Json) ?? throw new JsonException("Enter a settings object.");
                if (value.Validate() is { } invalid) throw new JsonException(invalid);
                Publish(source, value);
            }
            Error = null;
            Usable = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Error = error.Message;
        }
    }

    public string? Save(ThreatSettings value, ulong expectedRevision)
    {
        Refresh(force: true);
        if (expectedRevision != Revision) return "The settings changed. Review the current values and try again.";
        if (Error is not null) return "Fix the server configuration file before saving settings here.";
        if (value.Validate() is { } invalid) return invalid;
        if (value == Value && _source is not null) return null;

        string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var source = JsonSerializer.Serialize(value, Json) + Environment.NewLine;
            File.WriteAllText(pending, source);
            if (Read() != _source) return "The configuration file changed during this edit. Try again.";
            File.Move(pending, path, overwrite: true);
            _checked = false;
            Publish(source, value);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"The settings could not be saved. {error.Message}";
        }
        finally
        {
            try { File.Delete(pending); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private (DateTime, long)? Stamp()
    {
        var info = new FileInfo(path);
        return info.Exists ? (info.LastWriteTimeUtc, info.Length) : null;
    }

    private string? Read()
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length > SizeLimit) throw new IOException("Settings file exceeds 16 KiB.");
            using var reader = new StreamReader(stream);
            var buffer = new char[SizeLimit + 1];
            int length = reader.ReadBlock(buffer);
            if (length > SizeLimit) throw new IOException("Settings file exceeds 16 KiB.");
            return new string(buffer, 0, length);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private void Publish(string? source, ThreatSettings value)
    {
        if (_source != source || Value != value) Revision++;
        _source = source;
        Value = value;
    }
}
