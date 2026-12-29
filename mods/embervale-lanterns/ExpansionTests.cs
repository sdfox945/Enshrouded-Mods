using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    [KilnTest]
    public void OptionalRecallAndRemoteRecovery()
    {
        var c=new LanternGameplay();
        var at=new WorldPosition(0,2,0);
        Assert.False(AutoReturn(c,default,at with { X=50 },at));
        Assert.True(AutoReturn(c,default,at with { X=50.01 },at));
        var leave=new GearPreferences(2,3,LanternStartup.Lit,false,true);
        Assert.False(AutoReturn(c,leave,at with { X=2000 },at));
        var w=new NetWriter();
        leave.Encode(w);
        var rd=new NetReader(w.WrittenSpan);
        Assert.Equal(leave,GearPreferences.Decode(ref rd));
        c.AutoRecall=false;
        Assert.False(AutoReturn(c,default,at with { Z=5000 },at));
        var fixture=new EmbervaleLanternsMod();
        var id=new EntityId(47);
        fixture._placed[id]=new PlacedLantern(new(at,.1),default,Tiers[6].GroundLitTemplate);
        fixture._orbSources[id]=new OrbSource(6,c.For(6),0);
        var state=fixture.LightState(id,LanternStartup.Lit);
        state.SetManual(false,null);
        Assert.Equal("Lantern recalled to your belt.",fixture.PlaceOrReclaim(id,Tiers[6],false,at with { X=8000 }));
        Assert.False(state.IsLit(null));
        Assert.True(fixture._placed.Count==0 && fixture._orbSources.Count==0);
    }

    [KilnTest]
    public void OrbMathAndSnapshot()
    {
        var cfg=new LanternGameplay();
        Assert.True(Enumerable.Range(0,3).All(i=>cfg.For(i).Orb==Restoration.None && cfg.For(i).Passive==0));
        Assert.Equal(25,RestoreAmount(0,100,25));
        Assert.Equal(1,RestoreAmount(499,500,25));
        Assert.Equal(0,RestoreAmount(500,500,25));
        Assert.Equal(0,RestoreAmount(0,0,25));
        Assert.Equal(0,RestoreAmount(5,10,0));
        Assert.Equal(5,CombineHeat(3,5,false));
        Assert.Equal(5,CombineHeat(5,3,false));
        Assert.Equal(10,CombineHeat(7,5,true));
        var root=new WorldPosition(0,0,0);
        var spot=root with { Y=.5 };
        Assert.True(Crosses(root,null,spot));
        Assert.False(Crosses(root with { Y=3 },null,spot));
        Assert.True(Crosses(root with {X=1.4},root with {X=-1.4},spot));
        Assert.False(Crosses(root with {X=8},root with {X=-8},spot));
        var o=new OrbView(new(31),9,Restoration.Vitality,spot);
        var w=new NetWriter();
        new FieldDisplay(17,[o]).Encode(w);
        var r=new NetReader(w.WrittenSpan);
        var after=FieldDisplay.Decode(ref r);
        Assert.Equal(o,after.Orbs.Single());
        Assert.Equal(17u,after.Features);
    }

    [KilnTest]
    public async Task TestResourceClaims(TestContext test)
    {
        await WaitForSpawnWorld(test);
        var actor=Spawn.TryEntity("1_Player",new WorldPosition(0,100,0),options:new SpawnOptions {Flags=SpawnFlags.Transient});
        Assert.True(actor.Ok,actor.Reason);
        var id=actor.Entity.Id;
        try
        {
            await test.Until(()=>Items.Read(id)?.Initialized==true,TimeSpan.FromSeconds(5),"player inventory");
            foreach(var kind in OrbTypes)
            {
                var attr=Resource(kind);
                var orb=new OrbView(id,1,kind,new(0,100,0));
                Assert.True(Attributes.Get(id,attr)?.Max is > 10,kind.ToString());
                int max=Attributes.Get(id,attr)!.Value.Max!.Value;
                Assert.True(Attributes.TrySet(id,attr,max,out _));
                Assert.False(Collect(id,orb,25));
                Assert.True(Attributes.TrySet(id,attr,max/2,out var before));
                Assert.True(Collect(id,orb,25));
                Assert.Equal(before.Current+RestoreAmount(before.Current,max,25),Attributes.Get(id,attr)!.Value.Current);
                Assert.True(Attributes.TrySet(id,attr,max-1,out _));
                Assert.True(Collect(id,orb,25));
                Assert.Equal(max,Attributes.Get(id,attr)!.Value.Current);
                Log.Info($"Orb probe {kind} max={max}, full skipped, fractional gain and clamp verified");
            }
        }
        finally { if(actor.Entity.IsAlive) Spawn.DestroyIfAlive(actor.Entity); }
    }

    [KilnTest]
    public async Task TestStatusLifecycle(TestContext test)
    {
        await WaitForSpawnWorld(test);
        if (_gameplay?.Value.RegisterModifiers==false)
        {
            Assert.Equal(0,_definitions.Count);
            Assert.Equal(0u,CurrentFeatures(new LanternGameplay()) & 0xf9u);
            return;
        }
        Assert.Equal(39,_definitions.Count(x=>x.Key.Kind<NamedHeat));
        Assert.Equal(8,_definitions.Count(x=>x.Key.Kind>=NamedHeat));
        var config=new LanternGameplay();
        ProbeStatuses(Environment.TickCount64);
        if(!ServicesReady())
        {
            Assert.True(Enumerable.Range(3,5).All(i=>Verified(i,config.For(i).Passive)==Guid.Empty));
            Assert.Equal(Guid.Empty,Verified(Heat,5));
            Log.Info("Modifier lifecycle unavailable this boot. Confirmed no passive or warmth advertised.");
            return;
        }
        var actor=Spawn.TryEntity("1_Player",new WorldPosition(0,100,0),options:new SpawnOptions {Flags=SpawnFlags.Transient});
        Assert.True(actor.Ok,actor.Reason);
        var id=actor.Entity.Id;
        try
        {
            await test.Until(()=>Items.Read(id)?.Initialized==true,TimeSpan.FromSeconds(5),"temporary status target");
            await test.Ticks(10);
            var probes=new (int Role, int Amount, AttributeId Attr)[] {
                (3,5,GameAttributes.Stamina_Recharge),(4,30,GameAttributes.FogResistance_MaxAdder),
                (5,3,GameAttributes.DamageSusceptibility_Physical),(6,10,GameAttributes.StaminaDepletionMod_Sprint),
                (7,1,GameAttributes.Mana_Recharge),(0,5,GameAttributes.FreezingResistance)
            };
            foreach(var (role,value,attr) in probes)
            {
                Guid key=Verified(role,value);
                Assert.True(key!=Guid.Empty,$"role {role} failed to register");
                double Read()=>AttributeValues.Read(id,attr)?.Value ?? double.NaN;
                int Count()=>Abilities.BuffsOf(id).Count(b=>b.Is(key));
                double before=Read();
                var fog=AttributeValues.Read(id,GameAttributes.FogResistance)?.Value;
                await Abilities.ApplyBuff(id,key,TimeSpan.FromSeconds(4),source:id);
                await test.Ticks(6);
                double active=Read();
                await Abilities.ApplyBuff(id,key,TimeSpan.FromSeconds(4),source:id);
                await test.Ticks(6);
                int count=Count();
                double refreshed=Read();
                var fogNow=AttributeValues.Read(id,GameAttributes.FogResistance)?.Value;
                Assert.True((await Abilities.RemoveBuff(id,key)).Ok,"Remove only this lamp status");
                await test.Ticks(7);
                double end=Read();
                Log.Info($"Status probe role {role}: before={before}, active={active}, refreshed={refreshed}, removed={end}, copies={count}, fog={fog}/{fogNow}");
                Assert.Equal(1,count);
                Assert.Equal(0,Count());
                Assert.True(Math.Abs(active-before)>.00001 && Math.Abs(refreshed-active)<.0001 && Math.Abs(end-before)<.0001,$"role {role} stat lifecycle");
            }
        }
        finally { if(actor.Entity.IsAlive) Spawn.DestroyIfAlive(actor.Entity); }
    }
}
