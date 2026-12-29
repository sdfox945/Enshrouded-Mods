using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    [KilnTest]
    public void EquipmentEligibilityLabelsAndControls()
    {
        var cfg=new LanternGameplay();
        for (int i=0;i<Tiers.Length;i++)
        {
            var entry=new DisplayEntry(new(1),default,default,Tiers[i].Item,false,default, LightTuning.Default);
            foreach(bool lit in new[]{false,true})
            {
                var belt=entry with {Lit=lit};
                var placed=belt with {Ground=new WorldPosition(2,1,2)};
                Assert.Equal(i>=3,PassiveEligible(i,uint.MaxValue));
                Assert.False(PassiveEligible(i,0));
                Assert.Equal(i>=3,OrbEligible(cfg,cfg.For(i),i,placed,uint.MaxValue));
                Assert.False(OrbEligible(cfg,cfg.For(i),i,belt,uint.MaxValue));
            }
            var label=DescribeRules(i,cfg,uint.MaxValue);
            Assert.Equal(i>=3,label.Contains("Equipped"));
            Assert.True(label.Contains("Placed and lit"));
            Assert.False(DescribeRules(i,cfg,0).Contains("+"));
            Assert.Equal("Gameplay bonuses off. Warmth Aura off.",DescribeRules(i,new LanternGameplay{Bonuses=false},uint.MaxValue));
        }
        var sample=Controls("Shift+F10","Manual recall.");
        Assert.True(sample.Contains("Tap Shift+F10") && sample.Contains("Hold Shift+F10") && sample.Contains("Manual recall."));
        var owner=new EntityId(12);
        var other=new EntityId(33);
        var first=new WarmSource(3,2,other);
        var second=new WarmSource(3,7,owner);
        Assert.Equal(first,SelectWarmth(first,second,false));
        Assert.Equal(first,SelectWarmth(second,first,false));
        Assert.Equal(owner,SelectWarmth(first,first with {Owner=owner},false).Owner);
        Assert.Equal(-1,SelectWarmth(first,second,true).Tier);
        Assert.Equal(10,SelectWarmth(first,second with {Points=9},true).Points);
        var f=new EmbervaleLanternsMod();
        Assert.True(f.RetryOnce(owner,4,0));
        Assert.False(f.RetryOnce(owner,4,29999));
        Assert.True(f.RetryOnce(other,4,1));
        Assert.True(f.RetryOnce(owner,5,2));
        Assert.True(f.RetryOnce(owner,4,30000));
        var writer=new NetWriter();
        new FieldDisplay(uint.MaxValue,[],[new(owner,1u<<4)]).Encode(writer);
        var rd=new NetReader(writer.WrittenSpan);
        var after=FieldDisplay.Decode(ref rd);
        Assert.Equal(uint.MaxValue,after.ForPlayer(other));
        Assert.Equal(uint.MaxValue & ~(1u<<4),after.ForPlayer(owner));
    }

    [KilnTest]
    public void WayfarerHeadingAndClearance()
    {
        var ground=new WorldPosition(10,20,30);
        foreach(float yaw in new[]{0f,45,90,180,270,359})
        {
            var lens=GroundGlowPosition(ground,Tiers[6],yaw);
            var survey=Survey(lens,yaw,(_,_)=>true,_=>ground.Y);
            Assert.Equal(WayfarerReach,survey.Reach);
            Assert.Equal(0f,Survey(lens,yaw,(_,_)=>false,_=>ground.Y).Reach);
            int checks=0;
            Assert.Equal(0f,Survey(lens,yaw,(_,_)=>++checks<3,_=>ground.Y).Reach);
            foreach(double? surface in new double?[]{null,ground.Y+.6,ground.Y-.6,double.NaN})
                Assert.Equal(0f,Survey(lens,yaw,(_,_)=>true,_=>surface).Reach);
            var placed=new DisplayEntry(new(10),default,default,Tiers[6].Item,true,default, LightTuning.Default,
                ground,Yaw:yaw,Reach:WayfarerReach,Beam:survey.Beam);
            var points=new LightPoint[3];
            Assert.Equal(3,Projection(placed,points));
            var light=points[2].Position;
            Assert.True(Math.Abs(light.X-ground.X-12.0675*Math.Sin(yaw*Math.PI/180))<.0001);
            Assert.True(Math.Abs(light.Z-ground.Z-12.0675*Math.Cos(yaw*Math.PI/180))<.0001);
            Assert.True(Math.Abs(ground.Y+1.35-light.Y)<.0001);
            Assert.False(SameLight(placed,placed with {Reach=0}));
            foreach(bool lit in new[]{true,false,true})
            {
                var writer=new NetWriter();
                new GearDisplay([placed with {Lit=lit}]).Encode(writer);
                var reader=new NetReader(writer.WrittenSpan);
                var view=GearDisplay.Decode(ref reader).Entries.Single();
                Assert.Equal(yaw,view.Yaw);
                Assert.Equal(WayfarerReach,view.Reach);
                Assert.Equal(survey.Beam,view.Beam);
                Assert.Equal(lit,view.Lit);
            }
        }
    }

    [KilnTest]
    public async Task WayfarerSpawnHeading(TestContext test)
    {
        await WaitForSpawnWorld(test);
        var fixture=new EmbervaleLanternsMod();
        var surface=new PlacementSurface(new WorldPosition(0,100,0),0);
        foreach(bool lit in new[]{true,false})
        {
            var parts=fixture.SpawnPlacedParts(surface,Tiers[6].GroundTemplate(lit),90,.65f);
            Assert.False(parts.Body.IsNone);
            try
            {
                await test.Ticks(3);
                double actual=World.Transform(parts.Body.Id)!.Value.YawDegrees;
                Log.Info($"Wayfarer spawn lit={lit} requested=90 actual={actual}");
                Assert.True(Math.Abs(actual-90)<.5,"model heading");
            }
            finally { RemovePlacedModels(parts); }
        }
    }

    [KilnTest(TimeoutSeconds=16)]
    public async Task ExpireSixModifiers(TestContext test)
    {
        await WaitForSpawnWorld(test);
        ProbeStatuses(Environment.TickCount64);
        if (!ServicesReady() || !_buffService) return;
        var actor=Spawn.TryEntity("1_Player",new WorldPosition(0,100,0),
            options:new SpawnOptions{Flags=SpawnFlags.Transient});
        Assert.True(actor.Ok,actor.Reason);
        var id=actor.Entity.Id;
        try
        {
            await test.Until(()=>Items.Read(id)?.Initialized==true,TimeSpan.FromSeconds(4),"expiry actor");
            await test.Ticks(5);
            int[] roles=[Heat,3,4,5,6,7];
            var config=new LanternGameplay();
            var keys=roles.Select(role=>Verified(role,role==Heat?3:config.For(role).Passive)).ToArray();
            double Read(int role)=>AttributeValues.Read(id,Readback(role))?.Value??double.NaN;
            var before=roles.Select(Read).ToArray();
            long start=Environment.TickCount64;
            foreach(var key in keys) await Abilities.ApplyBuff(id,key,TimeSpan.FromSeconds(4),source:id);
            await test.Ticks(6);
            var active=roles.Select(Read).ToArray();
            var slots=Abilities.BuffsOf(id);
            Assert.True(keys.All(key=>slots.Count(s=>s.Is(key))==1));
            await test.Until(()=>!Abilities.BuffsOf(id).Any(s=>keys.Any(key=>s.Is(key))),TimeSpan.FromSeconds(7),"native expiry");
            await test.Ticks(4);
            for(int i=0;i<roles.Length;i++)
            {
                var end=Read(roles[i]);
                Log.Info($"Natural expiry role={roles[i]} elapsed={Environment.TickCount64-start}ms before={before[i]} active={active[i]} end={end}");
                Assert.True(Math.Abs(end-before[i])<.001 && Math.Abs(active[i]-before[i])>.001);
            }
        }
        finally { if(actor.Entity.IsAlive) Spawn.DestroyIfAlive(actor.Entity); }
    }

    [KilnTest(TimeoutSeconds=24)]
    public async Task WarmthSourcesAndRecovery(TestContext test)
    {
        await WaitForSpawnWorld(test);
        ProbeStatuses(Environment.TickCount64);
        if (!ServicesReady() || !_buffService) return;
        var actor=Spawn.TryEntity("1_Player",new WorldPosition(0,100,0),
            options:new SpawnOptions{Flags=SpawnFlags.Transient});
        Assert.True(actor.Ok,actor.Reason);
        var id=actor.Entity.Id;
        var cfg=new LanternGameplay();
        var fixture=new EmbervaleLanternsMod();
        try
        {
            await test.Until(()=>Items.Read(id)?.Initialized==true,TimeSpan.FromSeconds(5),"warmth actor");
            await test.Ticks(6);
            double Read()=>AttributeValues.Read(id,GameAttributes.FreezingResistance)?.Value??double.NaN;
            double before=Read();
            for(int i=0;i<8;i++)
            {
                var amount=cfg.For(i).Frost;
                var key=WarmKey(new(amount,i,id));
                Assert.True(key!=Guid.Empty && key!=Verified(Heat,amount));
                Assert.Equal(Verified(Heat,amount),WarmKey(new(amount,-1,id)));
                Assert.Equal(Verified(Heat,9),WarmKey(new(9,i,id)));
                var impact=await Abilities.ApplyBuff(id,key,TimeSpan.FromSeconds(4),source:id);
                await test.Ticks(5);
                double active=Read();
                int count=Abilities.BuffsOf(id).Count(x=>x.Is(key));
                var removal=await Abilities.RemoveBuff(id,key);
                await test.Ticks(5);
                Log.Info($"Warmth tier={i} impact={impact.Value} before={before} active={active} count={count} remove={removal.Ok} end={Read()}");
                Assert.True(removal.Ok && count==1 && Math.Abs(active-before-amount)<.001 && Math.Abs(Read()-before)<.001);
            }

            var guardian=Verified(5,3);
            bool Present()=>Abilities.BuffsOf(id).Any(b=>b.Is(guardian));
            long start=Environment.TickCount64;
            fixture.Reconcile(id,5,guardian,start);
            await test.Until(Present,TimeSpan.FromSeconds(3),"guardian application");
            var grant=fixture._grants[(id,1)];
            await test.Until(()=>grant.Work!.IsCompleted,TimeSpan.FromSeconds(2),"impact completion");
            fixture.Reconcile(id,5,guardian,start+100);
            // Simulate an outside dispel and advance the policy clock only.
            Assert.True((await Abilities.RemoveBuff(id,guardian)).Ok);
            await test.Until(()=>!Present(),TimeSpan.FromSeconds(2),"forced absence");
            fixture.Reconcile(id,5,guardian,start+1400);
            Assert.True(fixture._paused.Count==0 && grant.Attempts==1);
            fixture.Reconcile(id,5,guardian,start+4500);
            await test.Until(Present,TimeSpan.FromSeconds(3),"single recovery");
            await test.Ticks(4);
            fixture.Reconcile(id,5,guardian,start+4700);
            Assert.True((await Abilities.RemoveBuff(id,guardian)).Ok);
            await test.Until(()=>!Present(),TimeSpan.FromSeconds(2),"second forced absence");
            fixture.Reconcile(id,5,guardian,start+9200);
            Assert.True(fixture._paused.SetEquals([(id,5)]) && grant.Attempts==2);
            Log.Info("Controlled dispel: absent at 1.4 s, one bounded recovery, second absence isolated to Guardian recipient.");
        }
        finally { if(actor.Entity.IsAlive) Spawn.DestroyIfAlive(actor.Entity); }
    }
}
