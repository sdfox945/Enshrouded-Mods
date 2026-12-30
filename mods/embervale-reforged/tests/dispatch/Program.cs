using EmbervaleReforged;
using Kiln;

int passed=0;
int unobserved=0;
TaskScheduler.UnobservedTaskException+=(_,_) => Interlocked.Increment(ref unobserved);

void Check(bool condition,string scenario)
{
    if (!condition) throw new InvalidOperationException(scenario);
    Console.WriteLine($"PASS {scenario}");
    passed++;
}

static void Flush(EmbervaleReforgedMod mod)
{
    EmbervaleReforgedMod.DrainClient();
    mod.Scheduler.Drain();
}

foreach (var mode in new[] { "solo","co-op host" })
{
    var mod=new EmbervaleReforgedMod();
    mod.Now=4000;
    mod.Send(mod.Quote(ForgeAction.Refresh));
    EmbervaleReforgedMod.DrainClient();
    Check(mod.Executions==0 && mod.Scheduler.Pending==1 && mod.Errors.Count==0,
        $"{mode}: client callback queues one server step");
    mod.Scheduler.Drain();
    Check(mod.Refreshes==1,$"{mode}: refresh runs on server tick");
    for (var turn=2;turn<=48;turn++)
    {
        mod.Now=turn*4000;
        mod.Send(mod.Quote(ForgeAction.Refresh));
        Flush(mod);
    }
    Check(mod.Refreshes==48 && mod.Errors.Count==0,$"{mode}: 192 seconds of idle refresh without faults");
}

foreach (var mode in new[] { "remote co-op guest","dedicated client" })
{
    var mod=new EmbervaleReforgedMod(hosting:false) { Now=4000 };
    var quote=mod.Quote(ForgeAction.Refresh);
    mod.Send(quote);
    Flush(mod);
    Check(mod.Sent==1 && mod.Executions==0,$"{mode}: client only sends to server");
    mod.Deliver(quote);
    Check(mod.Refreshes==1 && mod.Scheduler.Pending==0,$"{mode}: server executes on the receiving tick");
}

var delayed=new EmbervaleReforgedMod { Now=4000, Payment=new() };
var order=delayed.Quote(ForgeAction.Reforge);
delayed.Send(order);
Flush(delayed);
Check(delayed.Busy && delayed.Charges==1,"purchase waits for delayed receipt");
delayed.Send(order);
delayed.Send(delayed.Quote(ForgeAction.Refresh));
delayed.Send(delayed.Quote(ForgeAction.Recover));
Flush(delayed);
Check(delayed.Charges==1 && delayed.Refreshes==0 && delayed.Recoveries==0,"busy purchase blocks duplicate, refresh and recovery");
delayed.Payment.SetResult();
delayed.Scheduler.Drain();
delayed.Send(order);
Flush(delayed);
Check(!delayed.Busy && delayed.Charges==1 && delayed.Errors.Count==0,"receipt settles on tick and stale purchase cannot replay");
delayed.Now+=4000;
delayed.Send(delayed.Quote(ForgeAction.Recover));
Flush(delayed);
Check(delayed.Recoveries==1 && delayed.Charges==1,"recovery after receipt observes state without charging");

var closing=new EmbervaleReforgedMod();
closing.Send(closing.Quote(ForgeAction.Reforge));
EmbervaleReforgedMod.DrainClient();
closing.Close();
Flush(closing);
Check(closing.Charges==0 && !closing.VisitOpen,"closing discards queued purchase but delivers close");

foreach (var transition in new[] { "world change","disconnect","player change","world shutdown","mod unload","new visit" })
{
    var mod=new EmbervaleReforgedMod();
    mod.Send(mod.Quote(ForgeAction.Reforge));
    EmbervaleReforgedMod.DrainClient();
    switch (transition)
    {
        case "world change": Client.ClientWorldSession++; break;
        case "disconnect": Client.InGame=false; break;
        case "player change": Client.LocalPlayer=new(99); break;
        case "world shutdown": mod.EndWorld(); break;
        case "mod unload": mod.Unload(); break;
        case "new visit": mod.Open(); break;
    }
    mod.Scheduler.Drain();
    Check(mod.Executions==0 && mod.Charges==0,$"{transition}: scheduled purchase is discarded");
}

var stale=new EmbervaleReforgedMod();
var old=stale.Quote(ForgeAction.Reforge);
stale.Open();
stale.Deliver(old);
Check(stale.Executions==0,"server rejects a stale visit");
stale.Deliver(stale.Quote(ForgeAction.Reforge) with {Token=old.Token});
Check(stale.Charges==0,"server rejects a stale quote");
stale.AtStation=false;
stale.Deliver(stale.Quote(ForgeAction.Reforge));
stale.AtStation=true;
stale.Now=90_000;
stale.Deliver(stale.Quote(ForgeAction.Reforge));
Check(stale.Charges==0,"range and lease loss prevent a charge");

var validation=new EmbervaleReforgedMod { FailValidation=true };
var failed=validation.Quote(ForgeAction.Refresh);
validation.Send(failed);
Flush(validation);
Check(validation.Errors.Count==1 && validation.ClosedQuote==failed.Token && !validation.Busy,
    "initial validation fault is logged and closes the affected quote");

var continuation=new EmbervaleReforgedMod { Payment=new(), FailAfterAwait=true };
failed=continuation.Quote(ForgeAction.Reforge);
continuation.Send(failed);
Flush(continuation);
continuation.Payment.SetResult();
continuation.Scheduler.Drain();
Check(continuation.Errors.Count==1 && continuation.ClosedQuote==failed.Token &&
    !continuation.Busy && continuation.Charges==1,"continuation fault clears busy, closes the quote, and never replays");

var replacement=new EmbervaleReforgedMod { Payment=new(), FailAfterAwait=true };
replacement.Send(replacement.Quote(ForgeAction.Reforge));
Flush(replacement);
replacement.Open();
replacement.Payment.SetResult();
replacement.Scheduler.Drain();
Check(replacement.VisitOpen && replacement.ClosedQuote==Guid.Empty,"old continuation failure leaves a newer visit open");

var refused=new EmbervaleReforgedMod(hosting:false) { TransportAccepts=false };
failed=refused.Quote(ForgeAction.Reforge);
refused.Send(failed);
Flush(refused);
Check(refused.RefusedRequest==failed,"explicit send refusal is correlated with its original quote");

EmbervaleReforgedMod.CheckOrrery(Check);
GC.Collect();
GC.WaitForPendingFinalizers();
Check(unobserved==0,"no unobserved task exceptions");
Console.WriteLine($"Passed {passed} dispatch and lifecycle assertions.");
