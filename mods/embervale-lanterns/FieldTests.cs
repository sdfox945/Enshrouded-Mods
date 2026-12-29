using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    [KilnTest]
    public void GameplayMenuValidatesServerFieldsAndRoles()
    {
        var config=_gameplay!;
        var menu=new GameplayWindow(this,config);
        var host=new ServerUiViewer(new EntityId(801),"Test host",0,0,true);
        var guest=host with { Hosted=false };
        Assert.NotNull(_gameWindow);
        Assert.False(menu.Window.Visible!(guest));
        Assert.True(menu.Window.Visible!(host));
        Assert.False(menu.Submit(guest,"home",_=>null).Ok);
        Assert.False(menu.Submit(host,"apply-unknown-1",_=>"1").Ok);
        var home=menu.Window.Page(host);
        var ids=home.Rows.OfType<ServerButtonRow>().Select(b=>b.Id).ToArray();
        Assert.Equal(11,ids.Length);
        var fields=new HashSet<string>();
        foreach(var id in ids)
        {
            var page=menu.Submit(host,id,_=>null).Page!;
            foreach(var choice in page.Rows.OfType<ServerButtonRow>().Where(b=>b.Id.StartsWith("edit-")))
            {
                Assert.True(fields.Add(choice.Id));
                var editor=menu.Submit(host,choice.Id,_=>null).Page!;
                var button=editor.Rows.OfType<ServerButtonRow>().Single(x=>x.Id.StartsWith("apply-"));
                Assert.False(menu.Submit(host,button.Id,_=>"invalid").Ok);
                Assert.False(menu.Submit(guest,button.Id,_=>"1").Ok);
            }
        }
        Assert.Equal(45,fields.Count);
        string ActionFor(string name) => menu.Submit(host,"edit-"+name.ToLowerInvariant(),_=>null).Page!.Rows
            .OfType<ServerButtonRow>().Single(x=>x.Id.StartsWith("apply-")).Id;
        var before=config.SyncedValuesJson();
        var old=config.Value.RecallMetres;
        var orb=config.Value.ShroudOrb;
        var warmth=config.Value.SharedWarmth;
        try
        {
            var apply=ActionFor("recallMetres");
            foreach(string invalid in new[]{"9","201","-50","1.5","", "NaN"})
                Assert.False(menu.Submit(host,apply,_=>invalid).Ok);
            Assert.False(menu.Submit(host,ActionFor("shroudSeconds"),_=>"16").Ok);
            Assert.True(menu.Submit(host,apply,_=>old==10?"200":"10").Ok);
            Assert.False(menu.Submit(host,apply,_=>"50").Ok);
            Assert.False(menu.Submit(host,ActionFor("shroudOrb"),_=>"Endurance").Ok);
            Assert.False(menu.Submit(host,ActionFor("campOrb"),_=>"ShroudTime").Ok);
            string newOrb=orb==Restoration.None?"ShroudTime":"None";
            Assert.True(menu.Submit(host,ActionFor("shroudOrb"),_=>newOrb).Ok);
            Assert.Equal(newOrb,config.Value.ShroudOrbKind.ToString());
            Assert.True(menu.Submit(host,ActionFor("sharedWarmth"),_=>(!warmth).ToString()).Ok);
            Assert.Equal(!warmth,config.Value.SharedWarmth);
            Assert.True(before!=config.SyncedValuesJson());
        }
        finally
        {
            Assert.True(config.TrySet("recallMetres",old,out _));
            Assert.True(config.TrySet("shroudOrb",orb,out _));
            Assert.True(config.TrySet("sharedWarmth",warmth,out _));
            Assert.Equal(before,config.SyncedValuesJson());
        }
    }

    [KilnTest]
    public void OptionalFeaturesAndCooldownBoundaries()
    {
        var fixture=new EmbervaleLanternsMod();
        var cfg=new LanternGameplay();
        Assert.Equal(0u,fixture.CurrentFeatures(new LanternGameplay{ Bonuses=false }));
        Assert.Equal(0u,fixture.CurrentFeatures(cfg)&0xf9u);
        Assert.True(DescribeRules(4,cfg,0).Contains("unavailable"));
        Assert.False(DescribeRules(5,cfg,0).Contains("+3%"));
        Assert.True(DescribeRules(5,cfg,uint.MaxValue).Contains("+3%"));
        Assert.True(DescribeRules(6,cfg,uint.MaxValue).Contains("15% stamina every 20 s"));
        Assert.False(DescribeRules(2,cfg,uint.MaxValue).Contains("orb"));
        Assert.Equal(60100L,GenerationDeadline(100,60,0,0));
        Assert.Equal(60100L,GenerationDeadline(200,20,60100,0));
        Assert.Equal(60500L,GenerationDeadline(500,20,0,60000));
        Assert.Equal(20500L,GenerationDeadline(500,20,0,-40));
        Assert.False(CanCollect(false,new(1),new(2)));
        Assert.True(CanCollect(true,new(1),new(2)));
        Assert.True(CanCollect(false,new(1),new(1)));
        Assert.Equal(8,Tiers.Count(t=>_sheet?.Accepts(t.Item)??true));
        if(_sheet!=null)
        {
            Assert.True(_storage is null);
            Assert.Equal("embervale-lanterns:lantern",_sheet.FullId);
            Assert.False(_sheet.Accepts(new ItemId(1)));
        }
        Assert.True(_sheet is not null || _storage is { Slots:1 });
    }

    [KilnTest]
    public void NativeChangeRequiresTrustedReturn()
    {
        var empty = new PlayerStorageStatus(PlayerStorageState.Ready,true,PlayerStorageSource.Server,0,0,0,9);
        Assert.True(NativeReturnConfirmed(empty));
        Assert.False(NativeReturnConfirmed(empty with { Stacks=1 }));
        Assert.False(NativeReturnConfirmed(empty with { Paired=false }));
        Assert.False(NativeReturnConfirmed(empty with { State=PlayerStorageState.Waiting }));
        Assert.False(NativeReturnConfirmed(empty with { State=PlayerStorageState.Locked }));
        Assert.False(NativeReturnConfirmed(empty with { Parked=1 }));
        Assert.False(NativeReturnConfirmed(empty with { Quarantined=1 }));
    }

    [KilnTest]
    public void DeploymentEligibilityAndConfiguration()
    {
        var cfg=new LanternGameplay();
        var anchor=new WorldPosition(10,15,21);
        var radii=new[]{3,4,5,8,5,6,5,5};
        var frost=new[]{1,2,3,5,3,4,3,3};
        var intervals=new[]{0,0,0,30,30,60,20,30};
        var amounts=new[]{0,0,0,25,0,25,15,25};
        for(int i=0;i<Tiers.Length;i++)
        {
            var rules=cfg.For(i);
            Assert.Equal(radii[i],rules.Radius);
            Assert.Equal(frost[i],rules.Frost);
            Assert.Equal(intervals[i],rules.Interval);
            Assert.Equal(amounts[i],rules.Percent);
            var entry=new DisplayEntry(new EntityId(41),default,default,Tiers[i].Item,true,default, LightTuning.Default,anchor);
            bool Eligible(DisplayEntry e,uint flags=uint.MaxValue)=>OrbEligible(cfg,rules,i,e,flags);
            Assert.Equal(i>=3,Eligible(entry));
            Assert.False(Eligible(entry,0));
            Assert.Equal(i>=3,Eligible(entry with {Lit=false}));
            Assert.False(Eligible(entry with {Ground=null}));
            cfg.Bonuses=false;
            Assert.False(Eligible(entry));
            cfg.Bonuses=true;
        }
        var view=new FieldFlash(FieldCue.Generated,6,anchor,Restoration.Endurance);
        var writer=new NetWriter();
        view.Encode(writer);
        var read=new NetReader(writer.WrittenSpan);
        Assert.Equal(view,FieldFlash.Decode(ref read));
    }

    [KilnTest]
    public async Task ManagedStatusSwitchAndIndependentGates(TestContext test)
    {
        await WaitForSpawnWorld(test);
        // Only the loaded mod owns a Kiln context and a logger. Copy its
        // verified definition set before injecting a per-resource fault.
        ProbeStatuses(Environment.TickCount64);
        var fixture=new EmbervaleLanternsMod { _buffService=_buffService, _orbCapabilitiesWarned=true };
        var cfg=new LanternGameplay();
        foreach(var pair in _definitions) fixture._definitions.Add(pair.Key,pair.Value);
        fixture._registered.UnionWith(_registered);
        var mask=fixture.CurrentFeatures(cfg);
        Assert.Equal(OrbHealth|OrbStamina|OrbMana,mask&(OrbHealth|OrbStamina|OrbMana));
        fixture._failedResources.Add(Restoration.Vitality);
        var limited=fixture.CurrentFeatures(cfg);
        Assert.Equal(mask&~OrbHealth,limited);
        if(!ServicesReady() || fixture._definitions.Count==0)
        {
            Assert.Equal(0u,limited&0xf9u);
            Assert.True(fixture._grants.Count==0);
            return;
        }
        var camp=fixture.Verified(3,5);
        var heat=fixture.Verified(Heat,3);
        Assert.True(camp!=Guid.Empty && heat!=Guid.Empty);
        fixture._registered.Remove(fixture.Verified(4,30));
        Assert.Equal(limited&~(1u<<4),fixture.CurrentFeatures(cfg));
        var actor=Spawn.TryEntity("1_Player",new WorldPosition(0,100,0),options:new SpawnOptions{Flags=SpawnFlags.Transient});
        Assert.True(actor.Ok,actor.Reason);
        var id=actor.Entity.Id;
        bool Has(Guid key)=>Abilities.BuffsOf(id).Any(b=>b.Is(key));
        try
        {
            await test.Until(()=>Items.Read(id)?.Initialized==true,TimeSpan.FromSeconds(5),"status actor");
            fixture.Reconcile(id,3,camp,Environment.TickCount64);
            fixture.Reconcile(id,Heat,heat,Environment.TickCount64);
            await test.Until(()=>Has(camp) && Has(heat),TimeSpan.FromSeconds(3),"independent sources");
            await test.Ticks(5);
            fixture.Reconcile(id,3,Guid.Empty,Environment.TickCount64);
            await test.Until(()=>!Has(camp),TimeSpan.FromSeconds(2),"remove belt effect");
            Assert.True(Has(heat),"heat retained when the belt effect ends");
            Assert.True(fixture.Reconcile(id,3,Guid.Empty,Environment.TickCount64));
            fixture.Reconcile(id,Heat,Guid.Empty,Environment.TickCount64);
            await test.Until(()=>!Has(heat),TimeSpan.FromSeconds(2),"leave heat");
            Assert.True(fixture.Reconcile(id,Heat,Guid.Empty,Environment.TickCount64));
            Assert.Equal(0,fixture._grants.Count);
        }
        finally { if(actor.Entity.IsAlive) Spawn.DestroyIfAlive(actor.Entity); }
    }

    [KilnTest]
    public async Task ConcurrentCollectorsAndExpiry(TestContext test)
    {
        await WaitForSpawnWorld(test);
        var root=new WorldPosition(0,100,0);
        var actors=new List<EntityRef>();
        var fixture=new EmbervaleLanternsMod();
        try
        {
            for(int i=0;i<2;i++)
            {
                var spawn=Spawn.TryEntity("1_Player",root with {X=i*2},options:new SpawnOptions { Flags=SpawnFlags.Transient });
                Assert.True(spawn.Ok,spawn.Reason);
                actors.Add(spawn.Entity);
            }
            await test.Until(()=>actors.All(a=>Items.Read(a.Id)?.Initialized==true),TimeSpan.FromSeconds(5),"two inventories");
            var owner=actors[0].Id;
            var guest=actors[1].Id;
            var cfg=new LanternGameplay();
            var source=new OrbSource(5,cfg.For(5),90000);
            fixture._orbSources[owner]=source;
            var orb=new OrbView(owner,1,Restoration.Vitality,root with {Y=100.5});
            source.Expires=5000;
            source.Orb=orb;
            // The server receives two simultaneous proximity samples. Both actors are disposable.
            foreach(var item in actors)
            {
                fixture._positions[item.Id]=root;
                Assert.True(Attributes.TrySet(item.Id,GameAttribute.Health,50,out _));
            }
            int Health(EntityId p)=>Attributes.Get(p,GameAttribute.Health)!.Value.Current;
            var max=Attributes.Get(owner,GameAttribute.Health)!.Value.Max!.Value;
            int expected=RestoreAmount(50,max,25);
            fixture.EndDeployment(owner,true,50);
            Assert.True(source.InGrace);
            fixture.UpdateOrbs(100,cfg);
            Assert.True(source.Orb is null);
            Assert.Equal(100+expected,Health(owner)+Health(guest));
            fixture.UpdateOrbs(250,cfg);
            Assert.Equal(100+expected,Health(owner)+Health(guest));
            source.InGrace=false;
            source.Expires=5000;
            source.Orb=orb;
            Assert.True(Attributes.TrySet(owner,GameAttribute.Health,max,out _));
            Assert.True(Attributes.TrySet(guest,GameAttribute.Health,50,out _));
            cfg.SharedOrbs=false;
            fixture.UpdateOrbs(500,cfg);
            Assert.True(source.Orb!=null);
            cfg.SharedOrbs=true;
            fixture.UpdateOrbs(600,cfg);
            Assert.Equal(50+expected,Health(guest));
            Assert.True(source.Orb==null);
            source.Orb=orb;
            fixture.UpdateOrbs(5000,cfg);
            Assert.True(source.Orb==null);
            Assert.Equal(50+expected,Health(guest));
            var placement=new PlacedLantern(new(root,0),default,Tiers[5].GroundLitTemplate);
            fixture._placed[owner]=placement;
            fixture._orbSources[owner]=source;
            fixture.UseServerWorld(2);
            Assert.True(fixture._orbSources.Count==0 && fixture._placed.Count==0);
        }
        finally { foreach(var actor in actors) if(actor.IsAlive) Spawn.DestroyIfAlive(actor); }
    }
}
