using System.Globalization;
using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private const string EditCruciblePermission = ModId + ".settings.edit";

    private sealed record CrucibleSettingsInput(string Button, Func<string,string?> Text, Func<string,bool?> Toggle);

    private IDisposable? _crucibleSettingsWindow;

    private void RegisterCrucibleSettingsWindow()
    {
        if (!ServerUi.Available)
            return;

        try
        {
            Permissions.Register(EditCruciblePermission, PermissionLevel.Admin, "Edit Embervale Reforged's server settings.");
            _crucibleSettingsWindow = ServerUi.Register(new ServerWindow
            {
                Id = "settings",
                Title = "Embervale Reforged",
                Visible = CanEditCrucible,
                Page = _ => CrucibleHome(),
                Submit = submit => ValueTask.FromResult(SubmitCrucibleSetting(submit)),
            });
            Log.Info("Embervale Reforged settings are available in Kiln > Server.");
        }
        catch (KilnUnavailableException error)
        {
            Log.Warn($"Crucible settings window unavailable. {error.Message}");
        }
    }

    private static bool CanEditCrucible(ServerUiViewer viewer) =>
        !viewer.Player.IsNone && (viewer.Hosted || Permissions.Has(viewer.Player, EditCruciblePermission));


    private ServerPage CrucibleHome() => HandleCrucibleSettings(new("crucible", _=>null, _=>null)).Page!;

    private ServerUiReply SubmitCrucibleSetting(ServerUiSubmit submit)
    {
        if (!CanEditCrucible(submit.Viewer)) return ServerUiReply.Refuse("Host or admin access is required.");
        RefreshCrucibleSettings();
        return HandleCrucibleSettings(new(submit.Button, submit.Text, submit.Toggle));
    }

    private string? SaveCrucibleValue(string path, object value) => _crucibleConfig.TrySet(path,value);

    private static readonly (string Field,string Label)[] CrucibleFields =
    [
        ("enabled","Require station tiers"), ("requireFlame","Require Flame Strength"),
        ("allowMagicChests","Use Magic Chests"), ("stationCost","Station materials"),
        ("rarityMetal","Rarity metal"),("rarityEssence","Archaic Essence"),
        ("reforgeMetal","Reforge metal"),("reforgeRunes","Reforge Runes"),
        ("gemForging","Enable Gem Forge"), ("gemMinimumTier","Minimum gem tier"),
        ("requireAlchemist","Require rescued Alchemist"), ("gemProgression","Limit gems by station"),
        ("allowFusion","Enable Ascendant fusion"), ("fusionBars","Fusion · Celestium Bars"),
        ("fusionEssence","Fusion · Archaic Essence VII"), ("fusionCores","Fusion · Shroud Cores"),
        ("enhanceDiscount","XI · Enhancement discount"), ("rarityDiscount","XI · Rarity discount"),
        ("reforgeDiscount","XI · Reforge discount"), ("gemDiscount","XI · Gem upgrade discount"),
        ("freeInsertion","XI · Free gem insertion")
    ];

    private static (int Min,int Max,string Label,string Unit) SettingBounds(string key)=>key switch
    {
        "gemMinimumTier"=>(2,10,"Tier",""),
        "fusionBars" or "fusionCores"=>(1,250,"Quantity",""),
        "fusionEssence"=>(1,500,"Quantity",""),
        "gemDiscount"=>(0,40,"Discount","%"),
        "enhanceDiscount" or "rarityDiscount" or "reforgeDiscount"=>(0,90,"Discount","%"),
        _=>(10,1000,"Cost","%")
    };

    private ServerUiReply HandleCrucibleSettings(CrucibleSettingsInput submit)
    {
        RefreshCrucibleSettings();
        object Value(int i) => _crucibleConfig.Get("crucible."+CrucibleFields[i].Field)!;
        string Token(int index) => Value(index) switch {
            decimal factor => ((int)(100*factor)).ToString(CultureInfo.InvariantCulture),
            int number => number.ToString(CultureInfo.InvariantCulture),
            bool flag => flag ? "On" : "Off",
            _ => throw new InvalidOperationException("Unsupported setting type.")
        };
        static int Section(int index)=>index<8 ? 0 : index<16 ? 1 : 2;
        string[] sections=["Equipment and materials","Gem Forge and fusion","Ascendant bonuses"];
        ServerPage Home(int page) => new([
            new ServerTextRow { Id="title", Text=sections[page], Style=ServerTextStyle.Heading },
            ..Enumerable.Range(0,CrucibleFields.Length).Where(n=>Section(n)==page).Select(n=>new ServerButtonRow {
                Id=$"crucible-{n}",Label=$"{CrucibleFields[n].Label} · {Token(n)}{(Value(n) is decimal || n is >=16 and <=19 ? "%" : "")}"}),
            ..Enumerable.Range(0,3).Where(n=>n!=page).Select(n=>new ServerButtonRow { Id=$"page-{n}",Label=sections[n] })
        ]);
        if(submit.Button=="crucible") return ServerUiReply.Done() with {Page=Home(0)};
        if(submit.Button is "page-0" or "page-1" or "page-2")
            return ServerUiReply.Done() with {Page=Home(submit.Button[^1]-'0')};
        string[] parts=submit.Button.Split('-');
        if(parts.Length is not (2 or 3) || !int.TryParse(parts[1],out int i) || i<0 || i>=CrucibleFields.Length)
            return ServerUiReply.Refuse("Unknown setting.");
        var field=CrucibleFields[i];
        bool percentage=Value(i) is decimal;
        bool numeric=Value(i) is int;
        string control=percentage ? "forge-cost" : numeric ? field.Field : "value";
        var bounds=SettingBounds(control);
        ServerPage Edit() => new([
            new ServerTextRow {Id="title",Text=field.Label,Style=ServerTextStyle.Heading},
            new ServerTextRow {Id="help",Text=i switch {
                0=>"Off lets equipment use all tier bands. Earned tiers are kept.",
                1=>"Applies to station upgrades and equipment. Each Flame level supports five base levels.",
                2=>"Use crafting storage in the same base when authorized.",
                8=>"Use the Crucible to work with gems in an authorized base.",
                9=>"Choose a minimum Crucible tier from II to X. Primitive stays locked.",
                10=>"Require the Alchemist before socketing, extraction, upgrading or recycling.",
                11=>"Off lifts station caps. Require Flame Strength controls the world cap.",
                12=>"Fusion always requires Flame 10, Loraine, the forge recipe and one carried forge.",
                13 or 14 or 15=>"Exact quantity for fusion. The ordinary station multiplier does not apply.",
                16 or 17 or 18=>"0 to 90 percent. Discounts apply once to each combined material total.",
                19=>"Choose 0, 10, 20, 25, 30 or 40 percent. Recycling keeps its normal yield.",
                20=>"Waive insertion costs at Tier XI. Extraction is already free.",
                _=>"100% uses the standard price. Costs round up per level or ingredient."
            }},
            percentage || numeric ? (ServerRow)new ServerFieldRow {Id=control,Label=$"{bounds.Label} ({bounds.Min}–{bounds.Max}{bounds.Unit})",Kind=ServerFieldKind.Number,Value=Token(i),MaxBytes=5}
                : new ServerToggleRow {Id=control,Label=field.Label,Value=(bool)Value(i)},
            new ServerButtonRow {Id=$"crucible-{i}-{Token(i)}",Label="Apply",Sends=[control]},
            new ServerButtonRow {Id=$"page-{Section(i)}",Label="Back to Crucible"}
        ]);
        if(parts.Length==2) return ServerUiReply.Done() with {Page=Edit()};
        if(parts[2]!=Token(i)) return ServerUiReply.Refuse("Setting changed. Review again.") with {Page=Edit()};
        object? value=numeric || percentage ? null : submit.Toggle(control);
        if (percentage || numeric)
        {
            if (!int.TryParse(submit.Text(control),out int n) || n<bounds.Min || n>bounds.Max)
                return ServerUiReply.Refuse("Enter a value within the indicated range.") with {Page=Edit()};
            value=percentage ? (object)(n/100m) : n;
        }
        string? error=value==null ? "Enter a valid value." : SaveCrucibleValue("crucible."+field.Field,value);
        return error==null ? ServerUiReply.Done("Saved.") with {Page=Home(Section(i))} : ServerUiReply.Refuse(error) with {Page=Edit()};
    }

}

