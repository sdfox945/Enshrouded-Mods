// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kiln;

namespace EmbervaleMinimap;

internal sealed class MinimapPreferences(string path)
{
    internal sealed record Field(PropertyInfo Property, string Path, object Default, RangeAttribute? Range);

    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
    private static readonly JsonSerializerOptions WriteOptions = new() { Converters = { new JsonStringEnumConverter() } };
    private static readonly MinimapSettings Defaults = new();
    internal static readonly IReadOnlyDictionary<string, Field> Fields = typeof(MinimapSettings).GetProperties()
        .Where(property => property.CanWrite)
        .Select(property => new Field(property, JsonNamingPolicy.CamelCase.ConvertName(property.Name),
            property.GetValue(Defaults)!, property.GetCustomAttribute<RangeAttribute>()))
        .ToDictionary(field => field.Path, StringComparer.OrdinalIgnoreCase);

    private MinimapSettings _value = new();
    private string? _source, _error;
    private long _nextRead;
    private int _editRevision;
    private readonly object _publication = new();
    private Task<(string? Source, MinimapSettings? Settings, string? Error)>? _pendingRead;
    private int _readRevision;
    public MinimapSettings Value => Volatile.Read(ref _value);
    public string? Error => Volatile.Read(ref _error);

    public void Poll(long now)
    {
        if (now < _nextRead) return;
        _nextRead = now + 2000;
        try
        {
            string source = Read();
            if (source != _source) Publish(source, Parse(source));
            Volatile.Write(ref _error, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Volatile.Write(ref _error, $"Could not read Embervale settings. {ex.Message}");
        }
    }

    public void PollInBackground(long now)
    {
        if (_pendingRead is { } read)
        {
            if (!read.IsCompleted) return;
            _pendingRead = null;
            var (source, settings, error) = read.GetAwaiter().GetResult();
            lock (_publication)
            {
                if (_readRevision == _editRevision)
                {
                    if (settings is not null) Publish(source!, settings);
                    Volatile.Write(ref _error, error);
                }
            }
        }
        if (now < _nextRead) return;
        _nextRead = now + 2000;
        string? previous;
        lock (_publication)
        {
            _readRevision = _editRevision;
            previous = _source;
        }
        _pendingRead = Task.Run(() =>
        {
            try
            {
                string source = Read();
                return (source, source != previous ? Parse(source) : null, (string?)null);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return ((string?)null, (MinimapSettings?)null, $"Could not read Embervale settings. {ex.Message}");
            }
        });
    }

    public bool TrySet(string key, object value, out string error) =>
        TryApply([new(key, value)], out _, out error);

    public bool TryApply(IEnumerable<KeyValuePair<string, object>> edits,
        out KeyValuePair<string, object>[] undo, out string error)
    {
        undo = [];
        try
        {
            string source = Read();
            var current = Parse(source);
            var previous = new List<KeyValuePair<string, object>>();
            string edited = source;
            foreach (var (key, value) in edits)
            {
                var field = Fields[key];
                if (!field.Property.PropertyType.IsInstanceOfType(value) ||
                    (value is int number && field.Range is { } range && (number < range.Min || number > range.Max)))
                {
                    error = $"Invalid value for {field.Path}.";
                    return false;
                }
                object before = field.Property.GetValue(current)!;
                if (Equals(before, value)) continue;
                previous.Add(new(field.Path, before));
                edited = Edit(edited, field.Path, JsonSerializer.Serialize(value, WriteOptions));
                field.Property.SetValue(current, value);
            }
            if (edited != source)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(pending, edited);
                    if (Read() != source) throw new IOException("The settings file changed during the edit. Try again.");
                    File.Move(pending, path, overwrite: true);
                }
                finally
                {
                    File.Delete(pending);
                }
            }
            lock (_publication)
            {
                Publish(edited, current);
                _editRevision++;
            }
            undo = previous.ToArray();
            error = "";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = $"Could not save Embervale settings. {ex.Message}";
            return false;
        }
    }

    private string Read() => File.Exists(path) ? File.ReadAllText(path) : "{}\n";

    private void Publish(string source, MinimapSettings value)
    {
        Volatile.Write(ref _value, value);
        Volatile.Write(ref _error, null);
        _source = source;
    }

    private static MinimapSettings Parse(string source)
    {
        using var json = JsonDocument.Parse(source, ReadOptions);
        if (json.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Expected a JSON object.");
        var settings = new MinimapSettings();
        bool hasCanvasPreference = false, legacyCanvas = false;
        foreach (var entry in json.RootElement.EnumerateObject())
        {
            var element = entry.Value;
            string? text = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
            if (entry.Name.Equals("renderingTest", StringComparison.OrdinalIgnoreCase))
            {
                legacyCanvas = string.Equals(text?.Trim(), "KilnCanvas", StringComparison.OrdinalIgnoreCase) ||
                    TryReadInt(element, text, out int mode) && mode == 2;
                continue;
            }
            if (!Fields.TryGetValue(entry.Name, out var field)) continue;
            hasCanvasPreference |= field.Property.Name == nameof(MinimapSettings.UseKilnCanvas);
            var type = field.Property.PropertyType;
            object? value = null;
            if (type == typeof(string)) value = text;
            else if (type == typeof(bool)) value = element.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => text?.Trim().ToLowerInvariant() switch
                {
                    "true" or "on" or "yes" or "1" => true,
                    "false" or "off" or "no" or "0" => false,
                    _ => null
                }
            };
            else if (type == typeof(int) && TryReadInt(element, text, out int number))
                value = field.Range is { } range ? Math.Clamp(number, (int)range.Min, (int)range.Max) : number;
            else if (type.IsEnum && Enum.TryParse(type, text ?? element.GetRawText(), true, out var choice) &&
                choice is not null && Enum.IsDefined(type, choice))
                value = choice;
            field.Property.SetValue(settings, value ?? field.Default);
        }
        if (!hasCanvasPreference) settings.UseKilnCanvas = legacyCanvas;
        return settings;
    }

    private static bool TryReadInt(JsonElement element, string? text, out int number) =>
        element.ValueKind == JsonValueKind.Number ? element.TryGetInt32(out number)
            : int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);

    private static string Edit(string source, string key, string replacement)
    {
        // Change just the selected token so Kiln's JSONC comments and other settings stay intact.
        byte[] utf8 = Encoding.UTF8.GetBytes(source);
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        reader.Read();
        int objectStart = (int)reader.BytesConsumed;
        int start = -1, end = -1;
        bool hasMembers = false;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            hasMembers = true;
            bool match = string.Equals(reader.GetString(), key, StringComparison.OrdinalIgnoreCase);
            reader.Read();
            int valueStart = (int)reader.TokenStartIndex;
            reader.Skip();
            if (match) (start, end) = (valueStart, (int)reader.BytesConsumed);
        }
        if (start < 0)
        {
            start = end = objectStart;
            replacement = $"\n  {JsonSerializer.Serialize(key)}: {replacement}{(hasMembers ? "," : "\n")}";
        }
        return Encoding.UTF8.GetString(utf8.AsSpan(0, start)) + replacement + Encoding.UTF8.GetString(utf8.AsSpan(end));
    }
}
