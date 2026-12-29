using Kiln;
using Kiln.Testing;
using Assert=Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    [KilnTest]
    public void HipProfilesCoverEveryCombination()
    {
        Assert.Equal(324,HipCatalog.Lookup.Count);
        Assert.Equal(323,HipCatalog.Looks.Count);
        var identities=HipCatalog.Lookup.Keys.ToArray();
        for(int j=0;j<identities.Length;j++)
        {
            var outfit=new Outfit(identities[j],identities[^(j+1)]);
            for(int lamp=0;lamp<8;lamp++)
            {
                var p=outfit.Fit(lamp);
                if(p.X is < -120 or > 200 || p.Y is < -20 or > 30 || p.Z is < -20 or > 90)
                    throw new Exception("Unexpected fitting transform.");
            }
        }
        Assert.False(new Outfit(1234,45678).Known);
        Assert.True(new Outfit(1234,45678).Fit(0).X>=0);
    }

    [KilnTest]
    public void OutfitIsolationAndRollback()
    {
        var a=new FitCard(new EntityId(1),100,200,300,default,true);
        var b=a with { Character=101 };
        var c=a with { Lamp=301 };
        var other=a with { Look=201 };
        var book=new OutfitBook();
        var small=new Adjustment(-2,1,-4,8);
        var large=new Adjustment(4,2,2,-5);
        book.Store(a,small,true);
        book.Store(c,large,false);
        Assert.True(book.Read(a)==small && book.Read(c)==large && book.Read(b)==null && book.Read(other)==null);
        book.Store(b,large,true);
        book.Store(other,small,false);
        for(int i=0;i<100;i++)
        {
            Assert.True(book.Read(i%2==0?a:c)==(i%2==0?small:large));
            Assert.True(book.Read(a with {Owner=new EntityId(4)})==small);
        }
        var copy=System.Text.Json.JsonSerializer.Deserialize<OutfitBook>(System.Text.Json.JsonSerializer.Serialize(book))!;
        copy.Forget(a,false);
        Assert.True(copy.Read(a)==null && copy.Read(c)==null && copy.Read(other)==small);
        copy.Forget(a,true);
        Assert.True(copy.Read(other)==null && copy.Read(b)==large && book.Read(a)==small);
    }

    [KilnTest]
    public void FitMessagesAndStaleCorrections()
    {
        var card=new FitCard(new EntityId(4),501,801,Tiers[2].Item.Value,new HipPose(29,-10,10,0),true);
        var patch=new FitPatch(501,801,card.Lamp,true,new Adjustment(999,-999,999,999));
        var writer=new NetWriter();
        card.Encode(writer); patch.Encode(writer);
        var reader=new NetReader(writer.WrittenSpan);
        Assert.Equal(card,FitCard.Decode(ref reader));
        var decoded=FitPatch.Decode(ref reader);
        Assert.Equal(new Adjustment(8,-10,8,15),decoded.Tune);
        var host=new EmbervaleLanternsMod();
        var cache=new FitCache {Card=card};
        host._fits[card.Owner]=cache;
        host.AcceptFit(new EntityId(2),decoded);
        host.AcceptFit(card.Owner,decoded with {Character=999});
        host.AcceptFit(card.Owner,decoded with {Look=999});
        host.AcceptFit(card.Owner,decoded with {Lamp=999});
        Assert.True(cache.Saved==null);
        host.AcceptFit(card.Owner,decoded);
        Assert.True(cache.Saved==decoded.Tune);
        var prefs=new GearPreferences(2,-2,LanternStartup.Lit,true,false,true,true,true,6,-8);
        var p=new NetWriter(); prefs.Encode(p);
        var r=new NetReader(p.WrittenSpan);
        Assert.Equal(prefs,GearPreferences.Decode(ref r));
        var fitted=decoded.Tune.On(card.Basis);
        var view=new DisplayEntry(card.Owner,new(12),new(14),Tiers[2].Item,true,fitted, LightTuning.Default,Hanger:new(15));
        var display=new NetWriter(); new GearDisplay([view]).Encode(display);
        var rr=new NetReader(display.WrittenSpan);
        Assert.Equal(view,GearDisplay.Decode(ref rr).Entries.Single());
        host.UseServerWorld(44);
        Assert.Equal(0,host._fits.Count);
    }

    [KilnTest]
    public void JointAndTrimBounds()
    {
        var extreme=new FitSurface(new Outfit(1543470770,1543470770),BodyFit.Combined)
            .Solve(5,new Adjustment(-10,-4,8,-15)).Pose;
        Assert.True(extreme.Z<=120);
        foreach(var body in Enum.GetValues<BodyFit>())
        foreach(var gear in new[]{default(Outfit),new Outfit(0xF5336159,0x4A123D29),new Outfit(0xa1f78eb8,0),new Outfit(uint.MaxValue,0)})
        {
            var surface=new FitSurface(gear,body);
            for(int tier=0;tier<8;tier++)
            foreach(var trim in new[]{default(Adjustment),new Adjustment(0,-4,0,0),
                new Adjustment(-100,-100,-100,-90),new Adjustment(100,100,100,90)})
            {
                var fit=surface.Solve(tier,trim);
                var pose=fit.Pose;
                Assert.True(pose.X is >=-120 and <=200 && pose.Y is >=-120 and <=130 && pose.Z is >=-120 and <=120);
                Assert.True(MathF.Abs((pose.Elbow-pose.Translation).Length()-.048f)<.00001f);
                Assert.True(MathF.Abs((pose.Button-pose.Elbow).Length()-.048f)<.00001f);
                var w=new NetWriter();pose.Write(w);var r=new NetReader(w.WrittenSpan);
                Assert.Equal(pose,HipPose.Read(ref r));
                Assert.Equal(fit,surface.Solve(tier,trim));
            }
        }
    }

    [KilnTest]
    public void VisibilityAndInputIsolation()
    {
        var cfg=new PlayerSettings();
        Assert.True(cfg.LanternPosition.AutomaticFitting && cfg.LanternPosition.RememberOutfits);
        Assert.False(cfg.Preferences.HiddenTorso || cfg.Preferences.HiddenLegs || cfg.Preferences.Manual);
        Assert.False(new DiagnosticSettings().AdvancedDiagnostics.FittingDiagnostics);
        cfg.LanternPosition.TorsoAppearance=GarmentMode.Hidden;
        cfg.LanternPosition.LegAppearance=GarmentMode.Visible;
        var w=new NetWriter();cfg.Preferences.Encode(w);var r=new NetReader(w.WrittenSpan);
        var prefs=GearPreferences.Decode(ref r);
        Assert.True(prefs.HiddenTorso && !prefs.HiddenLegs && prefs.VisibleMask==2);
        byte sources=0;
        var hide=VisualOverride.Hide(VisualSlot.UpperBody);
        Assert.Equal(0u,ResolveLayer(3,hide,false,4,ref sources));
        Assert.Equal(3u,ResolveLayer(3,hide,true,4,ref sources));
        var a=KeyChord.Parse("L"); var b=KeyChord.Parse("Shift+L");
        Assert.True(a.VirtualKey==b.VirtualKey && a.Mods!=b.Mods);
        var press=new LanternGesture();
        press.Press(10);press.Cancel();
        Assert.True(press.Held(900)==null && press.Release(901)==null);
        var motion=new SwayPose(.13f,.06f);
        Assert.Equal(motion,motion.Constrain(100));
        Assert.True(motion.Constrain(25).Forward<motion.Forward && motion.Constrain(25).Outward==motion.Outward);
    }

    [KilnTest]
    public void ProfileChangeAndSavedFit()
    {
        var first=new Outfit(0xF5336159,0x4A123D29);
        var profile=new FitSurface(first,BodyFit.Combined);
        var basis=profile.Solve(0,default);
        var explicitTrim=profile.Solve(0,new Adjustment(1,0,0,0));
        Assert.Equal(basis.Pose.X+10,(int)explicitTrim.Pose.X);
        var fixedTrim=new Adjustment(0,-4,0,0);
        var lowered=profile.Solve(0,fixedTrim);
        Assert.True(lowered.Pose.Y<basis.Pose.Y && lowered.HousingGap>=3);
        var card=new FitCard(new(3),8,9,Tiers[0].Item.Value,basis.Pose,true,first,BodyFit.Female,3);
        var wire=new NetWriter();card.Encode(wire);var reader=new NetReader(wire.WrittenSpan);
        Assert.Equal(card,FitCard.Decode(ref reader));
        Assert.False(new FitPatch(8,9,card.Lamp,true,fixedTrim).Matches(card with {Look=10}));
        var manual=fixedTrim.On(default);
        Assert.True(manual.Y==-40 && manual.X==0 && manual.Z==0);
    }
}
