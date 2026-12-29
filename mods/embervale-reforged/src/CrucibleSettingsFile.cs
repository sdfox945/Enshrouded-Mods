using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kiln;

namespace EmbervaleReforged;

internal sealed class ReforgedServerSettings
{
    public CrucibleSettings Crucible { get; set; } = new();
}

// Keeps the existing Kiln JSONC file while the mod owns the in-game settings page.
// The host tick owns the file and publishes a fresh snapshot after each successful read or save.
internal sealed class CrucibleSettingsFile(string path)
{
    private sealed record Field(string Key, PropertyInfo[] Chain)
    {
        public Type Type => Chain[^1].PropertyType;
        public RangeAttribute? Range { get; } = Chain[^1].GetCustomAttribute<RangeAttribute>();

        public object? Get(ReforgedServerSettings settings) =>
            Chain.Aggregate((object?)settings, (holder, property) => property.GetValue(holder));

        public void Set(ReforgedServerSettings settings, object value)
        {
            object? holder = settings;
            for (var i = 0; i < Chain.Length - 1; i++)
                holder = Chain[i].GetValue(holder);
            Chain[^1].SetValue(holder, value);
        }
    }

    private static readonly Dictionary<string, Field> Fields = Entries(typeof(ReforgedServerSettings), "", [])
        .ToDictionary(field => field.Key, StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private string? _source;
    internal Func<string,bool>? MaterialExists { get; set; }
    public ReforgedServerSettings Value { get; private set; } = new();
    public string? LastError { get; private set; }
    public event Action<IReadOnlyList<string>>? Changed;

    public void Load(bool create = false)
    {
        string? source;
        ReforgedServerSettings settings;
        try
        {
            source = Read();
            if (source == _source && LastError is null && !create)
                return;
            settings = Parse(source);
            settings.Crucible.Validate(MaterialExists);
            if (source is null && create)
            {
                source = JsonSerializer.Serialize(settings, Json) + Environment.NewLine;
                Write(source, expected: null);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            LastError = error.Message;
            return;
        }
        Publish(source, settings);
    }

    public string? TrySet(string key, object input)
    {
        if (LastError is not null)
            return "Fix the Crucible configuration file before applying a change.";
        var field = Fields[key];
        object value = input;
        if (field.Type == typeof(int) && input is string text)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                return "Enter a whole number.";
            value = number;
        }
        if (!field.Type.IsInstanceOfType(value))
            return "Invalid value.";
        if (field.Range is { } range && value is int integer && (integer < range.Min || integer > range.Max))
            return $"Enter a value from {range.Min} to {range.Max}.";

        string edited;
        ReforgedServerSettings settings;
        try
        {
            if (Same(field.Get(Value), value))
                return null;
            var source = _source ?? "{}";
            byte[] utf8 = Encoding.UTF8.GetBytes(source);
            var reader = new Utf8JsonReader(utf8, new JsonReaderOptions
            {
                CommentHandling = ReadOptions.CommentHandling,
                AllowTrailingCommas = ReadOptions.AllowTrailingCommas,
            });
            reader.Read();
            var edit = FindEdit(ref reader, field.Key.Split('.'), 0, JsonSerializer.Serialize(value));
            edited = Encoding.UTF8.GetString(utf8.AsSpan(0, edit.Start)) + edit.Text
                + Encoding.UTF8.GetString(utf8.AsSpan(edit.End));
            settings = Parse(edited);
            settings.Crucible.Validate(MaterialExists);
            Write(edited, expected: _source);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return $"Could not save Crucible settings. {error.Message}";
        }
        Publish(edited, settings);
        return null;
    }

    public object? Get(string key) => Fields[key].Get(Value);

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

    private void Publish(string? source, ReforgedServerSettings settings)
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

    private static bool Same(object? before, object? after) => before is int[] left && after is int[] right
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

    private static ReforgedServerSettings Parse(string? source)
    {
        var settings = new ReforgedServerSettings();
        if (source is null)
            return settings;
        using var document = JsonDocument.Parse(source, ReadOptions);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("Crucible settings must be a JSON object.");
        RejectDuplicates(document.RootElement);
        ReadSection(document.RootElement, "", settings);
        settings.Crucible.Validate();
        return settings;
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if(element.ValueKind==JsonValueKind.Array)
            foreach(var child in element.EnumerateArray()) RejectDuplicates(child);
        if(element.ValueKind!=JsonValueKind.Object) return;
        var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var property in element.EnumerateObject())
        {
            if(!keys.Add(property.Name)) throw new JsonException("Duplicate Crucible field or ingredient.");
            RejectDuplicates(property.Value);
        }
    }

    private static void ReadSection(JsonElement section, string prefix, ReforgedServerSettings settings)
    {
        foreach (var property in section.EnumerateObject())
        {
            var key = prefix + property.Name;
            if (key.Equals("crucible",StringComparison.OrdinalIgnoreCase))
            {
                RejectDuplicates(property.Value);
                settings.Crucible=property.Value.Deserialize<CrucibleSettings>(new JsonSerializerOptions(Json)
                {
                    PropertyNameCaseInsensitive=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
                }) ?? throw new JsonException("Crucible must be an object.");
                continue;
            }
            throw new JsonException($"Unknown server setting {key}. Only Crucible settings belong in this file.");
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

