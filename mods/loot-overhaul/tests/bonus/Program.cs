using System.Collections;
using System.Reflection;
using System.Runtime.Loader;

var host = args[0];
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var path = Path.Combine(host, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
var mod = AssemblyLoadContext.Default.LoadFromAssemblyPath(args[1]).GetType("LootOverhaul.LootOverhaulMod", true)!;
var api = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(host, "Kiln.Api.dll"));
var itemId = api.GetType("Kiln.ItemId", true)!;
var entityId = api.GetType("Kiln.EntityId", true)!;
var entityRef = api.GetType("Kiln.EntityRef", true)!;
var rule = Nested("BonusRule");
var gear = Nested("BonusGear");
var spec = Nested("GearSpec");
var rollBundle = Static("RollBonusBundle");
var eligible = Array.CreateInstance(gear, 2);
eligible.SetValue(Activator.CreateInstance(gear, Activator.CreateInstance(itemId, 1u), 24, 1, 20, Enum.Parse(spec, "Mage")), 0);
eligible.SetValue(Activator.CreateInstance(gear, Activator.CreateInstance(itemId, 2u), 24, 1, 20, Enum.Parse(spec, "Ranger")), 1);
Check(!Enumerable.Range(0, 100).Any(i => Chance(0, 2, i)), "zero percent never succeeds");
Check(Enumerable.Range(0, 100).Count(i => Chance(25, 2, i)) == 25, "25 percent is one bundle roll");
Check(Enumerable.Range(0, 100).All(i => Chance(100, 2, i)), "100 percent always succeeds");
Check(!Enumerable.Range(0, 100).Any(i => Chance(100, 0, i)), "zero pieces disables that rule");

var random = new Random(1317040);
var rarities = new int[5];
var identities = new int[3];
for (var i = 0; i < 10_000; i++)
{
    var pieces = (IList)rollBundle.Invoke(null, [2, 18, new double[] { 0, 0, 0, 10, 90 }, new double[] { 1, 1, 1, 4 }, eligible, random])!;
    Check(pieces.Count == 2, "a successful roll produces two pieces");
    foreach (var piece in pieces)
    {
        var type = piece!.GetType();
        rarities[Convert.ToInt32(type.GetProperty("Rarity")!.GetValue(piece))]++;
        Check((int)type.GetProperty("Level")!.GetValue(piece)! == 18, "source level used within native range");
    }
    var first = pieces[0]!;
    var firstItem = first.GetType().GetProperty("Item")!.GetValue(first);
    identities[Convert.ToInt32(itemId.GetProperty("Value")!.GetValue(firstItem))]++;
}
Check(Math.Abs(rarities[4] / 20000.0 - .9) < .02, "rarity is drawn per piece using the configured 90/10 split");
Check(Math.Abs(identities[2] / 10000.0 - .8) < .02, "4x Ranger preference biases the first item without forcing it");
var empty = (IList)rollBundle.Invoke(null, [2, 18, new double[] { 100, 0, 0, 0, 0 }, new double[] { 1, 1, 1, 4 }, eligible, random])!;
Check(empty.Count == 0, "a disabled or ineligible rarity never grants an invalid item");

var makeSeen = typeof(Dictionary<,>).MakeGenericType(entityRef, typeof(long));
var seen = Activator.CreateInstance(makeSeen);
var victim = Activator.CreateInstance(entityRef, Activator.CreateInstance(entityId, 614u), 20ul);
var next = Activator.CreateInstance(entityRef, Activator.CreateInstance(entityId, 614u), 21ul);
var mark = Static("MarkBonusSource");
Check((bool)mark.Invoke(null, [seen, victim, 5000L, 180000L])!, "first event is admitted");
Check(!(bool)mark.Invoke(null, [seen, victim, 5001L, 180000L])!, "a duplicate event does not reroll");
Check((bool)mark.Invoke(null, [seen, next, 5001L, 180000L])!, "a new spawn sharing an entity slot is independent");
Console.WriteLine("PASS bonus chance, quantity, rarity, spec weighting, and event deduplication");

Type Nested(string name) => mod.GetNestedType(name, BindingFlags.NonPublic)!;
MethodInfo Static(string name) => mod.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;
bool Chance(int chance, int pieces, int roll) => (bool)Static("BonusSucceeded").Invoke(null, [Activator.CreateInstance(rule, chance, pieces), roll])!;
static void Check(bool ok, string what)
{
    if (!ok)
        throw new InvalidOperationException(what);
}
