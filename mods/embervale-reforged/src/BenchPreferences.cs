using System.Text.Json;
using System.Text.Json.Nodes;
using Kiln;

namespace EmbervaleReforged;

#pragma warning disable KILNX033
public sealed partial class EmbervaleReforgedMod
{
    private volatile int _benchScale = 100;
    private volatile PurchasePreferences _purchasePreferences=PurchasePreferences.Default;
    private volatile string? _scaleError;
    private string _scalePath = "";

    private void LoadBenchScale()
    {
        _scalePath = Path.Combine(Config.Directory, "embervale-reforged-client.json");
        try
        {
            var settings=ReadClientSettings();
            _benchScale = ReadBenchScale(settings);
            _purchasePreferences=PurchasePreferences.Read(settings);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            _scaleError = "Check embervale-reforged-client.json before saving the Gear Bench scale.";
        }
    }

    internal static int ReadBenchScale(JsonObject settings) =>
        settings["gearBenchScale"] is JsonValue field && field.TryGetValue<int>(out int n)
            && n is >= 75 and <= 150 && n % 5 == 0 ? n : 100;

    private JsonObject ReadClientSettings() => !File.Exists(_scalePath) ? new JsonObject() :
        JsonNode.Parse(File.ReadAllText(_scalePath), documentOptions: new()
            { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
            ?? throw new JsonException("Expected an object.");

    private void SaveBenchScale(int scale) => SaveClientSettings(values=>values["gearBenchScale"]=scale);
    private void SavePurchasePreferences(Func<PurchasePreferences,PurchasePreferences> change) =>
        SaveClientSettings(values=>change(PurchasePreferences.Read(values)).Write(values));

    private void SaveClientSettings(Action<JsonObject> update)
    {
        string temporary = _scalePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var values = ReadClientSettings();
            update(values);
            File.WriteAllText(temporary, values.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, _scalePath, overwrite: true);
            _benchScale = ReadBenchScale(values);
            _purchasePreferences=PurchasePreferences.Read(values);
            _scaleError = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            _scaleError = "Could not save Gear Bench preferences. Check the client settings file.";
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn(e.Message); }
        }
    }

    private readonly UiKit _scaleKit = new();
    private void DrawBenchScale(UiDraw ui)
    {
        var kit = _scaleKit.Begin(ui);
        var r = kit.ContentArea;
        long value = _benchScale;
        float x = r.X + kit.U(10);
        float y = r.Y;
        const string label = "Gear Bench scale";
        kit.Text(x,y+kit.U(8),label,GameTextStyle.UiControl);
        float stepX = x + kit.Measure(label,GameTextStyle.UiControl).Width + kit.U(16);
        var opt = new UiStepperOptions { Step = 5, Compact = true, Text = $"{value}%", PlateWidth = 72 };
        if (stepX + kit.StepperWidth(opt.Text!,opt) > r.X+r.Width)
        {
            stepX = x;
            y += kit.U(44)*kit.TextGrow;
        }
        if (kit.Stepper("bench-scale",stepX,y,ref value,75,150,opt))
            Client.Post(() => SaveBenchScale((int)value));
        kit.At(x, y + kit.LastStepper.Height + kit.U(7));
        if (ui.ActionButton("Reset scale to 100%", options: new UiWidgetOptions { Compact = true, Disabled = value == 100 }))
            Client.Post(() => SaveBenchScale(100));
        if (_scaleError is { } error) ui.TextWrapped(error);
        ui.Separator();
        ui.Text("Purchase Confirmations");
        ui.TextWrapped("Unchecked purchases spend materials immediately. Recycling permanently destroys the gem. Ascendant fusion always requires confirmation.");
        DrawGroup("Equipment",0,3);
        DrawGroup("Gem Forge",3,4);
        DrawGroup("Crucible",7,1);

        void DrawGroup(string name,int start,int length)
        {
            ui.Separator();
            ui.Text(name);
            for (int i=start;i<start+length;i++)
            {
                var option=PurchasePreferences.Options[i];
                bool enabled=_purchasePreferences.Optional(option.Action);
                if (ui.Checkbox(option.Label,ref enabled))
                    Client.Post(()=>SavePurchasePreferences(p=>p.With(option.Action,enabled)));
            }
        }

        var compact=new UiWidgetOptions {Compact=true};
        bool oneRow=r.Width>=kit.U(570)*kit.TextGrow;
        if (ui.ActionButton("Enable all",options:compact))
            Client.Post(()=>SavePurchasePreferences(p=>p with { Mask=255 }));
        if (oneRow) ui.SameLine();
        if (ui.ActionButton("Disable optional",options:compact))
            Client.Post(()=>SavePurchasePreferences(p=>p with { Mask=0 }));
        if (oneRow) ui.SameLine();
        if (ui.ActionButton("Restore defaults",options:compact))
            Client.Post(()=>SavePurchasePreferences(p=>p with { Mask=PurchasePreferences.Default.Mask }));
        ui.Separator();
    }
}
#pragma warning restore KILNX033
