using EmbervaleReforged;

internal static class PaymentChecks
{
    private static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception(label);
    }

    private static ForgeStock Store(params (int First,int Second)[] quantities)
    {
        var rows=quantities.Select((q,i)=>new ForgeSource((uint)i+1,(ulong)i+30,
            new() { [1]=q.First,[2]=q.Second })).ToList();
        return new(rows,"",Guid.Empty);
    }

    public static void Run()
    {
        Check(ForgeStock.Access(true,true,true,true) && !ForgeStock.Access(false,true,true,true) &&
            !ForgeStock.Access(true,false,true,true) && !ForgeStock.Access(true,true,false,true) &&
            !ForgeStock.Access(true,true,true,false),"unknown access, inventory permission, base boundary and membership");
        foreach (bool rarity in new[] {true,false})
        {
            int a=rarity ? 10 : 5, b=rarity ? 1 : 20;
            ForgeCost[] Cost(ForgeStock stock)=>[stock.Cost(1,"Iron Bars",a),stock.Cost(2,rarity?"Ectoplasm Gem":"Runes",b)];
            uint[] Plan(ForgeStock stock)=>stock.Plan(Cost(stock));
            Check(Plan(Store((a,b))).SequenceEqual(new uint[]{1}),"backpack only");
            Check(Plan(Store((0,0),(a,b))).SequenceEqual(new uint[]{2}),"one chest");
            Check(Plan(Store((0,0),(a,0),(0,b))).SequenceEqual(new uint[]{2,3}),"two chests");
            var combined=Store((2,0),(1,0),(a,0),(0,b+2));
            Check(Plan(combined).SequenceEqual(new uint[]{1,2,3,4}) && Cost(combined)[0].Stored==1+a,"combined in native order");
            Check(Plan(Store((a-1,b))).Length==0,"insufficient material");
            Check(!combined.Same(Store((2,0),(1,0),(a-1,0),(0,b+2))) &&
                !combined.Same(Store((2,0),(1,0),(a,0))),"changed and missing payer");
            var crowded=Store(Enumerable.Repeat((1,0),40).Append((a,b)).ToArray());
            var plan=Plan(crowded);
            Check(plan.Contains(41u) && plan.Length<=8,"better combination after 40 small sources");
            var impossible=rarity ? Store(Enumerable.Repeat((1,0),10).Append((0,b)).ToArray())
                : Store(Enumerable.Repeat((1,0),5).Concat(Enumerable.Repeat((0,4),5)).ToArray());
            Check(Cost(impossible).All(c=>c.Enough) && Plan(impossible).Length==0,"aggregate sufficient but fragmented");
            // Compare against every subset on randomized two-material inputs.
            var rng=new Random(321);
            for(int trial=0;trial<160;trial++)
            {
                var input=Enumerable.Range(0,11).Select(_=>(rng.Next(3),rng.Next(rarity?2:5))).ToArray();
                var found=Plan(Store(input));
                bool possible=false;
                for(int mask=1;mask<1<<input.Length && !possible;mask++)
                {
                    if (int.PopCount(mask)>8) continue;
                    int first=0,second=0;
                    for(int i=0;i<input.Length;i++) if ((mask&(1<<i))!=0) {first+=input[i].Item1;second+=input[i].Item2;}
                    possible=first>=a && second>=b;
                }
                Check(possible==(found.Length>0) && found.Distinct().Count()==found.Length &&
                    (!possible || found.Sum(id=>input[id-1].Item1)>=a && found.Sum(id=>input[id-1].Item2)>=b),"bounded exact payer search");
            }
            // Simulated engine commit. Only a valid, current quote can reach one indivisible debit.
            var baseline=Store((2,0),(a-2,b));
            var shared=Store((2,0),(a-2,b));
            int writes=0;
            bool Attempt(bool gearValid)
            {
                lock (shared)
                {
                    if (!gearValid || !shared.Same(baseline) || Plan(shared).Length==0) return false;
                    foreach (var source in shared.Sources) source.Quantities.Clear();
                    writes++;
                    return true;
                }
            }
            Check(!Attempt(false) && shared.Same(baseline),"failed change preserves funds");
            var simultaneous=Task.WhenAll(Task.Run(()=>Attempt(true)),Task.Run(()=>Attempt(true))).Result;
            Check(simultaneous.Count(ok=>ok)==1 && writes==1 && Plan(shared).Length==0,"single settlement under contention");
        }
        var many=new ForgeStock(Enumerable.Range(1,9).Select(i=>new ForgeSource((uint)i,1,
            new Dictionary<uint,int> {[(uint)i]=2})).ToList(),"",Guid.Empty);
        var eight=Enumerable.Range(1,8).Select(i=>many.Cost((uint)i,"test",1)).ToArray();
        Check(many.Plan(eight).Length==8 && many.Plan([..eight,many.Cost(9,"test",1)]).Length==0,"eight cost items");
        many.Sources.Add(new ForgeSource(10,1,new(){[1]=2,[2]=2,[3]=2,[4]=2,[5]=2,[6]=2,[7]=2,[8]=2}));
        Check(many.Plan(eight,1).SequenceEqual(new uint[]{10}),"multi-material fallback after small sources");
        Console.WriteLine("PASS both payment plans, split funds, 320 subset comparisons, fragmented funds, simulated contention");
    }
}
