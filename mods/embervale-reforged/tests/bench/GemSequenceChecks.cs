namespace EmbervaleReforged;

internal static class GemSequenceChecks
{
    private static void Require(bool condition,string name)
    {
        if (!condition) throw new InvalidOperationException(name);
    }

    internal static void Run(WorkshopQuote longPlan,WorkshopQuote ordinary,ForgeGear socket,ForgeGear bag,ForgeGear chest)
    {
        int completed=0;
        foreach (var (holder,row) in new[]
        {
            ("backpack",bag),
            ("Magic Chest",chest),
            ("socket",socket)
        })
        foreach (var (start,target) in new[] {(9,16),(10,16),(11,14),(9,26)})
        {
            var receipt=new GemUpgradeReceipt(start,target,row.Name);
            var spent=new Dictionary<uint,int>();
            const ulong mark=100;
            int live=start, displayed=start;
            for (int step=start;step<target;step++)
            {
                var cost=longPlan.UpgradeStep(step);
                var current=row with {GemLevel=step,GemLimit=50};
                Require(longPlan.Payable(current,ForgeAction.Improve,step+1),holder+" step remains affordable");
                if (step>start)
                {
                    Require(displayed!=receipt.Level,"negative control reproduces old inventory projection failure");
                    Require(GemUpgradeReadback.Check(mark,ulong.MaxValue,displayed,live,receipt.Level,true)==GemStepRead.Pending &&
                            GemUpgradeReadback.Check(mark,mark,displayed,null,receipt.Level,true)==GemStepRead.Pending,
                        "commit or delayed attribute cannot authorize another payment");
                }
                Require(GemUpgradeReadback.Check(mark,mark,displayed,live,receipt.Level,step>start)==GemStepRead.Ready,
                    "exact move mark and authoritative level authorize one new step");
                displayed=step;
                live=step+1;
                Require(receipt.Record(step,live,cost.Item,cost.Needed,cost),"exact receipt advances one step");
                Require(!receipt.Record(step,live,cost.Item,cost.Needed,cost),"late duplicate receipt cannot advance");
                spent[cost.Item]=spent.GetValueOrDefault(cost.Item)+cost.Needed;
            }
            Require(receipt.Level==target && longPlan.UpgradeCosts(row with {GemLevel=start,GemLimit=50},target)
                .All(cost=>spent.GetValueOrDefault(cost.Item)==cost.Needed),holder+" receipt and total regional deductions");
            completed++;
        }

        Require(GemUpgradeReadback.Check(100,101,10,10,10,true)==GemStepRead.MovementChanged,
            "a stable changed move mark refuses an item even if returned to its original slot");
        Require(GemUpgradeReadback.Check(ulong.MaxValue,ulong.MaxValue,10,10,10,true)==GemStepRead.MovementChanged,
            "a quote taken during an inventory commit is refused");
        Require(GemUpgradeReadback.Check(100,100,11,11,10,true)==GemStepRead.LevelChanged,
            "an external upgrade cannot be attributed to this order");
        Require(!ordinary.Payable(socket with {GemLevel=30},ForgeAction.Improve,31),"ordinary progression cap still applies");
        Require(GemUpgradeReadback.MaxPendingReads==8,"a temporarily unavailable inventory has a bounded retry count");
        Console.WriteLine($"PASS {completed} receipt-aware Gem Forge sequences across backpack, Magic Chest and socket; delayed reads and stable movement guards.");
    }
}
