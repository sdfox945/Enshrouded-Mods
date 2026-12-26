using EmbervaleProvisions;
using Kiln;
using System.Numerics;

internal static class EngineeringChecks
{
    private static byte[] Encode(View data)
    {
        var writer = new NetWriter();
        data.Encode(writer);
        return writer.ToArray();
    }

    private static View Decode(byte[] packet)
    {
        var reader = new NetReader(packet);
        return View.Decode(ref reader);
    }

    private static bool Refused(byte[] packet, bool request = false)
    {
        var reader = new NetReader(packet);
        try
        {
            if (request) Request.Decode(ref reader);
            else View.Decode(ref reader);
            return false;
        }
        catch (NetFormatException) { return true; }
    }

    public static void Run(Action<string, bool> check)
    {
        var a = Preview.Example(192, 24, true);
        var b = Decode(Encode(a with { Ticket = 456, Sequence = 41 }));
        var receipt = b.ForRead(a, a.Ticket);
        byte[] bytes = Encode(receipt);
        check("v7 exact background receipt 24 bytes", Request.ChannelVersion == "7" && bytes.Length == 24);
        var decoded = Decode(bytes);
        var localized = a with { Notice = "Previous result", Consumed = true,
            Items = a.Items.Select(i => i with { Benefits = "Local" }).ToArray() };
        var frame = decoded.Resolve(localized);
        check("matching ticket keeps localized rows and clears stale notices", frame is { Consumed: false, Notice: "", Sequence: 41, Ticket: 456 }
            && ReferenceEquals(frame.Items, localized.Items) && frame.Items[^1].Benefits == "Local");
        check("receipt cannot be applied twice or on another base", decoded.Resolve(frame) is null &&
            decoded.Resolve(null) is null && decoded.Resolve(a with { Ticket = 299 }) is null &&
            decoded.Resolve(a with { Storage = ReserveState.Unverified }) is null);
        check("full refresh on open, manual refresh or lost packet", b.ForRead(null,0)==b &&
            b.ForRead(a,0)==b && b.ForRead(a,453)==b);
        check("truncated or padded compact response refused", Refused(bytes[..^1]) && Refused([..bytes,0]));
        check("self-referencing receipt refused", Refused(Encode(receipt with { BaseTicket = receipt.Ticket })));
        foreach (var state in Enum.GetValues<ReserveState>())
            if (state != ReserveState.Ready)
                check("blocked response always complete "+state,
                    (b with { Storage = state }).ForRead(a with { Storage = state },a.Ticket).BaseTicket==0);
        var changed = b.Items.ToArray();
        changed[^1] = changed[^1] with { Identity = changed[^1].Identity + 1 };
        foreach (var (reason, view) in new (string, View)[] {
            ("last row identity", b with { Items=changed }),
            ("quantity", b with { Items=[b.Items[0] with { Count=5 }, .. b.Items[1..]] }),
            ("gear",b with { CanDeposit=false }),
            ("holder",b with { ReserveStatus="Withdraw only" }),
            ("timer",b with { Buffs=[b.Buffs[0] with { Seconds=631 }] }),
            ("effect permission",b with { Buffs=[b.Buffs[0] with { Dismissible=false }] }),
            ("ownership",b with { Armed=false }),
            ("favorite count",b with { Favorites=[b.Favorites[0] with { Count=1 },b.Favorites[1]] }),
            ("saved order",b with { Loadouts=b.Loadouts.Reverse().ToArray() }),
            ("meal ingredient",b with { Ingredients=[[1u],b.Ingredients![1]] }),
            ("repeat",b with { Repeat=b.Repeat.Reverse().ToArray() }),
            ("notification",b with { Notice="Blocked" }),
            ("mutation",b with { Consumed=true }),
            ("migration",b with { CanImport=true }) })
            check("real change requires full snapshot: "+reason,view.ForRead(a,a.Ticket).BaseTicket==0);

        byte[] RequestBytes(Operation operation)
        {
            var writer = new NetWriter();
            new Request(77, 43, operation).Encode(writer);
            return writer.ToArray();
        }
        foreach (int retired in new[]{3,6,7,15,16,17,18,99,-1})
            check("unavailable wire command rejected "+retired, Refused(RequestBytes((Operation)retired),true));
        byte[] req = RequestBytes(Operation.Use);
        int pad=(4-req.Length%4)%4;
        check("request transport accepts only the required zero padding",!Refused([..req,..new byte[pad]],true) &&
            Refused([..req,0,0,0,0],true) && Refused([..req,12],true));
        var guard = new VisitGuard();
        check("read and writes share a sequence floor", guard.AcceptRead(15) && !guard.AcceptRead(15) && !guard.AcceptRead(14));
        guard.Issue(77);
        check("stale visit cannot poison current sequence", !guard.Take(1,long.MaxValue) && !guard.Take(77,15) &&
            guard.Take(77,16) && !guard.Take(77,17));
        var clock = new ScreenRequests();
        clock.TryBegin(Operation.Read,0,out long start);
        clock.Reset();
        clock.TryBegin(Operation.Read,1,out long next);
        check("old reply cannot replace fresh ticket", !clock.Complete(start,333,2) &&
            clock.Expects(next) && clock.Complete(next,34,3) && !clock.Complete(next,34,4));

        var model = new Presentation();
        var names = Enumerable.Range(1,7).Select(i=>"Recipe "+i).ToArray();
        var menus = a with { Loadouts=names, Ingredients=names.Select(_=>new uint[]{a.Items[0].Id}).ToArray() };
        model.Accept(menus,0);
        model.Change(Panel.Meals);
        model.Recipe=5;
        model.Accept(menus with { Loadouts=["First",..names], Ingredients=[[],..menus.Ingredients!] },1);
        check("insert keeps selected meal visible on next page",model.Recipe==6 && model.MealPage==1 &&
            model.Meal(2)?.Name==names[5]);
        model.Accept(menus,2);
        check("removal restores previous page and selection",model.Recipe==5 && model.MealPage==0);
        model.Selected = 4;
        model.Accept(b,3);
        check("unchanged selection survives reserialization",model.Selected==4);
        changed = b.Items.ToArray();
        changed[4]=changed[4] with { Identity=123456 };
        model.Accept(b with { Items=changed },4);
        check("same slot and counts with replaced stack invalidates selection",model.Selected==-1);
        Stress(check);
    }

    private static void Stress(Action<string,bool> check)
    {
        const int seed = 162436;
        var rng = new Random(seed);
        var inbox = new HostMailbox<Request>();
        var accounts = new[] {new VisitGuard(), new VisitGuard()};
        int[] pack = [37,91], bag = [15,2];
        long serial=0;
        var ui = new Presentation();
        for (int pass=0;pass<4096;pass++)
        {
            int i=rng.Next(2), other=1-i;
            int otherPack=pack[other], otherBag=bag[other];
            long ticket=200+pass, seq=++serial;
            bool verified=rng.Next(5)!=0, worn=rng.Next(2)==0, deposit=rng.Next(2)==0;
            int n=rng.Next(1,9), before=pack[i]+bag[i];
            bool reconnect=rng.Next(9)==0;
            accounts[i].Issue(ticket);
            var op=deposit ? Operation.Deposit : Operation.Withdraw;
            var request=new Request(seq,ticket,op,Count:n);
            if (!inbox.Submit(request,op) || inbox.Submit(request,op)) throw new Exception($"queue seed {seed} pass {pass}");
            inbox.CancelRead();
            if (inbox.Take()!=request || inbox.Take()!=null || accounts[other].Take(ticket,seq))
                throw new Exception($"ownership seed {seed} pass {pass}");
            if (reconnect) accounts[i]=new VisitGuard();
            bool accepted=accounts[i].Take(ticket,seq);
            if (accepted==reconnect || accounts[i].Take(ticket,seq+1)) throw new Exception($"replay seed {seed} pass {pass}");
            int from=deposit ? pack[i]:bag[i], to=deposit ? bag[i]:pack[i];
            bool permitted=accepted && Policy.CanTransfer(verified,verified,worn,deposit) &&
                from>=n && Policy.Fits(to,n,100);
            if (permitted)
            {
                int delta=deposit?n:-n;
                pack[i]-=delta; bag[i]+=delta;
                if (!Policy.Conserved(from,to,deposit?pack[i]:bag[i],deposit?bag[i]:pack[i],n))
                    throw new Exception($"conservation seed {seed} pass {pass}");
            }
            if (pack[i]+bag[i]!=before || pack[other]!=otherPack || bag[other]!=otherBag ||
                permitted && (!verified || deposit && !worn || reconnect))
                throw new Exception($"isolation seed {seed} pass {pass}");
            var v=Preview.Example(3,2,worn) with { Ticket=ticket };
            ui.Accept(v,pass); ui.Selected=1; ui.Change(Panel.Name); ui.Name="Draft";
            ui.OpenBoard();ui.EditBoard(Command.Letter,3); ui.Drag.Begin(v,0,Vector2.One);
            ui.Release();
            if (ui.View!=null || ui.Name.Length>0 || ui.TypingBoard || ui.Stock.Count!=0 || ui.MealsList.Length!=0 ||
                ui.Drag.Source!=null || ui.Controls.Count!=0) throw new Exception($"release seed {seed} pass {pass}");
        }
        check("seed 162436, 4096 two-owner ticket, close, transfer and reconnect cycles",
            pack[0]+bag[0]==52 && pack[1]+bag[1]==93);
    }
}
