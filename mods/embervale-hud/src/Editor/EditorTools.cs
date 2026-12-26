using Kiln;
using System.Numerics;

namespace EmbervaleHud;

internal sealed partial class PanelEditor
{
    private int _pageStart;
    private bool _groupStyle,_picking;
    private PanelGroup? _priorGroup;
    private ulong _members;
    private string? _tip;
    private string _status="";
    private EditState? _shown;

    private void Status()
    {
        if(_shown==_draft)return;
        _shown=_draft;
        string current=_applied?.Active??"Custom layout";
        string draft=_draft.Book.Active??"Custom layout";
        _status=_repair?"Geometry differs • Apply to sync":!_dirty?"Saved  /  "+current:
            draft==current?"Unsaved  /  "+draft:"Preview  /  "+draft+"   •   Saved  /  "+current;
    }

    private void Hint(string label)
    {
        _tip=label switch
        {
            "Advanced"=>"Switch to the simpler controls",
            "Simple"=>"Show precise positions and colors",
            "L"=>"Dock inspector on the left",
            "R"=>"Dock inspector on the right",
            "Hide"=>"Press F or Show tools to return",
            "Apply" or "Apply changes"=>"Save library and current layout",
            "Cancel"=>"Discard all layout and profile edits",
            "Export draft"=>"Write a copy to Exchange now",
            "Import copy"=>"Open a shared layout as a new draft",
            "Group selected"=>"Choose at least two independent panels",
            "Recover selected"=>"Show, unlock, detach and center",
            "Reset selected"=>"Detach and reset this element only",
            "Distribute"=>"Equal gaps inside the current span",
            "All panels"=>"Local and group overrides take priority",
            "Selected panel"=>"Override group and global styling",
            "Group style"=>"Override global styling for this group",
            "Inherit global theme"=>"Remove the style override",
            "Inherit group style"=>"Remove the panel override",
            "Trial off" or "Trial on"=>"Live readings for this session only",
            "Save as new"=>"Copy the preview into a new profile",
            "Create new"=>"Start a new profile from Classic",
            "Rename"=>"Enter the new name and choose Done",
            "Visible" or "Hidden"=>"Panel visibility inside its group",
            "Game + grid"=>"The pause menu may remain visible",
            _=>_tip
        };
    }

    private void GridStyle()
    {
        Section("GRID STYLE","Every fifth line is major");
        int preset=Triple("Subtle","Standard","High contrast",-1);
        _prefs=preset switch
        {
            0=>_prefs with {GridAlpha=44,Weight=1,Outline=false,Fine=0x8ba8b0,Major=0xd2e1e8,Center=0xf3bc81,Snap=0x5dffdd},
            1=>_prefs with {GridAlpha=72,Weight=1,Outline=true,Fine=0xa0c7cf,Major=0xe8f5ef,Center=0xfac574,Snap=0x5dffdd},
            2=>_prefs with {GridAlpha=100,Weight=2,Outline=true,Fine=0xffffff,Major=0xffe976,Center=0xff9147,Snap=0x00ffe2},
            _=>_prefs
        };
        Number(Field.Weight,"Stroke weight",_prefs.Weight,1,5);
        if(Switch("Contrasting outlines",_prefs.Outline))_prefs=_prefs with {Outline=!_prefs.Outline};
        Swatch(Field.Fine,"Fine lines",_prefs.Fine);
        Swatch(Field.Major,"Major lines",_prefs.Major);
        Swatch(Field.Center,"Centerlines",_prefs.Center);
        Swatch(Field.Snap,"Active guides",_prefs.Snap);
    }
    private void PickMembers(PanelGroup? group)
    {
        _priorGroup=group;
        _picking=true;
        _scroll=0;
        _members=group?.Members??(Design.For(_selected)==null?1UL<<_selected:0);
    }

    private void Membership()
    {
        Section(_priorGroup?.Name??"NEW GROUP","Select 2 or more");
        for(int i=0;i<Element.Count;i++)
        {
            if(!Row())continue;
            var owner=Design.For(i);
            bool available=owner==null||owner==_priorGroup;
            ulong bit=1UL<<i;
            if(Button(18,_y,265,Item(i).Title,(_members&bit)!=0,enabled:available))_members^=bit;
            _p.Fit(290,_y+8,available?((_members&bit)!=0?"Selected":"Available"):owner!.Name,15,Soft,122,true);
        }
        if(Row())
        {
            if(Button(18,_y,130,"Back")){_picking=false;_scroll=0;}
            if(Button(156,_y,258,_priorGroup==null?"Name group":"Update members",enabled:BitOperations.PopCount(_members)>=2))
            {
                if(_priorGroup==null)Ask(Field.GroupName,"Name the new group","");
                else JoinSelection(_priorGroup.Name);
            }
        }
    }
    private void JoinSelection(string name)
    {
        if(!Library.NameOK(name)||(_priorGroup!=null&&Design.For(_priorGroup.First)!=_priorGroup))throw new InvalidDataException();
        var group=(_priorGroup??PanelGroup.New) with {Members=_members,Name=name};
        int reference=group.Has(_selected)?_selected:group.First;
        var updated=_board.Join(Design,_priorGroup,group,reference);
        if(updated.For(reference)!=group)throw new InvalidDataException("Use a unique group name.");
        Change(updated);
        _selected=reference;
        _pageStart=reference/2*2;
        _picking=false;
        _priorGroup=null;
        _scroll=0;
    }
    private void GroupTools(Layout d,PanelGroup? g)
    {
        if(Row())
        {
            if(Button(18,_y,194,"Group selected"))PickMembers(null);
            if(Button(218,_y,196,"Edit members",enabled:g!=null))PickMembers(g);
        }
        if(g!=null)
        {
            if(Row())
            {
                if(Button(18,_y,194,"Rename group"))
                {
                    _priorGroup=g;_members=g.Members;
                    Ask(Field.GroupName,"Rename "+g.Name,"");
                }
                if(Button(218,_y,196,"Group style"))
                {
                    Tab(Page.Theme);_perPanel=false;_groupStyle=true;
                }
            }
            int scaled=Triple("Smaller","Larger","Distribute",-1,_enabled);
            if(scaled>=0)
            {
                if(scaled==2&&g.Direction==Arrangement.Free){Notify("Choose a row or column first");return;}
                var next=scaled==2?_board.Arrange(d,g,true):_board.ScaleGroup(d,g,scaled==0?1/1.1f:1.1f);
                if(next==d)Notify(scaled==2?"Already equally spaced":"At size or screen limit");
                else Change(next);
            }
        }
        Section("GROUPS","Select to edit");
        for(int n=0;n<d.GroupCount;n++)
        {
            var item=d.Get(n);
            if(Row()&&Button(18,_y,396,item.Name,item==g))
            {
                _selected=item.First;
                _pageStart=_selected/2*2;
                _scroll=0;
            }
        }
    }
}
