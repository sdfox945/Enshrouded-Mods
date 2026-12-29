using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kiln;

namespace Embervale.LootMultipliers;

// Keeps the existing Kiln JSONC file while the mod owns the in-game settings page.
// The host tick owns the file and publishes a fresh snapshot after each successful read or save.
internal sealed class LootSettingsFile(string path)
{
    internal sealed record Edit(string Key, object Original, object Value);
    private sealed record Field(string Key, PropertyInfo[] Chain)
    {
        public Type Type => Chain[^1].PropertyType;
        public RangeAttribute? Range { get; } = Chain[^1].GetCustomAttribute<RangeAttribute>();

        public object? Get(LootServerSettings settings) =>
            Chain.Aggregate((object?)settings, (holder, property) => property.GetValue(holder));

        public void Set(LootServerSettings settings, object value)
        {
            object? holder = settings;
            for (var i = 0; i < Chain.Length - 1; i++)
                holder = Chain[i].GetValue(holder);
            Chain[^1].SetValue(holder, value);
        }
    }

    private static readonly Dictionary<string, Field> Fields = Entries(typeof(LootServerSettings), "", [])
        .ToDictionary(field => field.Key, StringComparer.OrdinalIgnoreCase);
    private static readonly LootServerSettings Defaults = new();
    internal static IEnumerable<string> Keys => Fields.Keys;
    internal static object Default(string key) => Fields[key].Get(Defaults)!;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        WriteIndented = true,
    };
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private string? _source;
    public LootServerSettings Value { get; private set; } = new();
    public string? LastError { get; private set; }
    internal string? LastWriteError { get; private set; }
    public event Action<IReadOnlyList<string>>? Changed;

    public void Load(bool create = false)
    {
        string? source;
        LootServerSettings settings;
        try
        {
            source = Read();
            if (source == _source && LastError is null && !create)
                return;
            settings = Parse(source);
            if (source is null && create)
            {
                source = JsonSerializer.Serialize(settings, Json) + Environment.NewLine;
                Write(source, expected: null);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            LastError = DescribeError(error);
            return;
        }
        Publish(source, settings);
    }

    public string? TrySet(string key, object input)
    {
        if (LastError is not null)
            return "Fix the loot configuration file before applying a change.";
        var field = Fields[key];
        object value = input;
        if (field.Type == typeof(int) && input is string text)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                return "Enter a whole number.";
            value = number;
        }
        return Save([new(field.Key, field.Get(Value)!, value)]);
    }

    internal string? TryApply(IReadOnlyCollection<Edit> edits, Func<LootServerSettings, string?>? validate = null)
    {
        Load();
        return Save(edits, validate);
    }

    private string? Save(IReadOnlyCollection<Edit> edits, Func<LootServerSettings, string?>? validate = null)
    {
        LastWriteError = null;
        if (LastError is not null)
            return "Fix the loot configuration file before applying a change.";
        foreach (var edit in edits)
        {
            if (!Fields.TryGetValue(edit.Key, out var field) || !field.Type.IsInstanceOfType(edit.Value))
                return "Invalid setting or value.";
            if (field.Range is { } range)
            {
                var number = Convert.ToDouble(edit.Value, CultureInfo.InvariantCulture);
                if (!double.IsFinite(number) || number < range.Min || number > range.Max)
                    return $"Enter a value from {range.Min} to {range.Max}.";
            }
            if (edit.Value is int[] values && (edit.Key.StartsWith("tierOdds.", StringComparison.OrdinalIgnoreCase)
                ? values.Length != 0 && (values.Length != 5 || values.Any(n => n is < 0 or > 100) || values.Sum() != 100)
                : values.Length != 2 || values[0] is < 0 or > 100 || values[1] is < 0 or > 10))
                return $"Invalid values for {edit.Key}.";
            if (!Same(field.Get(Value), edit.Original))
                return $"{edit.Key} changed on the host. Discard or reopen the draft and review the new value.";
        }

        string edited;
        LootServerSettings settings;
        try
        {
            edited = _source ?? "{}";
            foreach (var change in edits)
            {
                if (Same(change.Value, change.Original)) continue;
                byte[] utf8 = Encoding.UTF8.GetBytes(edited);
                var reader = new Utf8JsonReader(utf8, new JsonReaderOptions
                {
                    CommentHandling = ReadOptions.CommentHandling,
                    AllowTrailingCommas = ReadOptions.AllowTrailingCommas,
                });
                reader.Read();
                var edit = FindEdit(ref reader, Fields[change.Key].Key.Split('.'), 0, JsonSerializer.Serialize(change.Value));
                edited = Encoding.UTF8.GetString(utf8.AsSpan(0, edit.Start)) + edit.Text
                    + Encoding.UTF8.GetString(utf8.AsSpan(edit.End));
            }
            if (edited == (_source ?? "{}")) return null;
            settings = Parse(edited);
            if (validate?.Invoke(settings) is { } validation) return validation;
            Write(edited, expected: _source);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            LastWriteError = DescribeError(error);
            return "Could not save loot settings. Refresh and check the host log if it happens again.";
        }
        Publish(edited, settings);
        return null;
    }

    public object? Get(string key) => Fields[key].Get(Value);

    private static string DescribeError(Exception error) => error switch
    {
        JsonException { LineNumber: { } line, BytePositionInLine: { } column } =>
            $"Invalid JSON near line {line + 1}, byte {column + 1}.",
        JsonException => "Invalid settings JSON.",
        UnauthorizedAccessException => "Access denied. Check directory and file permissions.",
        _ => "The settings file could not be accessed or changed during the update.",
    };
    internal static object? From(LootServerSettings settings, string key) => Fields[key].Get(settings);

    internal static LootServerSettings CopyForEditor(LootServerSettings original)
    {
        var copy = new LootServerSettings();
        foreach (var field in Fields.Values)
        {
            var value = field.Get(original)!;
            field.Set(copy, value is int[] { Length: > 5 } ? new[] { int.MinValue } : value);
        }
        return copy;
    }

    internal static bool TryDecodeEdit(string key, JsonElement value, out object? decoded)
    {
        decoded = null;
        if (!Fields.TryGetValue(key, out var field) || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return false;
        try { decoded = value.Deserialize(field.Type); }
        catch (JsonException) { return false; }
        return decoded is not null;
    }

    private string? Read()
    {
        try { return File.ReadAllText(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private void Write(string source, string? expected)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(pending, source);
            if (Read() != expected)
                throw new IOException("The settings file changed during the edit. Try again.");
            File.Move(pending, path, overwrite: true);
        }
        finally
        {
            File.Delete(pending);
        }
    }

    private void Publish(string? source, LootServerSettings settings)
    {
        var previous = Value;
        Value = settings;
        _source = source;
        LastError = null;
        if (Changed is not { } changed)
            return;
        var keys = Fields.Values.Where(field => !Same(field.Get(previous), field.Get(settings)))
            .Select(field => field.Key).ToArray();
        if (keys.Length > 0)
            changed(keys);
    }

    internal static bool Same(object? before, object? after) => before is int[] left && after is int[] right
        ? left.AsSpan().SequenceEqual(right) : Equals(before, after);

    private static IEnumerable<Field> Entries(Type type, string prefix, PropertyInfo[] chain)
    {
        foreach (var property in type.GetProperties())
        {
            var key = prefix + JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            PropertyInfo[] next = [..chain, property];
            if (property.PropertyType == typeof(bool) || property.PropertyType == typeof(int)
                || property.PropertyType == typeof(double) || property.PropertyType == typeof(decimal) || property.PropertyType.IsArray)
                yield return new(key, next);
            else
                foreach (var field in Entries(property.PropertyType, key + ".", next))
                    yield return field;
        }
    }

    private static LootServerSettings Parse(string? source)
    {
        var settings = new LootServerSettings();
        if (source is null)
            return settings;
        using var document = JsonDocument.Parse(source, ReadOptions);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("Loot settings must be a JSON object.");
        ReadSection(document.RootElement, "", settings);
        return settings;
    }

    private static void ReadSection(JsonElement section, string prefix, LootServerSettings settings)
    {
        foreach (var property in section.EnumerateObject())
        {
            var key = prefix + property.Name;
            if (!Fields.TryGetValue(key, out var field))
            {
                if (property.Value.ValueKind == JsonValueKind.Object && prefix.Length == 0)
                    ReadSection(property.Value, key + ".", settings);
                continue;
            }
            object? value;
            try
            {
                value = property.Value.Deserialize(field.Type, Json);
            }
            catch (JsonException)
            {
                // Keep the typed defaults for malformed individual entries, as Kiln did.
                continue;
            }
            if (field.Range is { } range)
            {
                if (value is int number)
                    value = Math.Clamp(number, (int)range.Min, (int)range.Max);
                if (value is double fraction)
                    value = double.IsFinite(fraction) ? Math.Clamp(fraction, range.Min, range.Max) : null;
            }
            if (value is not null)
                field.Set(settings, value);
        }
    }

    private static (int Start, int End, string Text) FindEdit(ref Utf8JsonReader reader, string[] keys, int depth, string json)
    {
        int sectionStart = (int)reader.BytesConsumed;
        bool hasMembers = false;
        (int Start, int End, string Text)? edit = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            hasMembers = true;
            bool match = string.Equals(reader.GetString(), keys[depth], StringComparison.OrdinalIgnoreCase);
            reader.Read();
            int start = (int)reader.TokenStartIndex;
            if (match && depth + 1 < keys.Length && reader.TokenType == JsonTokenType.StartObject)
                edit = FindEdit(ref reader, keys, depth + 1, json);
            else
            {
                reader.Skip();
                if (match)
                    edit = (start, (int)reader.BytesConsumed, NestedValue(keys, depth + 1, json));
            }
        }
        return edit ?? (sectionStart, sectionStart,
            $"\n  {JsonSerializer.Serialize(keys[depth])}: {NestedValue(keys, depth + 1, json)}{(hasMembers ? "," : "\n")}");
    }

    private static string NestedValue(string[] keys, int from, string value)
    {
        for (var i = keys.Length - 1; i >= from; i--)
            value = $"{{ {JsonSerializer.Serialize(keys[i])}: {value} }}";
        return value;
    }
}
