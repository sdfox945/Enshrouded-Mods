using EmbervaleProvisions;
using Kiln;

internal static class StorageChecks
{
    private sealed class Capture : EmbervaleProvisions.Surface
    {
        public readonly List<string> Labels = [];
        public void Frame(Box bounds, uint color, float rounding, float stroke) { }
        public void Text(Box b, string text, float size, uint color, bool center, bool bold) => Labels.Add(text);
        public void Icon(Box b, uint item) { }
    }

    public static void Run(Action<string, bool> check)
    {
        var known = new PlayerStorageStatus(PlayerStorageState.Ready, true, PlayerStorageSource.Server, 4, 0, 0, 10085);
        ReserveState Stage(PlayerStorageStatus status, bool hasCharacter = true, bool ready = true) =>
            ReserveAccess.Classify(status, hasCharacter, ready);
        check("missing identity initializing", Stage(known, false) == ReserveState.Initializing);
        check("none initializing", Stage(known with { State = PlayerStorageState.None }) == ReserveState.Initializing);
        check("waiting does not claim a first save", Stage(known with { State = PlayerStorageState.Waiting }) == ReserveState.Waiting);
        check("paired but not yet ready", Stage(known, true, false) == ReserveState.Unavailable);
        check("first verified fresh holder", Stage(known with { Source = PlayerStorageSource.New, Stacks = 0 }) == ReserveState.Ready);
        check("new unverified remains gated", Stage(known with { Source = PlayerStorageSource.New, Paired = false }) == ReserveState.Waiting);
        check("verified available", Stage(known) == ReserveState.Ready);
        foreach (var origin in new[] { PlayerStorageSource.Client, PlayerStorageSource.Server })
        {
            var mismatch = known with { Paired = false, Source = origin };
            check($"explicit mismatch {origin}", Stage(mismatch) == ReserveState.Unverified);
            check($"no inference from counts {origin}", Stage(mismatch with { Stacks = 0 }) == ReserveState.Unverified);
        }
        foreach (var problem in new[]{known with {State=PlayerStorageState.Locked},known with {State=PlayerStorageState.Parked},
            known with {Parked=1}, known with {Quarantined=1}})
            check("read-only recovery precedes normal use", Stage(problem) == ReserveState.Recovery);

        var v = Preview.Example(4, 4, true);
        var model = new Presentation { Page = Panel.Bag, Busy = false, Renaming = false };
        var sync = new ReserveRefresh();
        foreach (var state in Enum.GetValues<ReserveState>().Where(x => x != ReserveState.Ready))
        {
            var blocked = v with { Ticket = 26, Storage = state, ReserveStatus = ReserveAccess.Title(state), Items = v.Items[..4], CanDeposit = false, Used = 0 };
            var writer = new NetWriter(); blocked.Encode(writer);
            var reader = new NetReader(writer.WrittenSpan);
            var copy = View.Decode(ref reader);
            check($"round trip {state}", copy.Storage == state && copy.Items.All(x => !x.Reserve));
            model.Accept(v, 0); model.Selected = 4; model.Drag.Begin(v, 4, Layout.Cell(0, true).Center);
            model.Accept(copy, 1);
            check($"stale row and drag cleared {state}", model.Selected == -1 && model.Drag.Source == null);
            model.Selected = 0;
            var visible = new Capture();
            model.Draw(visible, 2);
            check($"status replaces grid {state}", !visible.Labels.Any(t => t.Contains("/24")) &&
                model.Controls.Count(c => c.Kind == Command.Row) == 4 && !visible.Labels.Any(t => t.Contains("Refresh after pairing")));
            check($"backpack-only use {state}", model.Controls.Any(c => c.Kind == Command.Use) && !model.Controls.Any(c => c.Kind == Command.Transfer));
            check($"both transfers blocked {state}", !ReserveAccess.CanMove(copy, v.Items[0]) && !ReserveAccess.CanMove(copy, v.Items[4]));
            if (state == ReserveState.Unverified)
                check("clear protection advice", visible.Labels.Any(t => t.Contains("could not verify")) && visible.Labels.Any(t => t.Contains("disabled")));
            model.Accept(v with { Ticket = 33 }, 3); model.Draw(new Capture(), 4);
            check($"same screen re-enabled {state}", model.Page == Panel.Bag && model.Controls.Count(c => c.Kind == Command.Row) == 8 &&
                model.Controls.Any(c => c.Kind == Command.Transfer));
        }
        var blockedView = v with { Ticket = 41, Storage = ReserveState.Unverified };
        sync.Observe(ReserveState.Unverified, 100);
        check("a mismatch never starts periodic reads", !sync.Due(blockedView, 600000, true));
        sync.Signal(40);
        check("old view notification ignored", !sync.Due(blockedView, 600001, true));
        sync.Signal(41); sync.Signal(41);
        check("one fresh read on notification", sync.Due(blockedView, 600002, true) && !sync.Due(blockedView, 600003, true));
        sync.Signal(41); sync.Reset();
        check("close invalidates pending hint", !sync.Due(blockedView, 600004, true));
        sync.Observe(ReserveState.Waiting, 1000);
        var waiting = v with { Ticket = 41, Storage = ReserveState.Waiting };
        sync.Signal(41);
        check("signal honors server cadence", !sync.Due(waiting, 1099, true) && sync.Due(waiting, 1100, true));
        sync.Reset();
        int reads = 0;
        for (long t = 0; t < 400000; t += 15000) { sync.Observe(ReserveState.Waiting, t); if (sync.Due(waiting, t + 12000, true)) reads++; }
        check("initialization reads bounded", reads == 18);
        sync.Signal(41);
        check("legitimate signal after bound", sync.Due(waiting, 500000, true));
        sync.Observe(ReserveState.Ready, 600000);
        check("ordinary refresh resumes", !sync.Due(v, 603999, true) && sync.Due(v, 604000, true));
        var packet = new NetWriter(); new ReserveChanged(12345).Encode(packet);
        var wire = new NetReader(packet.WrittenSpan);
        check("hint carries ticket only", ReserveChanged.Decode(ref wire).Ticket == 12345 && wire.End);
    }
}
