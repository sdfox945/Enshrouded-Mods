using System.Text.Json;
using System.Text.Json.Serialization;

namespace EmbervaleHud;

// Only this mod's data directory is writable. Profiles never supply paths or file names.
internal sealed class LayoutStore
{
    private readonly string _legacy, _library, _tools, _exchange;
    private const int MaxBook = 512 * 1024, MaxShare = 32 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 16,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true
    };
    private byte[]? _observed;
    private bool _readOnly, _fromBackup;
    internal string? Warning { get; private set; }
    internal bool HasBackup => File.Exists(_library + ".previous");
    internal LayoutStore(string location)
    {
        _legacy = Path.Combine(location, "layouts-v1.json");
        _library = Path.Combine(location, "layouts-v2.json");
        _tools = Path.Combine(location, "editor-v1.json");
        _exchange = Path.Combine(location, "Exchange");
    }

    internal static bool Expected(Exception e) => e is IOException or UnauthorizedAccessException or
        InvalidDataException or JsonException or ArgumentException or OverflowException;
    private static void Regular(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Redirected path.");
    }
    private static byte[] Read(string file, int limit)
    {
        Regular(file);
        using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (f.Length == 0 && limit != MaxBook || f.Length > limit) throw new InvalidDataException("File size out of range.");
        var bytes = new byte[(int)f.Length];
        f.ReadExactly(bytes);
        return bytes;
    }
    private static void Unique(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            if (element.GetArrayLength() > Math.Max(Element.Count,Library.MaxProfiles)) throw new InvalidDataException("Too many profiles.");
            foreach (var el in element.EnumerateArray()) Unique(el);
        }
        if (element.ValueKind != JsonValueKind.Object) return;
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in element.EnumerateObject())
        {
            if (!keys.Add(field.Name)) throw new InvalidDataException("Duplicate field.");
            Unique(field.Value);
        }
    }
    private static T Parse<T>(byte[] data) where T : class
    {
        using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 16 });
        Unique(doc.RootElement);
        return JsonSerializer.Deserialize<T>(data, Json) ?? throw new InvalidDataException("Empty document.");
    }
    private static Layout Normalize(Layout d)
    {
        var result=d with { Theme=d.Theme.Identify() };
        for(int i=0;i<Element.Count;i++)
            if(d[i].Override is {} skin)result=result.Set(i,d[i] with {Override=skin.Identify()});
        for(int i=0;i<d.GroupCount;i++)
        {
            var group=d.Get(i);
            if(group.Override is {} value)result=result.Replace(group,group with {Override=value.Identify()});
        }
        return result;
    }
    private static Library Normalize(Library book)=>book with {
        Current=Normalize(book.Current),Saved=Array.ConvertAll(book.Saved,item=>item with {Design=Normalize(item.Design)})};

    // Preserve an authored older preset as a detached design when its built-in evolves.
    private static Library KeepDesign(Library book)
    {
        if(book.Active!=null&&Presets.BuiltIn(book.Active)&&!Array.Exists(Presets.All,p=>p.Name==book.Active&&p.Design==book.Current))
            return book with {Active=null};
        return book;
    }
    private static Library Decode(byte[] data)
    {
        var book = KeepDesign(Parse<Library>(data));
        if (!book.Valid()) throw new InvalidDataException("Unknown format or invalid profile.");
        return Normalize(book);
    }
    private static void Atomic(string path, byte[] bytes, string? backup = null)
    {
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes);
                output.Flush(true);
            }
            if (File.Exists(path))
            {
                Regular(path);
                if (backup != null && File.Exists(backup)) Regular(backup);
                File.Replace(tmp, path, backup);
            }
            else File.Move(tmp, path);
        }
        finally
        {
            try { File.Delete(tmp); } catch (Exception e) when (Expected(e)) { }
        }
    }
    internal Library? Load()
    {
        if (!File.Exists(_library))
        {
            if (!HasBackup)
            {
                if(!File.Exists(_legacy))return null;
                try
                {
                    var old=Parse<Library>(Read(_legacy,MaxBook));
                    var converted=KeepDesign(old with {Version=2});
                    if(old.Version!=1 || !converted.Valid())throw new InvalidDataException();
                    Warning="Old book in preview. Apply to upgrade.";
                    return Normalize(converted);
                }
                catch(Exception e) when(Expected(e))
                {
                    Warning="Old library needs review. Apply disabled.";
                    _readOnly=true;
                    return null;
                }
            }
            try
            {
                var previous = Previous();
                Warning = "Recovered previous file. Apply to keep.";
                return previous;
            }
            catch (Exception e) when (Expected(e)) { return null; }
        }
        try
        {
            _observed = Read(_library, MaxBook);
            var value = Decode(_observed);
            return value;
        }
        catch (Exception ex) when (Expected(ex))
        {
            // Never silently downgrade an unfamiliar schema.
            _readOnly = true;
            Warning = "Layout file needs review. Apply disabled.";
            if (_observed == null) return null;
            try
            {
                using var doc = JsonDocument.Parse(_observed);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("Version", out var ver)
                    && (ver.ValueKind != JsonValueKind.Number || !ver.TryGetInt32(out int n) || n != 2)) return null;
            }
            catch (JsonException) { }
            try
            {
                var previous = Previous();
                _fromBackup = true;
                _readOnly = false;
                Warning = "Recovered previous file. Apply to keep.";
                return previous;
            }
            catch (Exception e) when (Expected(e)) { return null; }
        }
    }
    internal Library Previous() => Decode(Read(_library + ".previous", MaxBook));
    internal ToolPrefs Preferences()
    {
        try
        {
            if (File.Exists(_tools))
            {
                var p = Parse<ToolPrefs>(Read(_tools, 8192));
                if (p.Valid()) return p;
            }
        }
        catch (Exception ex) when (Expected(ex)) { }
        return new();
    }
    internal bool Remember(ToolPrefs prefs)
    {
        try
        {
            if (!prefs.Valid()) return false;
            Atomic(_tools, JsonSerializer.SerializeToUtf8Bytes(prefs, Json));
            return true;
        }
        catch (Exception ex) when (Expected(ex)) { return false; }
    }

    // Publish one authoritatively validated document. If the Kiln lease cannot
    // commit, restore the exact previous document rather than leave mixed state.
    internal bool Commit(Library book, Library previous, Func<bool> publish)
    {
        if (_readOnly) return false;
        if(!book.Valid()){Warning="Invalid draft. Layout not saved.";return false;}
        Warning=null;
        byte[]? bytes = null;
        bool written = false;
        try
        {
            if (_observed == null ? File.Exists(_library) :
                !_observed.AsSpan().SequenceEqual(Read(_library, MaxBook)))
                throw new IOException("Layout changed outside this editor.");
            if (_observed != null && !_fromBackup && ReferenceEquals(book, previous)) return publish();
            bytes = JsonSerializer.SerializeToUtf8Bytes(book, Json);
            if (bytes.Length > MaxBook) throw new InvalidDataException("Library too large.");
            Decode(bytes);
            if (_observed == null && !HasBackup) Atomic(_library + ".previous", JsonSerializer.SerializeToUtf8Bytes(previous, Json));
            Atomic(_library, bytes, _fromBackup ? _library + "." + Guid.NewGuid().ToString("N") + ".damaged" : _library + ".previous");
            written = true;
            if (!Read(_library, MaxBook).AsSpan().SequenceEqual(bytes) || !publish())
            {
                Warning="Layout commit failed. Reopen to review.";
                return false;
            }
            written = false;
            _observed = bytes;
            _fromBackup = false;
            Warning = null;
            return true;
        }
        catch (Exception e) when (Expected(e))
        {
            Warning = "Save failed. Check file or reopen game.";
            return false;
        }
        finally
        {
            if (written)
            {
                try
                {
                    if (!Read(_library, MaxBook).AsSpan().SequenceEqual(bytes)) throw new IOException();
                    if (_observed == null) File.Delete(_library);
                    else Atomic(_library, _observed);
                }
                catch (Exception e) when (Expected(e)) { _readOnly = true; Warning = "Check the previous layout backup."; }
            }
        }
    }

    internal string Export(string name, Layout layout)
    {
        if(Presets.BuiltIn(name))name=name.Replace(" • "," ",StringComparison.Ordinal);
        if (!Library.NameOK(name) || !layout.Valid()) throw new InvalidDataException();
        Directory.CreateDirectory(_exchange);
        Regular(_exchange);
        var payload=JsonSerializer.SerializeToUtf8Bytes(new Share(2,name,layout),Json);
        if(payload.Length>MaxShare)throw new InvalidDataException("Too large to share.");
        string file = "HUD-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)
            + "-" + Guid.NewGuid().ToString("N")[..6] + ".json";
        using var stream = new FileStream(Path.Combine(_exchange, file), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(payload);
        return file;
    }

    internal string[] Files()
    {
        Directory.CreateDirectory(_exchange);
        Regular(_exchange);
        return Directory.EnumerateFiles(_exchange, "*.json", SearchOption.TopDirectoryOnly)
            .Take(256).Select(p => Path.GetFileName(p)).Where(SafeFile).OrderDescending(StringComparer.Ordinal).ToArray();
    }
    private static bool SafeFile(string name) => name.Length is > 5 and <= 80 &&
        name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && name[0] != '.' &&
        name.All(c => char.IsLetterOrDigit(c) || c is '.' or ' ' or '-' or '_');
    internal Share Import(string file)
    {
        if (!SafeFile(file)) throw new InvalidDataException("Invalid layout filename.");
        Regular(_exchange);
        var share = Parse<Share>(Read(Path.Combine(_exchange, file), MaxShare));
        if (share.Version is not (1 or 2) || !Library.NameOK(share.Name) || share.Design?.Valid() != true)
            throw new InvalidDataException("Invalid layout.");
        return share with { Design=Normalize(share.Design) };
    }
}
