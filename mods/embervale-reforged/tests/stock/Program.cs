using Kiln;
using System.Runtime.InteropServices;

namespace EmbervaleReforged;

internal sealed record ForgeCost(uint Item,string Name,int Needed,int Held,int Stored=0)
{
    public ForgeCost Discount(int percent)=>this with {Needed=CrucibleSettings.Reduced(Needed,percent)};
    public bool Enough=>Item!=0 && Held>=Needed;
}

public sealed partial class EmbervaleReforgedMod
{
    private const string Iron=CrucibleSettings.Iron, Crystal="Material_T4_Fognest_Ressource", Runes=CrucibleSettings.Rune;
    private static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception(message);
    }
    public static void Main(string[] args)
    {
        var rules=new CrucibleSettings();
        var actor=new Player(new(1),777);
        var bag=new InventoryContents(new Slot(new(11),2));
        Items.All[3]=new(new Slot(new(11),5));
        Items.All[4]=new(new Slot(new(11),15),new Slot(new(13),30));
        Items.All[5]=new(new Slot(new(12),43),new Slot(new(11),77,new(151)));
        // Ordinary chest, production output, other player and another base.
        foreach(uint id in new uint[]{6,7,8,9}) Items.All[id]=new(new Slot(new(11),100));
        ForgeStock Live()=>ReadStock(actor,new(2),bag,rules);
        var stock=Live();
        rules.AllowMagicChests=false;
        Check(Live().Sources.Count==1,"Magic Chests disabled");
        rules.AllowMagicChests=true;
        var price=RarityPrice(stock,rules,22,ItemRarity.Epic);
        Check(price[0].Held==22 && price[0].Stored==20 && price[1].Stored==43 &&
            stock.Plan(price).SequenceEqual(new uint[]{1,3,4,5}),"combined stock and native order");
        var level=new[]{Cost(stock,Iron,5),Cost(stock,Runes,20)};
        Check(stock.Plan(level).SequenceEqual(new uint[]{1,3,4}),"combined reforge");
        Check(ReadStock(actor with {Access=false},new(2),bag,rules).Sources.Count==1 &&
            ReadStock(actor with {PermissionsKnown=false},new(2),bag,rules).Sources.Count==1 &&
            ReadStock(actor,new(9),bag,rules).Sources.Count==1,"permissions and unrelated base");
        BaseMembers.Membership=new(998);
        Check(Live().Sources.Count==1,"nonmember");
        BaseMembers.Membership=new(777);
        Check(stock.Same(Live()),"authorized owner");
        Items.All[5].Initialized=false;
        Check(!stock.Same(Live()) && !Cost(Live(),Crystal,1).Enough,"lost chest");
        Items.All[5].Initialized=true;
        Items.All.Remove(4);
        Check(!stock.Same(Live()) && !Cost(Live(),Runes,4).Enough,"removed chest");
        Bases.Available=false;
        Check(Cost(Live(),Iron,2).Enough && !Cost(Live(),Iron,3).Enough,"backpack fallback");
        Console.WriteLine("PASS simulated stock adapter, ordinary chest/output/player/base exclusions, membership, stale storage");
        if (args.Length==0) return;
        Check(!PaidReforge.Available,"absent companion");
        var host=NativeLibrary.Load(Path.GetFullPath(args[0]));
        var dll=NativeLibrary.Load(Path.GetFullPath(args[1]));
        var init=Marshal.GetDelegateForFunctionPointer<Start>(NativeLibrary.GetExport(host,"start_test"));
        var settle=Marshal.GetDelegateForFunctionPointer<Settle>(NativeLibrary.GetExport(host,"settle_test"));
        Check(init(dll)==1 && PaidReforge.Available,"native ABI handshake");
        var item=new GearState(new(new(new(100),531)),new(1234),19,4,2);
        Check(PaidReforge.EnhancementAvailable,"enhancement ABI export");
        foreach(int target in new[]{0,24,260})
        {
            var cost=target==0?price:level;
            foreach(int status in new[]{8,9,0})
            {
                Check(PaidReforge.TryStart(actor.Entity,item,target,cost,stock.Plan(cost),out var ticket),"submit full order");
                Check(PaidReforge.TryRead(ticket)==null && settle(status)==1,"one pending ticket");
                var r=PaidReforge.TryRead(ticket)!;
                Check(r.Status==status && PaidReforge.TryRead(ticket)==null,"single settlement");
                if(status!=0) Check(r.Paid==0 && r.Exact==0 && r.After==19 && r.Slots==4,"no debit on refusal");
                else Check(r.Paid==cost.Sum(c=>c.Needed) && r.Exact==1 && r.Unlocked==(target==260?4:2) &&
                    r.After==(target==0?19:target==260?21:24) && r.Slots==(target==0?5:4),"exact native receipt");
            }
        }
        ForgeCost[] fusion=[new(3250908839,"Forge",1,1),new(2893592883,"Bars",5,5),
            new(2135602472,"Essence VII",25,25),new(1528590138,"Cores",3,3)];
        foreach(int status in new[]{8,0})
        {
            Check(PaidReforge.TryStart(actor.Entity,item,-1,fusion,[1,3],out var ticket),"submit fusion");
            Check(settle(status)==1,"fusion route");
            var receipt=PaidReforge.TryRead(ticket)!;
            Check(receipt.Status==status && receipt.After==19 && receipt.Paid==(status==0?34:0) &&
                receipt.Exact==(status==0?1:0) && PaidReforge.TryRead(ticket)==null,"fusion receipt once");
        }
        Console.WriteLine("PASS fusion payment-only order, four exact costs, player first, native refusal and single settlement");
        Console.WriteLine("PASS C# to packaged native DLL with simulated kiln.items, 4-source rarity and 3-source level and bulk enhancement, failed and successful receipts");
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Start(nint dll);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Settle(int status);
}
