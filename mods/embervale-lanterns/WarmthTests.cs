using System.Numerics;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    [KilnTest]
    public void AuraEligibilityAndTooltips()
    {
        var rules=new LanternGameplay();
        var visuals=new WarmthVisualSettings();
        Assert.True(visuals.WarmthDome && visuals.DeploymentAnimation && visuals.GroundPerimeter &&
            visuals.OtherPlayersDomes && visuals.ParticleEffects);
        Assert.Equal(10,visuals.DomeOpacity);
        Assert.Equal(40,visuals.VisibilityDistance);
        for (int tier=0;tier<Tiers.Length;tier++)
        {
            var lamp=rules.For(tier);
            uint flag=1u<<(11+lamp.Frost);
            Assert.True(CanSeeWarmth(rules,lamp,flag,visuals,false,1600));
            Assert.False(CanSeeWarmth(rules,lamp,flag,visuals,true,1601));
            Assert.False(CanSeeWarmth(rules,lamp,0,visuals,true,0));
            Assert.False(CanSeeWarmth(rules,lamp with { Frost=0 },uint.MaxValue,visuals,true,0));
            var paused=new FieldDisplay(flag,[],[new(new(1),flag)]);
            Assert.False(CanSeeWarmth(rules,lamp,paused.ForPlayer(new(1)),visuals,true,0));
            Assert.True(CanSeeWarmth(rules,lamp,paused.ForPlayer(new(2)),visuals,true,0));
            var tooltip=DescribeRules(tier,rules,flag);
            Assert.True(tooltip.Contains("Warmth Aura") && tooltip.Contains("Cold protection only") &&
                tooltip.Contains($"+{lamp.Frost} frost resistance within {lamp.Radius} m"));
            Assert.True(DescribeRules(tier,rules,0).Contains("Warmth Aura unavailable"));
        }
        var fixture=new EmbervaleLanternsMod();
        fixture._missingWarmth.Add(new EntityId(1));
        fixture._paused.Add((new EntityId(1),4));
        var unavailable=new FieldDisplay(uint.MaxValue,[],fixture.ModifierExceptions());
        Assert.False(WarmthEnabled(rules,rules.For(5),unavailable.ForPlayer(new(1))));
        Assert.False(PassiveEligible(4,unavailable.ForPlayer(new(1))));
        Assert.True(WarmthEnabled(rules,rules.For(5),unavailable.ForPlayer(new(2))));
        rules.SharedWarmth=false;
        Assert.False(CanSeeWarmth(rules,rules.For(5),uint.MaxValue,visuals,false,0));
        Assert.True(CanSeeWarmth(rules,rules.For(5),uint.MaxValue,visuals,true,0));
        Assert.True(DescribeRules(5,rules,uint.MaxValue).Contains("owner only"));
        rules.SharedWarmth=true;
        visuals.OtherPlayersDomes=false;
        Assert.False(CanSeeWarmth(rules,rules.For(5),uint.MaxValue,visuals,false,0));
        visuals.WarmthDome=false;
        Assert.False(CanSeeWarmth(rules,rules.For(5),uint.MaxValue,visuals,true,0));
        Assert.True(WarmthEnabled(rules,rules.For(5),uint.MaxValue));
    }

    [KilnTest]
    public void AuraGeometryAndTransitions()
    {
        var heights=new byte[AuraTerrain.Samples(6)];
        for(int i=0;i<heights.Length;i++)
            heights[i]=AuraTerrain.EncodeHeight(Math.Sin(i*Math.Tau/heights.Length)*1.5,6);
        var ground=new AuraTerrain(6,heights);
        var wire=new NetWriter();
        var entry=new DisplayEntry(new(1),default,default,Tiers[5].Item,true,default, LightTuning.Default,
            new WorldPosition(1,2,3),Terrain:ground);
        new GearDisplay([entry]).Encode(wire);
        var reader=new NetReader(wire.WrittenSpan);
        var terrain=GearDisplay.Decode(ref reader).Entries[0].Terrain!;
        Assert.Equal(6,terrain.Radius);
        Assert.True(Math.Abs(terrain.Height(.25f)-1.5f)<.001f);
        for(int i=-60;i<300;i++)
        {
            var pos=WarmthGeometry.RimPoint(i/120f,6,terrain,1);
            Assert.True(Math.Abs(pos.Length()-6)<.001f,"spherical range on a slope");
        }
        Assert.True(ShellOpacity(2,6,10,1)<.005f);
        Assert.True(ShellOpacity(7,6,10,3)<ShellOpacity(7,6,10,1));
        var allColors=new HashSet<Color>();
        var faces=new WorldFace[WarmthGeometry.Capacity];
        for(int i=0;i<8;i++)
        {
            int n=WarmthGeometry.Shell(faces,i,6,terrain,1,new Vector3(3,5,-9),.1f,true);
            Assert.True(n>300 && n<=WarmthGeometry.Segments(6,true)*5);
            allColors.Add(faces[0].Color with {A=255});
            int trim=WarmthGeometry.Trim(faces.AsSpan(n),i,6,terrain,1,1,2,true,0,true);
            Assert.True(trim>432 && n+trim<=faces.Length);
            Assert.Equal(0,WarmthGeometry.Trim(faces,i,6,terrain,1,1,2,false,0,true));
        }
        Assert.Equal(8,allColors.Count);
        var view=new WarmthView(new(1,2,3),5);
        for(int i=0;i<=10;i++) Assert.True(view.Advance(1000+i*100,true));
        Assert.Equal(1f,view.Progress);
        view.Dark=true;
        for(int i=1;i<=4;i++) view.Advance(2000+i*100,true);
        Assert.Equal(0f,view.Alpha);
        view.Dark=false;
        Assert.True(view.Advance(2500,false));
        view.Closing=true;
        for(int i=1;i<=6;i++) view.Advance(2500+i*100,true);
        Assert.Equal(0f,view.Progress);
    }

    [KilnTest]
    public void AutomaticRecallPreservesOneOrb()
    {
        var mod=new EmbervaleLanternsMod();
        var owner=new EntityId(11);
        var point=new WorldPosition(0,1,0);
        var rules=new LanternGameplay().For(4);
        var orb=new OrbView(owner,81,Restoration.ShroudTime,point);
        var source=new OrbSource(4,rules,5000){ Orb=orb,Expires=1100 };
        mod._orbSources.Add(owner,source);
        mod.EndDeployment(owner,true,1000);
        Assert.True(source.InGrace);
        Assert.Equal(31000L,source.Expires);
        Assert.True(mod.KeepGraceOrb(owner,4,rules,1300,false));
        Assert.True(mod.KeepGraceOrb(owner,4,rules,1400,true));
        Assert.Equal(31400L,source.Next);
        Assert.True(mod.KeepGraceOrb(owner,4,rules,2200,true));
        Assert.Equal(31400L,source.Next);
        mod.EndDeployment(owner,true,2500);
        Assert.Equal(31000L,source.Expires);
        Assert.False(mod.KeepGraceOrb(owner,6,rules,3000,false));
        Assert.Equal(orb,source.Orb!.Value);
        Assert.True(mod.KeepGraceOrb(owner,4,rules,30999,false));
        Assert.False(mod.KeepGraceOrb(owner,4,rules,31000,false));
        mod.UpdateOrbs(31000,new LanternGameplay());
        Assert.True(source.Orb==null);
        mod.EndDeployment(owner,true,32000);
        Assert.False(mod._orbSources.ContainsKey(owner));
        source.Orb=orb;
        source.Expires=70000;
        mod._orbSources.Add(owner,source);
        mod.EndDeployment(owner,false,41000);
        Assert.False(mod._orbSources.ContainsKey(owner));
    }

    [KilnTest]
    public void CharacterSlotPlaceholderIsSeparate()
    {
        Assert.Equal(EmptyLanternIcon.Value,Content.Items.Get("EmbervaleLanterns_EmptySlotIcon")!.Id);
        Assert.True(TierOf(EmptyLanternIcon)==null);
        if (_sheet!=null)
        {
            Assert.Equal(EmptyLanternIcon,_sheet.Icon);
            Assert.False(_sheet.Accepts(EmptyLanternIcon));
        }
    }

    [KilnTest(TimeoutSeconds=16)]
    public async Task DeployedShroudKeepsPassiveAndOrb(TestContext test)
    {
        await WaitForSpawnWorld(test);
        ProbeStatuses(Environment.TickCount64);
        var cfg=_gameplay!.Value;
        var rule=cfg.For(4);
        var key=Verified(4,rule.Passive);
        if (key==Guid.Empty || !cfg.Bonuses || !cfg.Passives || !cfg.Orbs ||
            rule.Orb==Restoration.None || !Attributes.ShroudTimeRestoreAvailable) return;
        var origin=new WorldPosition(0,100,0);
        var actor=Spawn.TryEntity("1_Player",origin,options:new SpawnOptions{Flags=SpawnFlags.Transient});
        Assert.True(actor.Ok,actor.Reason);
        var player=actor.Entity.Id;
        var fixture=new EmbervaleLanternsMod{_gameplay=_gameplay,_buffService=true,_probeAt=long.MaxValue};
        foreach(var pair in _definitions) fixture._definitions.Add(pair.Key,pair.Value);
        fixture._registered.UnionWith(_registered);
        int Count()=>Abilities.BuffsOf(player).Count(b=>b.Is(key));
        try
        {
            await test.Until(()=>Items.Read(player)?.Initialized==true,TimeSpan.FromSeconds(4),"temporary owner");
            var entry=new DisplayEntry(player,default,default,Tiers[4].Item,false,default, LightTuning.Default);
            fixture.UpdateField([entry],true,false);
            await test.Until(()=>Count()==1,TimeSpan.FromSeconds(3),"equip bonus");
            fixture._placed[player]=new PlacedLantern(new(origin,0),default,Tiers[4].GroundLitTemplate);
            var orb=new OrbView(player,42,rule.Orb,origin);
            fixture._orbSources[player]=new OrbSource(4,rule,long.MaxValue){Orb=orb,Expires=long.MaxValue};
            foreach(bool lit in new[]{true,false,true,false})
            {
                fixture.UpdateField([entry with{Ground=origin,Lit=lit}],false,false);
                await test.Ticks(4);
                Assert.Equal(1,Count());
                Assert.Equal(orb,fixture._orbSources[player].Orb!.Value);
            }
            fixture.Recall(player,true);
            fixture.UpdateField([entry],false,false);
            Assert.Equal(orb,fixture._orbSources[player].Orb!.Value);
            Assert.True(fixture._orbSources[player].InGrace);
            Assert.Equal(1,Count());
            fixture.Reconcile(player,4,Guid.Empty,Environment.TickCount64);
            await test.Until(()=>Count()==0,TimeSpan.FromSeconds(2),"unequip cleanup");
            Log.Info("Shroud continuity verified across deployment, dark and lit states, distance recall and removal.");
        }
        finally { if (actor.Entity.IsAlive) Spawn.DestroyIfAlive(actor.Entity); }
    }
}
