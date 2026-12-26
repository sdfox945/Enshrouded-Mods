using System.Text.Json;
using System.Text;
using EmbervaleProvisions;
using Kiln;

int passed = 0;
void Check(string name, bool ok)
{
    if (!ok)
        throw new InvalidOperationException($"FAIL {name}");
    Console.WriteLine($"PASS {name}");
    passed++;
}

var start = new ConsumptionEvidence(true, true, false, 0, false, false, false, false, false);
Check("admission is only Started", start.Classify() == Outcome.Started);
Check("clean native refusal", (start with { Started = false }).Classify() == Outcome.Rejected);
Check("source debit alone waits", (start with { Debits = 1, ExactCount = true }).Classify() == Outcome.Debit);
Check("effect alone waits", (start with { Effect = true }).Classify() == Outcome.Effect);
Check("effect alone at expiry is partial", (start with { Effect = true, TimedOut = true }).Classify() == Outcome.Partial);
Check("debit and effect both confirmed", (start with { Debits = 1, ExactCount = true, Effect = true }).Classify() == Outcome.Succeeded);
Check("cancel", (start with { Canceled = true }).Classify() == Outcome.Canceled);
Check("interrupt", (start with { Interrupted = true }).Classify() == Outcome.Interrupted);
Check("partial debit after interruption", (start with { Debits = 1, ExactCount = true, Interrupted = true }).Classify() == Outcome.Partial);
Check("partial debit at expiry", (start with { Debits = 1, ExactCount = true, TimedOut = true }).Classify() == Outcome.Partial);
Check("ambiguous at timeout", (start with { TimedOut = true }).Classify() == Outcome.Unresolved);
Check("conflicting consume unresolved", (start with { Conflicting = true }).Classify() == Outcome.Unresolved);
Check("duplicate event unresolved", (start with { Debits = 2, ExactCount = true, Effect = true }).Classify() == Outcome.Unresolved);
Check("lost owner unresolved", (start with { SameOwner = false }).Classify() == Outcome.Unresolved);
Check("transfer conservation", Policy.Conserved(5, 0, 2, 3, 3));
Check("unintended loss detected", !Policy.Conserved(5, 0, 1, 3, 3));
Check("unintended creation detected", !Policy.Conserved(5, 0, 2, 4, 3));
Check("multi-stack debit witness", Policy.MatchesObservedDebits(3, 2, 9, 8, 2));
Check("single final unit witness", Policy.MatchesObservedDebits(1, 0, 4, 3, 0));
Check("simultaneous transfer rejects evidence", !Policy.MatchesObservedDebits(3, 2, 9, 10, 2));
Check("recover untouched separate stage", Policy.CanReturn(Outcome.Rejected, true, true, true, true));
Check("never return a merged stage", !Policy.CanReturn(Outcome.Rejected, false, true, true, true));
Check("never return an ambiguous stage", !Policy.CanReturn(Outcome.Unresolved, true, true, true, true));
Check("never return into a changed destination", !Policy.CanReturn(Outcome.Rejected, true, true, true, false));
Check("unpaired reserve refuses both directions", !Policy.CanTransfer(false, false, true, true) && !Policy.CanTransfer(true, false, true, false));
Check("recover from reserve without bag", Policy.CanTransfer(true, true, false, false) && !Policy.CanTransfer(true, true, false, true));
Check("paired bag enables deposits", Policy.CanTransfer(true, true, true, true));
var guard = new VisitGuard();
guard.Issue(8);
Check("reject guessed view", !guard.Take(7, 2));
Check("accept the current view without a clock deadline", guard.Take(8, 2));
Check("reject duplicate view", !guard.Take(8, 3));
guard.Issue(9);
Check("reject replayed sequence", !guard.Take(9, 2));
guard.Issue(10);
Check("refresh supersedes the old transaction", !guard.Take(9, 3) && guard.Take(10, 3));
var independent = new VisitGuard();
independent.Issue(9);
Check("independent owner ticket", independent.Take(9, 2));
var rejoined = new VisitGuard();
rejoined.Issue(11);
Check("rejoin rejects the previous visit and accepts a fresh selection", !rejoined.Take(9, 6) && rejoined.Take(11, 1));
var screen = new ScreenRequests();
Check("opening requires an authoritative snapshot", !screen.TryBegin(Operation.Use, 10, out _));
Check("first refresh is permitted", screen.TryBegin(Operation.Read, 10, out long initialRead));
Check("ignore an earlier reply while refreshing", !screen.Complete(initialRead - 1, 4, 11) && screen.Waiting);
Check("fresh snapshot enables actions", screen.Complete(initialRead, 8, 12) && !screen.NeedsRefresh);
Check("block a second action while awaiting the first", screen.TryBegin(Operation.Use, 13, out long consume) &&
    !screen.TryBegin(Operation.Replace, 14, out _));
Check("late success must not reactivate a stale ticket", !screen.Complete(consume, 9, 10_013) && screen.Expire(10_013));
Check("timeout bars mutation until refreshed", !screen.TryBegin(Operation.Use, 10_014, out _));
Check("busy refresh gives no mutation ticket", screen.TryBegin(Operation.Read, 10_015, out long busyRead) &&
    screen.Complete(busyRead, 0, 10_016) && !screen.TryBegin(Operation.Deposit, 10_017, out _));
Check("refresh recovers after the server settles", screen.TryBegin(Operation.Read, 10_018, out long recovered) &&
    screen.Complete(recovered, 10, 10_019) && screen.TryBegin(Operation.Use, 10_020, out consume));
screen.Reset();
Check("close discards pending replies and requires a snapshot on reopen", !screen.Complete(consume, 11, 10_021) &&
    !screen.TryBegin(Operation.Use, 10_022, out _) && screen.TryBegin(Operation.Read, 10_023, out long reopened) &&
    reopened > consume);
var book = new MealBook { Favorites = [10, 20], Loadouts = { ["Explore"] = [10, 20] }, LastComplete = [9] };
book.Record(new(10, 100, 30000, 12));
book.Complete([10], false);
Check("partial meal preserves prior complete meal", book.LastComplete.SequenceEqual([9u]));
book.Complete([10, 20], true);
Check("completed meal remembered", book.LastComplete.SequenceEqual([10u, 20u]));
var guided = new GuidedMeal([30, 40]);
Check("guided meal starts with one specific item", guided.Current == 30 && !guided.FinishItem(40, Outcome.Succeeded));
Check("one guided debit does not replace a complete meal", guided.FinishItem(30, Outcome.Succeeded) &&
    guided.Current == 40 && !guided.Remember(book) && book.LastComplete.SequenceEqual([10u, 20u]));
Check("a duplicate confirmation cannot advance the guided meal", !guided.FinishItem(30, Outcome.Succeeded));
Check("only all verified guided actions update Repeat Last Meal", guided.FinishItem(40, Outcome.Succeeded) &&
    guided.Current is null && guided.Remember(book) && book.LastComplete.SequenceEqual([30u, 40u]));
var skip = new GuidedMeal([10, 20]);
Check("manual preparation or skip leaves the complete history unchanged", skip.FinishItem(10, null) &&
    skip.FinishItem(20, Outcome.Succeeded) && !skip.Remember(book) && book.LastComplete.SequenceEqual([30u, 40u]));
var uncertain = new GuidedMeal([10, 20]);
Check("uncertain guided action stops before the next item", uncertain.FinishItem(10, Outcome.Unresolved) &&
    uncertain.Current is null && !uncertain.FinishItem(20, Outcome.Succeeded) && !uncertain.Remember(book));
var canceled = new GuidedMeal([10, 20]);
Check("canceled guided action stops without replacing history", canceled.FinishItem(10, Outcome.Canceled) &&
    canceled.Current is null && !canceled.Remember(book));
var restored = JsonSerializer.Deserialize<MealBook>(JsonSerializer.Serialize(book))!;
Check("versioned book roundtrip", restored.Valid() && restored.LastComplete.Count == 2 && restored.History.Single().Buff == 100);
restored.Schema = 2;
Check("unknown book version refused", !restored.Valid());
Check("control and formatting names refused", !Policy.ValidName("x\ny") && !Policy.ValidName("###fake") && Policy.ValidName("Exploration"));
Check("effect preview distinguishes an absent effect from an unknown timer",
    EffectTime.Observe([]).Seconds == EffectTime.Absent && EffectTime.Observe([null]).Seconds == EffectTime.Unknown);
Check("effect preview displays just the single positive observed timer",
    EffectTime.Observe([TimeSpan.FromMilliseconds(1250)]).Seconds == 2 &&
    EffectTime.Observe([TimeSpan.Zero]).Seconds == EffectTime.Unknown);
Check("duplicate active effect records do not provide an exact timer",
    EffectTime.Observe([TimeSpan.FromSeconds(18), TimeSpan.FromSeconds(9)]).Seconds == EffectTime.Unknown);

var request = new Request(88, 622, Operation.Replace, 131, 23, 2, "朝の食事", "Meal");
var requestWire = new NetWriter();
request.Encode(requestWire);
var requestReader = new NetReader(requestWire.WrittenSpan);
Check("the stock Kiln request codec preserves selection and ticket", Request.Decode(ref requestReader) == request && requestReader.End);

string wideLabel = string.Concat(Enumerable.Repeat("🥣界", 50));
string loadout = new('界', 32);
var largeView = new View(88, 622, wideLabel + wideLabel + wideLabel, "Equipped", 24, 24, true, true, true,
    Enumerable.Range(0, View.ReadyRows + View.ReserveRows)
        .Select(i => new ItemRow((uint)i + 1, wideLabel, i % 2 == 0 ? "Food" : "Drink", i + 1, i >= View.ReadyRows,
            (uint)i + 999, new(i % 2 == 0 ? EffectTime.Absent : 30))).ToArray(),
    Enumerable.Range(0, View.BuffRowsLimit).Select(i => new BuffRow((uint)i + 1, wideLabel, 7200, i == 0)).ToArray(),
    Enumerable.Range(1, Policy.MaxFavorites).Select(i => new FavoriteRow((uint)i, wideLabel, i)).ToArray(),
    Enumerable.Range(1, Policy.MaxLoadouts).Select(i => $"{i:D2}{loadout[..30]}").ToArray(),
    Enumerable.Range(1, Policy.MaxFavorites).Select(i => (uint)i).ToArray(),
    true, Enumerable.Range(0, Policy.MaxLoadouts).Select(i => new uint[] { 1, 2, 3, 4, 5, 6, 7, 8 }).ToArray());
var viewWire = new NetWriter();
largeView.Encode(viewWire);
Check("a full expanded backpack and reserve fit the message byte budget", viewWire.Length < View.MessageBudget);
var viewReader = new NetReader(viewWire.WrittenSpan);
var decoded = View.Decode(ref viewReader);
Check("all expanded slots survive the real stock Kiln codec", viewReader.End && decoded.Sequence == largeView.Sequence &&
    decoded.Ticket == largeView.Ticket && decoded.Items[167].Count == 168 && !decoded.Items[167].Reserve &&
    decoded.Items[View.ReadyRows - 1].Count == View.ReadyRows && !decoded.Items[View.ReadyRows - 1].Reserve &&
    decoded.Items[^1].Reserve && decoded.Items.Length == View.ReadyRows + View.ReserveRows);
Check("wire snapshot preserves expected effect and observed remaining time",
    decoded.Items[0].ExpectedEffect == 999 && decoded.Items[0].MatchingEffect.Seconds == EffectTime.Absent &&
    decoded.Items[^1].ExpectedEffect == largeView.Items[^1].ExpectedEffect && decoded.Items[^1].MatchingEffect.Seconds == 30);
Check("long labels truncate without breaking Unicode", Encoding.UTF8.GetByteCount(decoded.Items[0].Name) <= 72 &&
    decoded.Items[0].Name.EndsWith('…') && !decoded.Items[0].Name.Contains('\uFFFD'));
Check("wire preserves loadout keys, repeat IDs and meal membership", decoded.Loadouts.SequenceEqual(largeView.Loadouts) &&
    decoded.Repeat.SequenceEqual(largeView.Repeat) && decoded.Ingredients![^1].SequenceEqual(largeView.Ingredients![^1]));

bool InvalidView(byte[] data)
{
    var reader = new NetReader(data);
    try { View.Decode(ref reader); return false; }
    catch (NetFormatException) { return true; }
}

Check("truncated snapshot is rejected by the stock codec", InvalidView(viewWire.WrittenSpan[..^1].ToArray()));
Check("trailing zeros beyond the transport padding are rejected", InvalidView([.. viewWire.WrittenSpan, 0, 0, 0, 0]));
var shortView = largeView with { Items = [largeView.Items[0]], Buffs = [], Favorites = [], Loadouts = [], Repeat = [], Ingredients = [] };
byte[]? withPadding = null;
var alignments = new HashSet<int>();
for (int characters = 0; characters < 4; characters++)
{
    var direct = new NetWriter();
    (shortView with { Notice = new string('a', characters) }).Encode(direct);
    int padding = (4 - direct.Length % 4) % 4;
    alignments.Add(padding);
    var payload = new byte[direct.Length + padding];
    direct.WrittenSpan.CopyTo(payload);
    var paddedReader = new NetReader(payload);
    var parsed = View.Decode(ref paddedReader);
    Check($"a direct Kiln frame accepts {padding} zero padding bytes", paddedReader.End &&
        parsed.Ticket == shortView.Ticket && parsed.Notice.Length == characters && parsed.Items.Length == 1);
    if (padding > 1)
        withPadding = payload;
}
Check("all four direct-frame alignments are exercised", alignments.SetEquals([0, 1, 2, 3]));
Check("partial transport padding is rejected", withPadding is not null && InvalidView(withPadding[..^1]));
if (withPadding is not null)
{
    withPadding[^1] = 1;
    Check("nonzero transport padding is rejected", InvalidView(withPadding));
}
var invalidRows = new NetWriter();
invalidRows.Int64(1).Int64(2).Int64(0).String("").String("").Int32(0).Int32(0).Bool(false).Bool(false).Bool(false).Bool(false)
    .VarUInt(View.ReadyRows + View.ReserveRows + 1);
Check("oversized inventory row count is rejected before decoding rows", InvalidView(invalidRows.ToArray()));

Regression.Run(Check, shortView);
Milestone.Run(Check);
Refinements.Run(Check);
StorageChecks.Run(Check);
ConfigChecks.Run(Check);
MealChecks.Run(Check);
EngineeringChecks.Run(Check);
if (args.Length > 0) Preview.Export(args[0]);
Console.WriteLine($"{passed} checks passed");
