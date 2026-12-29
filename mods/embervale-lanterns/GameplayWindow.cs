using System.Globalization;
using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    // The menu selects one allow-listed setting per Apply. No client-supplied
    // config paths and no intermediate writes while scrolling or typing.
    private sealed class GameplayWindow(EmbervaleLanternsMod mod,ModConfig<LanternGameplay> config)
    {
        private sealed record Option(string Group,string Key,string Label,int Min=0,int Max=0,int Step=1)
        {
            // IDs cross Kiln's wire validator. Config paths retain their original casing.
            public string Slug { get; } = Key.ToLowerInvariant();
            public string Edit => "edit-" + Slug;
            public string ApplyPrefix => "apply-" + Slug + "-";
            public string Apply(object old) => ApplyPrefix + Convert.ToString(old,CultureInfo.InvariantCulture)!.ToLowerInvariant();
        }
        private static readonly Option[] Options =
        [
            new("recall", "bonuses", "Gameplay bonuses"),
            new("recall", "autoRecall", "Automatic recall"),
            new("recall", "recallMetres", "Recall distance (m)", 10, 200, 1),
            new("recall", "recallNotification", "Recall notification"),
            new("abilities", "passives", "Owner bonuses (equipped or deployed)"),
            new("abilities", "orbs", "Restoration orbs"),
            new("abilities", "sharedOrbs", "Allow nearby collectors"),
            new("abilities", "orbLifetime", "Orb lifetime (s)", 5, 300, 1),
            new("warmth", "warmth", "Deployed frost resistance"),
            new("warmth", "sharedWarmth", "Share warmth"),
            new("warmth", "stackWarmth", "Add overlapping warmth up to 10"),
            new("scrap", "scrapFrost", "Frost resistance (points)", 0, 10, 1),
            new("scrap", "scrapRadius", "Warmth radius (m)", 1, 20, 1),
            new("copper", "copperFrost", "Frost resistance (points)", 0, 10, 1),
            new("copper", "copperRadius", "Warmth radius (m)", 1, 20, 1),
            new("globe", "globeFrost", "Frost resistance (points)", 0, 10, 1),
            new("globe", "globeRadius", "Warmth radius (m)", 1, 20, 1),
            new("camp", "campStamina", "Stamina regeneration (points)", 0, 10, 1),
            new("camp", "campOrb", "Orb type"),
            new("camp", "campPercent", "Restore (% of maximum)", 1, 100, 1),
            new("camp", "campInterval", "Generation interval (s)", 5, 300, 1),
            new("camp", "campFrost", "Frost resistance (points)", 0, 10, 1),
            new("camp", "campRadius", "Warmth radius (m)", 1, 20, 1),
            new("shroud", "shroudSeconds", "Maximum Shroud time (s)", 0, 90, 15),
            new("shroud", "shroudOrb", "Orb type"),
            new("shroud", "shroudFrost", "Frost resistance (points)", 0, 10, 1),
            new("shroud", "shroudRadius", "Warmth radius (m)", 1, 20, 1),
            new("guardian", "guardianResistance", "Physical resistance (%)", 0, 5, 1),
            new("guardian", "guardianOrb", "Orb type"),
            new("guardian", "guardianPercent", "Restore (% of maximum)", 1, 100, 1),
            new("guardian", "guardianInterval", "Generation interval (s)", 5, 300, 1),
            new("guardian", "guardianFrost", "Frost resistance (points)", 0, 10, 1),
            new("guardian", "guardianRadius", "Warmth radius (m)", 1, 20, 1),
            new("wayfarer", "wayfarerSavings", "Sprint stamina saved (%)", 0, 25, 5),
            new("wayfarer", "wayfarerOrb", "Orb type"),
            new("wayfarer", "wayfarerPercent", "Restore (% of maximum)", 1, 100, 1),
            new("wayfarer", "wayfarerInterval", "Generation interval (s)", 5, 300, 1),
            new("wayfarer", "wayfarerFrost", "Frost resistance (points)", 0, 10, 1),
            new("wayfarer", "wayfarerRadius", "Warmth radius (m)", 1, 20, 1),
            new("arcanist", "arcanistMana", "Mana regeneration (points)", 0, 3, 1),
            new("arcanist", "arcanistOrb", "Orb type"),
            new("arcanist", "arcanistPercent", "Restore (% of maximum)", 1, 100, 1),
            new("arcanist", "arcanistInterval", "Generation interval (s)", 5, 300, 1),
            new("arcanist", "arcanistFrost", "Frost resistance (points)", 0, 10, 1),
            new("arcanist", "arcanistRadius", "Warmth radius (m)", 1, 20, 1),
        ];
        private static readonly string[] Pages = ["recall","abilities","warmth","scrap","copper","globe","camp","shroud","guardian","wayfarer","arcanist"];
        private static string Label(string group) => group switch
        {
            "recall"=>"Master switch and recall", "abilities"=>"Passives and orbs",
            "warmth"=>"Shared warmth", _=>Tiers[Array.IndexOf(Pages,group)-3].Name
        };

        internal ServerWindow Window => new()
        {
            Id="gameplay", Title="Embervale Lanterns · Gameplay", Visible=LightingWindow.CanEdit,
            Page=_=>Page(null),
            Submit=s=>ValueTask.FromResult(Submit(s.Viewer,s.Button,s.Text))
        };
        private static ServerButtonRow Button(string id,string label) => new(){ Id=id, Label=label };
        private static ServerTextRow Text(string id,string label)=>new(){Id=id,Text=label};

        private ServerPage Page(string? group)
        {
            List<ServerRow> rows=[];
            if(group is null)
            {
                rows.Add(Text("status",$"{(mod._sheet is null?"Backpack":"Character")} slot. {mod._buffReason}. {mod._buffFault}"));
                if (mod._paused.Count>0) rows.Add(Text("paused",$"{mod._paused.Count} player effects suspended until rejoin. See server log."));
                rows.Add(Text("orb-state","Orb resources ready: "+mod.OrbSummary()));
                if (mod._queryWarning) rows.Add(Text("warning","Terrain or collection checks failed. Orbs suspended for this world."));
                else if (config.Value.Orbs && config.Value.Bonuses && (mod._serverFeatures & (OrbHealth|OrbStamina|OrbMana|OrbShroudTime))==0)
                    rows.Add(Text("warning","Waiting for resource reads, ground and voxel queries. See server log."));
                foreach(string p in Pages)
                    rows.Add(Button("page-"+p,Label(p)));
            }
            else
            {
                rows.Add(Text("section",Label(group)));
                int index=Array.IndexOf(Pages,group)-3;
                if(index>=0) rows.Add(Text("summary",DescribeRules(index,config.Value,mod._serverFeatures)));
                if(group=="recall") rows.Add(Text("tip","Turning bonuses off keeps lighting, visuals and recall. Players can opt out of distance recall in their client settings."));
                if(group=="abilities") rows.Add(Text("tip","Deployed orbs work with the light on or off. Distance recall leaves an existing orb for 30 seconds."));
                if(group=="warmth") rows.Add(Text("tip","Strongest source wins by default. Stacking adds up to 10 points. Frost resistance does not refill body heat."));
                foreach(var f in Options.Where(f=>f.Group==group))
                    rows.Add(Button(f.Edit,$"{f.Label} · {DisplayValue(f,config.Get(f.Key)!)}"));
                rows.Add(Button("home","Back to gameplay"));
            }
            return new(rows);
        }

        private static string[] OrbChoices(Option option) => option.Key == "shroudOrb"
            ? [nameof(Restoration.None), nameof(Restoration.ShroudTime)]
            : [nameof(Restoration.None), nameof(Restoration.Vitality), nameof(Restoration.Endurance), nameof(Restoration.Arcane)];

        private object DisplayValue(Option option,object value) =>
            value is Restoration orb
                ? option.Key == "shroudOrb" ? config.Value.ShroudOrbKind : LanternGameplay.StandardOrb(orb)
                : value;

        private ServerPage Editor(Option f,object value)
        {
            ServerRow row;
            if(value is int)
                row=new ServerFieldRow {Id="value", Label=f.Label, Kind=ServerFieldKind.Number,
                    Value=value.ToString()!, Hint=$"{f.Min}–{f.Max}, step {f.Step}",MaxBytes=5 };
            else
                row=new ServerChoiceRow {Id="value", Label=f.Label, Value=DisplayValue(f,value).ToString()!,
                    Options=(value is bool ? new[]{"True","False"} : OrbChoices(f))
                        .Select(x=>new ServerChoice(x,x=="True"?"On":x=="False"?"Off":x)).ToArray()};
            return new ServerPage([
                Text("title",Label(f.Group)),row,
                Text("note",value is int ? $"Enter {f.Min}–{f.Max} in steps of {f.Step}. Changes apply to all players." : "Changes apply to all players."),
                new ServerButtonRow {Id=f.Apply(value),Label="Apply",Sends=["value"]},
                Button("page-"+f.Group,"Cancel")
            ]);
        }

        internal ServerUiReply Submit(ServerUiViewer viewer,string button,Func<string,string?> read)
        {
            if(!LightingWindow.CanEdit(viewer)) return ServerUiReply.Refuse("Host or administrator required.");
            ServerUiReply Open(ServerPage page)=>ServerUiReply.Done() with {Page=page};
            if(button=="home") return Open(Page(null));
            foreach(string p in Pages) if(button=="page-"+p) return Open(Page(p));
            foreach(var f in Options)
            {
                bool select=button==f.Edit;
                if(!select && !button.StartsWith(f.ApplyPrefix,StringComparison.Ordinal)) continue;
                object old=config.Get(f.Key)!;
                if(select) return Open(Editor(f,old));
                if(button!=f.Apply(old)) return ServerUiReply.Refuse("Setting changed. Reopen this page.");
                string raw=read("value")?.Trim()??"";
                object value;
                if(old is int && int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out int n)
                    && n>=f.Min && n<=f.Max && (n-f.Min)%f.Step==0) value=n;
                else if(old is bool && bool.TryParse(raw,out bool b) && raw==b.ToString()) value=b;
                else if(old is Restoration && OrbChoices(f).Contains(raw) && Enum.TryParse<Restoration>(raw,out var choice)) value=choice;
                else return ServerUiReply.Refuse("Choose a listed option or a value in the displayed range.") with {Page=Editor(f,old)};
                if(!Equals(old,value) && !config.TrySet(f.Key,value,out var error)) return ServerUiReply.Refuse(error);
                if(!string.IsNullOrEmpty(config.LastWriteError))
                    return ServerUiReply.Refuse("The server could not save this setting. Check its log.");
                return ServerUiReply.Done("Gameplay setting saved.") with {Page=Page(f.Group)};
            }
            return ServerUiReply.Refuse("Unknown gameplay setting.");
        }
    }

    private string OrbSummary()
    {
        var types=OrbTypes.Append(Restoration.ShroudTime).Where(k=>(_serverFeatures & ResourceBit(k))!=0).ToArray();
        return types.Length==0?"off or unavailable":string.Join(", ",types);
    }

    private static string DescribeRules(int index,LanternGameplay cfg,uint flags)
    {
        if(!cfg.Bonuses) return "Gameplay bonuses off. Warmth Aura off.";
        var r=cfg.For(index);
        string restriction=cfg.SharedWarmth ? "" : " (owner only)";
        string heat=!cfg.Warmth || r.Frost==0 ? "Warmth Aura off" :
            !WarmthEnabled(cfg,r,flags) ? "Warmth Aura unavailable" :
            $"Warmth Aura · Placed and lit · +{r.Frost} frost resistance within {r.Radius} m{restriction}. Cold protection only";
        if(index<3) return heat+".";
        var passive=!cfg.Passives || r.Passive==0 ? "Owner bonus off" :
            (flags & (1u<<index))==0 ? "Owner bonus unavailable" : "Equipped or deployed, even unlit · owner "+(index switch
            {
                3=>$"+{r.Passive} stamina regeneration", 4=>$"+{r.Passive} s maximum Shroud time",
                5=>$"+{r.Passive}% physical resistance", 6=>$"−{r.Passive}% sprint stamina cost",
                _=>$"+{r.Passive} mana regeneration"
            });
        string resource=r.Orb switch { Restoration.Vitality=>"health",Restoration.Arcane=>"mana",_=>"stamina" };
        var orb=!cfg.Orbs || r.Orb==Restoration.None ? "Orbs off" :
            (flags & ResourceBit(r.Orb))==0 ? "Orb unavailable" :
            r.Orb == Restoration.ShroudTime ?
                $"Deployed, lit or unlit · Shroud Time orb every {r.Interval} s. Restores up to {LanternGameplay.ShroudOrbSeconds} s in normal Shroud" :
                $"Deployed, lit or unlit · {r.Orb} orb restores up to {r.Percent}% {resource} every {r.Interval} s";
        return $"{passive}.\n{heat}.\n{orb}.";
    }

    private static string Controls(string key,string recall) =>
        (string.IsNullOrEmpty(key) ? "Bind the lantern key in Kiln." : $"Tap {key} for light. Hold {key} to place or recall.")+"\n"+recall;

    private string LanternBinding()
    {
        if(_lanternKey==null) return "";
        var keyboard=_lanternKey.KeyboardKey;
        var pad=_lanternKey.PadKey;
        if(keyboard.IsNone) return pad.IsNone ? "" : pad.ToString();
        return pad.IsNone ? keyboard.ToString() : $"{keyboard} / {pad}";
    }

    internal static string RecallText(int index,LanternGameplay cfg,bool leave)
    {
        bool auto=cfg.AutoRecall && !leave;
        bool orb=index>=3 && cfg.Bonuses && cfg.Orbs && cfg.For(index).Orb!=Restoration.None;
        if(!auto) return orb ? "Manual recall removes the orb." : "Manual recall.";
        return $"Auto recall beyond {cfg.RecallMetres} m." +
            (orb ? " Existing orb stays 30 s. Manual recall removes it." : "");
    }

    private readonly List<IDisposable> _tips=[];
    private void AddDescriptions()
    {
        if (!Ui.Available) return;
        foreach(var tier in Tiers)
        {
            int index=Array.IndexOf(Tiers,tier);
            try
            {
                _tips.Add(Ui.Tooltip.AddLines(tier.Item,(in UiValueContext context,in UiItemView view)=>
                {
                    var cfg=_gameplay!.Value;
                    var snapshot=Volatile.Read(ref _clientField);
                    var entries=Volatile.Read(ref _clientEntries);
                    var entry=Array.Find(entries,x=>x.Player==Client.LocalPlayer && x.Item==tier.Item);
                    var state=entry.Player.IsNone ? "" : $" · {(entry.Ground.HasValue?"Placed":"Equipped")} {(entry.Lit?"lit":"unlit")}";
                    string recall=RecallText(index,cfg,LocalPreferences.LeaveDeployed);
                    var light=_lighting?.Value.ForLantern(tier.GlowName)??LightTuning.Default;
                    var key=LanternBinding();
                    return UiTooltipLines.With(
                        new TooltipLine($"Tier {tier.Rank}{state} · {LightingWindow.Detail(index,light)}",TooltipColor.Default),
                        new TooltipLine(DescribeRules(index,cfg,snapshot.ForPlayer(Client.LocalPlayer))),
                        new TooltipLine(Controls(key,recall),TooltipColor.Default));
                }));
            }
            catch(Exception ex) { Log.Warn($"Lantern details unavailable: {ex.Message}"); break; }
        }
    }
}
