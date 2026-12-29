using Kiln;

namespace EmbervaleReforged;

internal sealed partial class BenchDrawing
{
    // Draw the shackle as two concentric arches. Cover their lower edges with
    // the case so the opening remains round at the smallest projection.
    private void Padlock(BenchBox tile)
    {
        float x=tile.Right-24, y=tile.Y+3;
        const uint dark=0x12121cff;
        _canvas.Panel(new(x-2,y-2,25,29),dark,6);
        _canvas.Panel(new(x+3,y,15,21),0xd9b470ff,7.5f);
        _canvas.Panel(new(x+6,y+3,9,17),dark,4.5f);
        _canvas.Panel(new(x,y+10,21,15),0x94511dff,3);
        _canvas.Panel(new(x+1,y+10,19,13),Gold,2);
        Line(x+2,y+11,17,0xffefaeff);
        _canvas.Panel(new(x+7.5f,y+13,6,6),dark,3);
        _canvas.Panel(new(x+9,y+17,3,4),dark,1);
    }

    private void Empty(float col,float bottom)
    {
        var g=_state.EmptyGuide;
        float x=32,w=col-62;
        _canvas.Panel(new(x,338,w,242),Soft,6);
        Text(x+15,352,w-30,44,g.Title,23,Gold,true,1);
        Line(x+19,403,w-38);
        Text(x+24,411,w-48,85,g.Body,19);
        if (g.Button!=null)
            Button(new(x+20,506,w-40,54),new(BenchCommand.Context),g.Button,primary:true,font:21);
        var p=_state.View.Progress!;
        x=col+34;
        w=col-68;
        Text(x,151,w,48,p.Current.Title,29,Gold,true,1);
        float size=Math.Min(w*.81f,bottom-371);
        _canvas.Icon(new(x+(w-size)/2,203,size,size),p.Current.Icon);
        Line(x,bottom-149,w);
        Text(x,bottom-139,w,52,$"Tier {ForgeProgress.Numerals[p.Tier]}  ·  Gear Base Level Limit {(p.Enabled?p.Current.Cap:50)}",20,Ivory,true,1);
        Text(x,bottom-80,w,73,"Base level is the level before bonuses from unlocked enhancements.",19,Muted);

        x=2*col+28;
        w=col-61;
        if (_state.WorkshopPage)
        {
            float y=_state.GemPage ? 228 : 170;
            Text(x,y,w,52,_state.GemPage ? "Gem forging" : "Craftsman access",24,Gold,true);
            if (_state.GemPage && _state.View.Workshop is { } quote)
                Text(x,y+48,w,37,$"Gem caps · Station {quote.Progress.StationCap} / Flame {quote.Progress.FlameCap} / Effective {quote.Progress.Effective}",16,Gold);
            Text(x,y+94,w,132,_state.GemPage ? "Use an eligible weapon and a loose gem. Extract an existing gem before inserting another." :
                "Rescue the matching craftsman to unlock enhancement slots here.",20);
            if (_state.Message.Length>0) Text(x,bottom-151,w,136,_state.Message,19,Gold,true);
            return;
        }
        bool raise=_state.Action==ForgeAction.Rarity;
        Text(x,189,w,52,raise?"Rarity upgrades":"Level reforging",26,Ivory,true);
        Line(x,243,w);
        Text(x,252,w,97,raise?"Upgrading rarity adds a locked enhancement slot. Unlock the new slot in Enhance Equipment."
            :"Reforge a weapon with regional metal and Runes. Armor can gain rarity at this bench.",20);
        Text(x,364,w,44,"Where to find materials",21,Gold,true);
        Line(x,411,w);
        Text(x,424,w,103,_state.View.Storage.Length>0 ? _state.View.Storage :
            "The bench counts your backpack and connected Magic Chests.",19,Muted);
        if (_state.Message.Length>0) Text(x,bottom-166,w,140,_state.Message,21,Gold,true);
    }

    private void Requirement(float x,float y,float w,string label,string value,bool met)
    {
        Text(x,y,w*.22f,37,met?"Met":"Missing",16,met?Good:Bad,true);
        Text(x+w*.23f,y,w*.48f,37,label,18);
        Text(x+w*.72f,y,w*.28f,37,value,18,met?Good:Bad,true,2);
        Line(x,y+37,w);
    }

    private void StationDetails(float col,float bottom,ForgeProgress p,long now)
    {
        int tier=_state.SelectedTier;
        var selected=p.Tiers[tier-1];
        var view=_state.View;
        float x=col+32,w=col-64;
        Text(x,146,w,52,selected.Title,Math.Min(28,23/_port.Text),Gold,true,1);
        Text(x,199,w,36,$"Tier {ForgeProgress.Numerals[tier]}   ·   Gear Base Level Limit {selected.Cap}",20,Ivory,true,1);
        float size=Math.Min(w-22,bottom-452);
        _canvas.Icon(new(x+(w-size)/2,242,size,size),selected.Icon);
        Line(x,bottom-189,w);
        Text(x,bottom-186,w,43,$"Current station  ·  Tier {ForgeProgress.Numerals[p.Tier]}  ·  Gear base {p.Current.Cap}",19,Ivory,true);
        int limit=p.BaseLimit(view.Character,view.Flame);
        Text(x,bottom-141,w,43,limit>0 ? $"Your current gear base limit   {limit}" : "Waiting for your level",19,Gold,true);
        if (tier==11 && p.Fusion is { } bonuses)
        {
            Text(x,bottom-97,w,46,$"Enhance −{bonuses.Enhance}%   ·   Rarity −{bonuses.Rarity}%   ·   Reforge −{bonuses.Reforge}%",17,Gold,true,1);
            Text(x,bottom-51,w,44,$"Gem upgrades −{bonuses.Gem}%   ·   {(bonuses.Free?"Free insertion":"Standard insertion")}",17,Gold,true,1);
        }
        else if (_state.Returning && !_state.Reviewing)
            Button(new(x,bottom-67,w,57),new(BenchCommand.Return),"Back to equipment",font:21);
        else
            Text(x,bottom-95,w,90,p.Enabled ? $"With five enhancements, Tier {ForgeProgress.Numerals[tier]} can reach level {selected.Cap+5} if gear and character limits allow."
                : "Station tier restrictions are off. Your level and the item’s limits still apply.",18,Muted);

        x=2*col+28;
        w=col-61;

        if (tier==11 && p.Fusion is { } fusion)
        {
            FusionPanel(x,w,bottom,p,view,fusion,now);
            return;
        }
        bool earned=tier<=p.Tier;
        Text(x,164,w,45,_state.Reviewing?"Confirm station upgrade":earned?tier==p.Tier?"Current Crucible":"Tier already earned":"Requirements",25,Ivory,true);
        Line(x,211,w);
        Text(x,216,w,42,earned ? $"Tier {ForgeProgress.Numerals[tier]}  ·  Gear Base Level Limit {selected.Cap}" :
            $"Gear Base Level Limit   {p.Current.Cap}  to  {selected.Cap}",20,Gold,true);
        float y=260;
        if (!earned)
        {
            Requirement(x,y,w,"Previous tier",$"{ForgeProgress.Numerals[p.Tier]} / {ForgeProgress.Numerals[tier-1]}",tier==p.Tier+1);
            y+=40;
        }
        if (p.RequireFlame)
            Requirement(x,y,w,"Flame Strength",$"{view.Flame} / {selected.Flame}",view.Flame>=selected.Flame);
        else Text(x,y,w,37,"Flame requirement off",18,Muted);
        y+=43;
        if (earned)
        {
            Text(x,y+14,w,88,tier==p.Tiers.Length ? "Maximum Crucible tier reached." :
                $"Next station · {p.Tiers[tier].Title} {ForgeProgress.Numerals[tier+1]}",20,Muted);
            if (_state.Message.Length>0) Text(x,bottom-128,w,110,_state.Message,19,Gold,true);
            return;
        }
        string note=p.StationIssue.Length>0 ? p.StationIssue : _state.Resuming ? "Already paid. Confirm to finish installation." :
            tier>p.Tier+1 ? "Upgrade one tier at a time. Costs are for this step." :
            _state.Available ? "Upgrades this station in place for everyone." : "Strengthen your Flame at the altar.";
        Text(x,y,w,53,note,17,Muted);
        Payment(x,w,bottom,y+55,"station upgrade",now);
    }

    private void FusionPanel(float x,float w,float bottom,ForgeProgress p,ForgeView view,FusionOffer fusion,long now)
    {
        bool earned=p.Tier==11;
        string title=earned ? "Maximum tier achieved" : _state.Reviewing ? "Confirm permanent fusion" : "Ascendant fusion";
        Text(x,153,w,46,title,24,Gold,true);
        Line(x,203,w);
        if (earned)
        {
            Text(x,214,w,62,"Ascendant efficiency is active.",21,Good,true);
            Text(x,284,w,72,$"Equipment base cap 50   ·   Gem limit {view.Workshop?.Progress.Effective ?? 0}",19);
            Text(x,365,w,92,"Extraction is free. Recycling returns standard regional Essence.",19,Muted);
            Text(x,bottom-135,w,124,_state.Message,20,Gold,true);
            return;
        }
        Requirement(x,207,w,"Celestium X",ForgeProgress.Numerals[p.Tier],p.Tier==10);
        Requirement(x,245,w,"Flame Strength",$"{view.Flame} / 10",view.Flame>=10);
        Requirement(x,283,w,"Loraine Crim",fusion.Researcher==null ? "Waiting" : fusion.Researcher==true ? "Rescued" : "Rescue",fusion.Researcher==true);
        Requirement(x,321,w,"Placeable Gem Forge recipe",fusion.Recipe==null ? "Waiting" : fusion.Recipe==true ? "Known" : "Locked",fusion.Recipe==true);
        string note=_state.Resuming ? "Already paid. Complete the installation." :
            !fusion.Enabled ? "The host disabled fusion." :
            "Consumes one backpack Placeable Gem Forge. Chests with a spare forge are excluded.";
        Text(x,363,w,62,note,17,_state.Resuming ? Good : Bad,true);
        Payment(x,w,bottom,428,"Fusion",now);
    }

    private void Locked(float x,float w,float bottom,ForgeGear g,long now)
    {
        var view=_state.View;
        var p=view.Progress!;
        bool raise=_state.Action==ForgeAction.Rarity;
        bool legendary=raise && g.Rarity==ItemRarity.Legendary;
        bool capped=!raise && g.Base>0 && g.Level>=g.LevelCap && g.Group!=GearGroup.Armor;
        string? block=raise ? g.RarityBlock : g.LevelBlock;
        int target=g.Base+(raise?0:1);
        int tier=p.Required(target);
        bool permanent=legendary || !string.IsNullOrEmpty(block) ||
            (raise ? g.Costs.Length==0 : g.Group==GearGroup.Armor || g.NativeMax<=g.Base);
        string title=legendary ? "Maximum Rarity Reached" :
            !g.Service || !raise && !view.Bridge ? "Temporarily unavailable" :
            capped && !permanent ? "Current level limit reached" : raise?"Rarity requirements":"Reforge requirements";
        Text(x,163,w,43,title,24,Gold,true);
        Line(x,208,w);
        float y=217;
        void Row(string label,string value,uint color=Ivory)
        {
            Text(x,y,w*.67f,35,label,18,Muted);
            Text(x+w*.68f,y,w*.32f,35,value,19,color,true,2);
            Line(x,y+35,w);
            y+=37;
        }
        void Hint(string message,uint color)
        {
            if (message.Length==0) return;
            Text(x,y,w,56,message,18,color);
            y+=58;
        }
        if (legendary)
            Hint(g.Name.Length<=31 ? $"Your {g.Name} has reached the highest rarity." : "This item has reached the highest rarity.",Ivory);
        else if (permanent)
            Hint(!string.IsNullOrEmpty(block) ? block : raise ? g.UpgradeReason : g.ReforgeReason,Bad);
        if (!g.Service || !raise && !view.Bridge)
            Hint(!view.Bridge && !raise ? "Reforging needs the companion on the host and clients." : "The host’s upgrade service is unavailable.",Bad);
        if (permanent)
        {
            Row("Rarity",g.Rarity.ToString(),Tint(g.Rarity));
            Row("Enhancements",$"{g.Unlocked} / {g.Slots}");
            if (g.Base>0) Row("Base equipment level",g.Base.ToString());
            if (g.Level>0) Row("Current equipment level",g.Level.ToString());
            if (g.CanReforge)
            {
                Row("Maximum available level",g.LevelCap.ToString(),Gold);
                Hint("Additional levels are available through reforging.",Good);
            }
        }
        else if (tier>0)
        {
            Row("Required gear base level",target.ToString(),Gold);
            Requirement(x,y,w,"Character level",$"{view.Character} / {target}",view.Character>=target);
            y+=40;
            if (p.Enabled)
            {
                Requirement(x,y,w,"Crucible tier",$"{ForgeProgress.Numerals[p.Tier]} / {ForgeProgress.Numerals[tier]}",p.Tier>=tier);
                y+=40;
            }
            if (p.RequireFlame)
            {
                int need=p.FlameNeeded(target);
                Requirement(x,y,w,"Flame Strength",$"{view.Flame} / {need}",view.Flame>=need);
                y+=40;
            }
            if (g.NativeMax>0 && g.NativeMax<target)
                Hint($"This item’s base level limit is {g.NativeMax}.",Bad);
        }
        else Hint("This level falls outside the Crucible’s range.",Bad);
        if (g.Slots>g.Unlocked && y+58<bottom-(_state.Costs.Length>0 ? 265 : 142))
            Hint("Unlock remaining slots in Enhance Equipment.",Muted);
        Payment(x,w,bottom,y,raise?"upgrade":"reforge",now);
    }
}
