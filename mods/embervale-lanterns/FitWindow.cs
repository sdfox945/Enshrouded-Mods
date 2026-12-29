using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private OutfitBook _book=new();
    private string? _bookFile;
    private FitCard? _currentOutfit;
    private FitPatch? _sentPatch;
    private bool _sentMemoryEnabled;
    private IDisposable? _fitActions;
    private UiWindow? _fitWindow;
    private sealed record Draft(FitCard Card, Adjustment Value,bool Shared=false,bool Confirm=false);
    private Draft? _draft;
    private sealed record Preview(EntityId Player,ItemId Lamp,HipPose Pose);
    private Preview? _preview;
    private string _fitError="";

    private bool MemoryEnabled => _appearance?.Value.LanternPosition is {AutomaticFitting:true,RememberOutfits:true} && _bookFile!=null;
    private string FitStatus()
    {
        var prefs=LocalPreferences;
        string mode=FitMode();
        return prefs.HiddenTorso || prefs.HiddenLegs || prefs.VisibleMask!=0
            ? mode+" · Appearance override active" : mode;
    }

    private string FitMode()
    {
        if(_fitError.Length!=0) return _fitError;
        if(LocalPreferences.Manual) return "Manual · fixed belt position";
        if(_currentOutfit is not { } card) return "Equip a lantern to adjust your outfit.";
        if(!card.Known) return "Fallback · unknown outfit";
        return MemoryEnabled && _book.Read(card)!=null ? "Automatic with saved adjustment" : "Automatic";
    }

#pragma warning disable KILNX033 // Stock Kiln Settings action row since API 0.2.35
    private void RegisterFitting()
    {
        try
        {
            string path=Path.Combine(Context.DataDirectory,"outfit-adjustments-v1.json");
            _book=OutfitBook.Load(path);
            _bookFile=path;
        }
        catch(Exception e)
        {
            _fitError="Outfit memory unavailable. Existing file preserved.";
            Log.Warn($"Outfit settings unavailable: {e.Message}");
        }
        if(!Ui.Available) return;
        _fitWindow=Ui.Window("Embervale Lanterns",DrawControls,new UiWindowOptions
            {StartOpen=false,Width=480,AutoResize=true,Backdrop=false,ClassicLook=false});
        _fitActions=Ui.AddSettingsActions(ModId,new UiSettingsActions {
            Caption="Quick controls",Status=FitStatus,
            Description="Close Settings to see your controls. Open directly with Shift+L by default.",
            Buttons=[new("Adjust outfit",()=>Client.Post(OpenFit)),new("Quick settings",()=>Client.Post(()=>OpenControls(1)))]
        });
        _positionKey=KeyBindings.Register(ModId+".fit","Shift+L",()=> {
            _lanternGesture.Cancel();
            if(Client.InGame && !Ui.MenuOpen && Ui.Screens.Current.Kind==ScreenKind.InGame) OpenFit();
        },"Adjust lantern position");
    }
#pragma warning restore KILNX033

    private void ReceiveFit(FitCard card)
    {
        if(!Client.InGame || card.Owner!=Client.LocalPlayer) return;
        if(_currentOutfit!=card)
        {
            CancelFit();
            if(_currentOutfit?.Character!=card.Character) _lastPreferencesSent=null;
        }
        _currentOutfit=card;
        _sentPatch=null;
    }

    private void CancelFit()
    {
        Volatile.Write(ref _preview,null);
        _draft=null;
        _editorSurface=null;
        _snapshot=null;
        _panelSettings=null;
        _fitWindow?.Hide();
    }

    private void ResetFitClient()
    {
        CancelFit();
        _currentOutfit=null;
        _sentPatch=null;
    }

    private void SyncFit(DisplayEntry[] entries)
    {
        if(_currentOutfit is not { } card) return;
        var player=Client.LocalPlayer;
        var entry=Array.Find(entries,e=>e.Player==player);
        if(card.Owner!=player || card.Lamp!=entry.Item.Value)
        {
            ResetFitClient();
            return;
        }
        if(_draft!=null && (_fitWindow?.Open!=true || entry.Ground.HasValue || !MemoryEnabled))
            CancelFit();
        if(_sentPatch.HasValue && MemoryEnabled==_sentMemoryEnabled) return;
        var saved=MemoryEnabled ? _book.Read(card) : null;
        var request=new FitPatch(card.Character,card.Look,card.Lamp,saved!=null,saved??default);
        _sentMemoryEnabled=MemoryEnabled;
        if(request==_sentPatch) return;
        if(Client.IsHosting)
        {
            var world=Client.ServerWorldSession;
            Context.Scheduler.Post(()=> {
                if(world==Client.ServerWorldSession) AcceptFit(player,request);
            });
        }
        else if(_channel?.SendToServer(request)!=true) return;
        _sentPatch=request;
    }

    private void OpenFit()
    {
        if(_currentOutfit is not { } card || !MemoryEnabled)
        {
            OpenControls(0);
            return;
        }
        if(!Array.Exists(Volatile.Read(ref _clientEntries),e=>e.Player==card.Owner && e.Item.Value==card.Lamp && !e.Ground.HasValue))
        {
            OpenControls(0);
            return;
        }
        OpenControls(0);
        _editorSurface=new FitSurface(card.Gear,card.Profile);
        _draft=new(card,_book.Read(card)??LocalPreferences.DefaultAdjustment);
    }

    private void CommitFit(Draft edit,bool forget=false,bool clear=false)
    {
        if(_currentOutfit!=edit.Card || !MemoryEnabled || _bookFile==null || _draft?.Card!=edit.Card ||
           !Array.Exists(Volatile.Read(ref _clientEntries),e=>e.Player==edit.Card.Owner &&
                e.Item.Value==edit.Card.Lamp && !e.Ground.HasValue)) return;
        var next=new OutfitBook {Entries=new(_book.Entries)};
        if(forget || clear) next.Forget(edit.Card,clear);
        else next.Store(edit.Card,edit.Value,edit.Shared);
        try
        {
            next.Save(_bookFile);
            _book=next;
            _fitError="";
            _sentPatch=null;
            CancelFit();
        }
        catch(Exception e)
        {
            _fitError="Could not save the adjustment. Your previous fit is intact.";
            Log.Warn($"Outfit write failed: {e.Message}");
        }
    }

    private void DrawFit(UiDraw ui)
    {
        if(_draft is not { } edit || edit.Card!=_currentOutfit || !MemoryEnabled) return;
        ui.TextWrapped(FitStatus());
        if(ui.Button("Position defaults")) { OpenControls(0); return; }
        ui.TextDisabled("Preview only. Apply to share your position.");
        if(edit.Confirm)
        {
            ui.TextWrapped("Forget every outfit adjustment for this character?");
            if(ui.Button("Keep adjustments")) _draft=edit with {Confirm=false};
            if(ui.Button("Confirm clear")) CommitFit(edit,clear:true);
            return;
        }
        var (x,y,z,roll)=edit.Value;
        ui.Slider("Outward (cm)",ref x,-10,8);
        ui.Slider("Height (cm)",ref y,-10,10);
        ui.Slider("Forward (cm)",ref z,-8,8);
        ui.Slider("Rotation (degrees)",ref roll,-15,15);
        bool shared=edit.Shared;
        ui.Checkbox("Share across lanterns for this outfit",ref shared);
        var tune=new Adjustment(x,y,z,roll).Safe;
        if(ui.Button("Reset to automatic")) tune=default;
        var next=edit with {Value=tune,Shared=shared};
        if(next!=edit) _draft=next;
        var preview=Volatile.Read(ref _preview);
        if(_editorSurface==null) return;
        if(_lastTune!=tune || preview==null)
        {
            _lastTune=tune;
            _editPose=_editorSurface.Solve(TierIndex(new ItemId(edit.Card.Lamp)),tune).Pose;
        }
        var pose=_editPose;
        if(preview==null || preview.Pose!=pose)
            Volatile.Write(ref _preview,new Preview(edit.Card.Owner,new ItemId(edit.Card.Lamp),pose));
        if(ui.Button("Apply")) { CommitFit(next); return; }
        ui.SameLine();
        if(ui.Button("Cancel")) { CancelFit(); return; }
        if(ui.Button("Forget this outfit")) { CommitFit(next,forget:true); return; }
        if(ui.Button("Clear this character's outfits...")) _draft=next with {Confirm=true};
    }
}
