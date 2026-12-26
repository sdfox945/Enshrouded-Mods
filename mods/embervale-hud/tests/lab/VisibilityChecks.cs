using Kiln;
using Kiln.Testing;
namespace EmbervaleHud;

public static class VisibilityChecks
{
    private static void Check(bool ok,string label)
    {
        if(!ok)throw new InvalidOperationException(label);
    }
    [KilnTest]
    public static void VisibilityPolicy()
    {
        var regular=new PlayContext(false,false,false,false,false,false,false,false);
        var fight=regular with {Fighting=true};
        var unknown=regular with {Fighting=null};
        foreach(var slot in Enum.GetValues<Slot>())
        {
            Check(!fight.Permit(ShowMode.Never,slot),"Never leaked");
            Check(regular.Permit(ShowMode.Always,slot),"Always not allowed");
            Check(!regular.Permit(ShowMode.Demand,slot)&&(regular with {Holding=true}).Permit(ShowMode.Demand,slot),"On demand");
            Check(!regular.Permit(ShowMode.Combat,slot)&&fight.Permit(ShowMode.Combat,slot),"Combat state");
            Check(!fight.Permit(ShowMode.Explore,slot)&&regular.Permit(ShowMode.Explore,slot)&&
                !unknown.Permit(ShowMode.Explore,slot),"Exploration state");
        }
        Check((regular with {Glide=true}).Permit(ShowMode.Context,Slot.Gliding),"Gliding");
        Check((regular with {Mining=true}).Permit(ShowMode.Context,Slot.Held),"Mining");
        Check((regular with {Rest=true}).Permit(ShowMode.Context,Slot.Character),"Resting");
        Check(!(regular with {Build=true}).Permit(ShowMode.Context,Slot.Crop),"Building");
        Check((regular with {Fog=true}).Permit(ShowMode.Context,Slot.Shroud),"Shroud");
        var d=Presets.All[0].Design;
        var off=d.Set(0,d[0] with {Show=ShowMode.Never}).Set(1,d[1] with {Show=ShowMode.Never});
        Check(Demand.Visible(off)==0,"Never frees all demand");
        var on=d.Set(0,d[0] with {Show=ShowMode.Combat}).Set(1,d[1] with {Show=ShowMode.Demand});
        Check(PlayerFeed.Filter(on,3,3,regular)==0&&PlayerFeed.Filter(on,3,3,fight)==1,"Filtering removes independent demand");
        string[] legacy=["Classic","Embervale","Minimalist","Adventurer","Combat","Multiplayer","Detailed"];
        Check(Presets.All.Take(7).Select(p=>p.Name).SequenceEqual(legacy),"All seven legacy presets retained in order");
        Check(Presets.All.Length==10&&Presets.All.Skip(7).Select(p=>p.Name).SequenceEqual(new[]{"Embervale • HUD","Embervale • Minimal","Embervale • RPG"})&&Presets.All.All(p=>p.Design.Valid()&&!p.Design.Live),"Preset integrity and opt-in");
        Check(Enum.GetValues<Slot>().Length==Element.Count&&Element.Count<64,"Mask and registry aligned");
    }
}
