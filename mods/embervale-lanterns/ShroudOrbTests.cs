using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    [KilnTest]
    public void ShroudOrbRulesAndClaimOutcomes()
    {
        var cfg=new LanternGameplay { ShroudOrb=Restoration.Vitality, CampOrb=Restoration.ShroudTime };
        Assert.Equal(Restoration.ShroudTime,cfg.For(4).Orb);
        Assert.Equal(30,cfg.For(4).Interval);
        Assert.Equal(20,LanternGameplay.ShroudOrbSeconds);
        Assert.Equal(Restoration.None,cfg.For(3).Orb);
        Assert.Equal(30100L,GenerationDeadline(100,cfg.For(4).Interval,0,0));
        var orb=new OrbView(new EntityId(17),5,Restoration.ShroudTime,new WorldPosition(1,2,3));
        Assert.True(ShroudClaimCanRun(orb,orb,100,101));
        Assert.False(ShroudClaimCanRun(orb,orb,101,101));
        Assert.False(ShroudClaimCanRun(orb,null,100,101));
        Assert.False(ShroudClaimCanRun(orb,orb with {Token=6},100,101));
        Assert.Equal(ShroudClaimResult.Awarded, ShroudResult(new(ShroudTimeOutcome.Applied,45,65,300,20)));
        Assert.Equal(ShroudClaimResult.Awarded, ShroudResult(new(ShroudTimeOutcome.Applied,296,300,300,4)));
        foreach (var refusal in new[]{ShroudTimeOutcome.Full,ShroudTimeOutcome.SessionChanged,
            ShroudTimeOutcome.AreaDenied,ShroudTimeOutcome.UnknownFog,ShroudTimeOutcome.DeathFog,
            ShroudTimeOutcome.Dead,ShroudTimeOutcome.Expired,ShroudTimeOutcome.Unavailable})
            Assert.Equal(ShroudClaimResult.Refused, ShroudResult(new(refusal,0,0,0,0)));
        Assert.Equal(ShroudClaimResult.RetireUnconfirmed, ShroudResult(new(ShroudTimeOutcome.Indeterminate,45,0,300,0)));
        Assert.Equal(ShroudClaimResult.RetireUnconfirmed, ShroudResult(new(ShroudTimeOutcome.Applied,45,70,300,25)));

        var wire=new NetWriter();
        new FieldDisplay(OrbShroudTime,[orb]).Encode(wire);
        var reader=new NetReader(wire.WrittenSpan);
        var decode=FieldDisplay.Decode(ref reader);
        Assert.Equal(OrbShroudTime,decode.Features);
        Assert.Equal(orb,decode.Orbs.Single());
        cfg.ShroudOrb=Restoration.None;
        Assert.Equal(Restoration.None,cfg.For(4).Orb);
    }

    [KilnTest(TimeoutSeconds=12)]
    public async Task ShroudRestoreApiOnServerPost(TestContext test)
    {
        await WaitForSpawnWorld(test);
        await test.Until(()=>Capabilities.Is("combat.shroud_restore") && Attributes.ShroudTimeRestoreAvailable,
            TimeSpan.FromSeconds(5),"checked Shroud restore capability");

        var actor=Spawn.TryEntity("1_Player",new WorldPosition(0,100,0),
            options:new SpawnOptions{Flags=SpawnFlags.Transient});
        Assert.True(actor.Ok,actor.Reason);
        var completed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var id=actor.Entity.Id;
        void VerifyOnPost(in TickInfo tick)
        {
            Context.Tick.Post -= VerifyOnPost;
            try
            {
                var rejected=Attributes.RestoreShroudTime(default,LanternGameplay.ShroudOrbSeconds,ShroudTimeAreas.Dangerous);
                Assert.True(rejected.Outcome is ShroudTimeOutcome.SessionChanged or ShroudTimeOutcome.Unavailable);
                Assert.Equal(0,rejected.AppliedSeconds);

                var stat=GameAttribute.ShroudTime;
                var reading=Attributes.Get(id,stat);
                Assert.True(reading is { Max:>25 });
                int max=reading!.Value.Max!.Value;
                Assert.True(Attributes.TrySet(id,stat,max-25,out var before));
                Assert.True(Attributes.TryAdd(id,stat,20,out var first));
                Assert.True(Attributes.TryAdd(id,stat,20,out var capped));
                Assert.True(Attributes.TryAdd(id,stat,20,out var full));
                Assert.Equal(20,first.Current-before.Current);
                Assert.Equal(5,capped.Current-first.Current);
                Assert.Equal(max,full.Current);
                Log.Info($"Shroud Time API probe: missing session {rejected.Outcome}, regular pair {before.Current}->{first.Current}->{capped.Current}->{full.Current}, maximum={max}");
                completed.SetResult();
            }
            catch (Exception ex) { completed.SetException(ex); }
        }

        try
        {
            await test.Until(()=>Items.Read(id)?.Initialized==true,TimeSpan.FromSeconds(4),"temporary Shroud attribute target");
            await test.Ticks(6);
            Context.Tick.Post += VerifyOnPost;
            await test.Until(()=>completed.Task.IsCompleted,TimeSpan.FromSeconds(3),"server Post phase");
            await completed.Task;
        }
        finally
        {
            Context.Tick.Post -= VerifyOnPost;
            if (actor.Entity.IsAlive) Spawn.DestroyIfAlive(actor.Entity);
        }
    }
}
