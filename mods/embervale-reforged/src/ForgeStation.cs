using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private const string StationKey="crucible-work";
    private readonly StationLocks _upgrading=new();
    private readonly Dictionary<EntityId,ObjectProtectionHandle> _guards = [];
    private long _nextGuards;
    private CrucibleSettings _validSchedule = new();
    private CrucibleSettings? _lastChecked;

    private static int TierOf(EntityId station) => !station.IsNone && Spawn.Available
        ? Crucibles.Tier(Spawn.Inspect(station)?.TemplateName) : 0;

    private static bool KnownMaterial(string name) =>
        Items.Lookup(name) is {IsGear:false, IsBlueprint:false, MaxStack:>1} item && item.Name==name;

    private CrucibleSettings Rules()
    {
        var candidate=_crucibleConfig.Value.Crucible;
        if (!ReferenceEquals(candidate,_lastChecked))
        {
            _lastChecked=candidate;
            try { candidate.Validate(KnownMaterial); _validSchedule=candidate; }
            catch (System.Text.Json.JsonException ex) { Log.Warn($"Using previous Crucible settings. {ex.Message}"); }
        }
        return _validSchedule;
    }

    private static StationOrder? Pending(EntityId station) =>
        Saves.WorldDataReady && EntityData.Available && EntityData.TryGet<StationOrder>(station,StationKey,out var work)
            ? work : null;

    private static string StationAccess(Player actor, EntityId station,bool bridge,bool anchor,StationOrder? order)
    {
        if (!Build.Available || !Saves.WorldDataReady || !EntityData.Available || !EntityData.IsPersistent(station) ||
            !Capabilities.Is("gameplay.objects") || !Capabilities.Is("gameplay.build_hooks"))
            return "Waiting for the host’s building and save services.";
        if (!Bases.MayBuildAvailable || Bases.Of(station) is not { } home || !Bases.MayBuild(actor,home).Allowed)
            return "You need permission to build in this base.";
        if (order!=null) return order.Paid ? "" : "Payment pending. Ask an admin to check the order.";
        if (!bridge || !Capabilities.Is("items.gear.upgrade")) return "Payment service unavailable. Check companion 0.4.0.";
        if (!anchor) return "Carry a tool, weapon or armor to authorize payment. You keep it.";
        return "";
    }

    private static FusionOffer FusionFor(Player actor,CrucibleSettings rules)
    {
        bool? researcher=null, recipe=null;
        try
        {
            if (Knowledge.Available)
            {
                researcher=WorldProgress.Survivors.FirstOrDefault(s=>
                    s.Id=="NPC_Workshop_ancientResearcher_LoraineCrim")?.RescuedFor(actor);
                // The actual Extern requirement on Prop_NPC_T7_Player_GemForge (game data 1326332).
                recipe=Knowledge.TryQuery(actor.Entity,new KnowledgeQuery(231132959,KnowledgeQueryType.Extern,KnowledgeCompare.Equals,0));
            }
        }
        catch (KilnUnavailableException) { }
        return new(rules.AllowFusion,researcher,recipe,rules.EnhanceDiscount,rules.RarityDiscount,
            rules.ReforgeDiscount,rules.GemDiscount,rules.FreeInsertion);
    }

    private static TierOffer Ascendant(ForgeStock stock,CrucibleSettings rules)
    {
        var sources=stock.ForFusion();
        var item=Items.Get(new ItemId(CrucibleSettings.ForgeItem));
        bool genuine=item is {IsGear:false,IsBlueprint:false,MaxStack:1,Name:CrucibleSettings.ForgeName} &&
            item.Guid==new Guid("ea1b8f80-93a8-413d-be5e-0bc3f77336ad");
        ForgeCost[] price=[
            sources.Cost(genuine ? CrucibleSettings.ForgeItem : 0,"Placeable Gem Forge",1),
            Cost(sources,CrucibleSettings.Celestium,rules.FusionBars),
            Cost(sources,CrucibleSettings.FinalEssence,rules.FusionEssence),
            Cost(sources,CrucibleSettings.Core,rules.FusionCores)];
        return new("Ascendant Crucible",10,50,Crucibles.Icon(11),price,
            price.All(c=>c.Enough) && sources.Plan(price).Length==0);
    }

    private static ForgeProgress Offers(int tier,CrucibleSettings rules,ForgeStock stock,string issue,bool paid,FusionOffer fusion)
    {
        var tiers=rules.Tiers.Select((r,i)=>{
            var costs=r.Materials.Select(p=>Cost(stock,p.Key,i==0 ? p.Value : CrucibleSettings.Scale(p.Value,rules.StationCost))).ToArray();
            return new TierOffer(r.Name,r.Flame,r.Cap,Crucibles.Icon(i+1),costs,
                i==tier && costs.All(c=>c.Enough) && stock.Plan(costs).Length==0);
        }).Append(Ascendant(stock,rules)).ToArray();
        var bands=rules.Bands.Select(b=>new Rate(b.From,b.To,Cost(stock,b.Metal,CrucibleSettings.Scale(b.Bars,rules.ReforgeMetal)),
            CrucibleSettings.Scale(b.Runes,rules.ReforgeRunes))).ToArray();
        return new(tier,rules.Enabled,rules.RequireFlame,tiers,bands,Cost(stock,CrucibleSettings.Rune,1),issue,paid,fusion);
    }

    private static ObjectProtectionHandle LockStation(EntityId station) =>
        Gameplay.ProtectObject(new ProtectedObject {Entity=station,Deny=GameplayActions.Break,AllowAdmins=false,Name="Crucible upgrade"});

    private void Guard(EntityId station)
    {
        if (_guards.TryGetValue(station,out var h) && h.Active) return;
        ReleaseGuard(station);
        _guards.Add(station,LockStation(station));
    }

    private void ReleaseGuard(EntityId station)
    {
        if (_guards.Remove(station,out var h)) h.Dispose();
    }

    private void ReleaseGuards()
    {
        foreach (var h in _guards.Values) h.Dispose();
        _guards.Clear();
    }

    private void RestoreGuards(long now)
    {
        if (now<_nextGuards || !Saves.WorldDataReady || !EntityData.Available ||
            !Capabilities.Is("gameplay.objects") || !Capabilities.Is("gameplay.build_hooks")) return;
        _nextGuards=now+2000;
        foreach (var station in _guards.Keys.ToArray())
            if (!_guards[station].Active || Pending(station)==null) ReleaseGuard(station);
        foreach (var station in EntityData.Entities)
            if (Pending(station) is { } work && work.From==TierOf(station)) Guard(station);
    }

    [Command("lootforge orders",Permission=CommandPermission.Admin,Description="Check unresolved Crucible receipts")]
    private string Orders()
    {
        if (!Saves.WorldDataReady || !EntityData.Available) return "Waiting for world saves.";
        var entries=EntityData.Entities.Select(Pending).OfType<StationOrder>()
            .Select(o=>$"{o.Id:N} · tier {o.From} · ticket {o.Ticket} · {o.Cost} · {(o.Paid ? "paid" : "check receipt")}").ToArray();
        return entries.Length==0 ? "No loaded Crucibles have pending orders." : string.Join("\n",entries);
    }

    // Recovery only for an existing unresolved intent. It cannot create an upgrade or debit stock.
    [Command("lootforge resolve",Permission=CommandPermission.Admin,Description="Reconcile an interrupted payment after checking its logged ticket")]
    private string ResolveOrder(string order,string outcome)
    {
        if (!Saves.WorldDataReady || !EntityData.Available || !Guid.TryParseExact(order,"N",out var id) ||
            outcome is not ("paid" or "declined")) return "Use lootforge resolve <order> paid|declined after checking the server log.";
        foreach (var station in EntityData.Entities.ToArray())
        {
            if (_upgrading.Contains(station) || Pending(station) is not {Paid:false} work ||
                work.Id!=id || TierOf(station)!=work.From) continue;
            if (outcome=="paid")
            {
                work.Paid=true;
                EntityData.Set(station,StationKey,work);
            }
            else
            {
                EntityData.Remove(station,StationKey);
                ReleaseGuard(station);
            }
            Log.Info($"Admin reconciled Crucible order {id:N} as {outcome}.");
            return "Order updated. Reopen this station.";
        }
        return "No matching interrupted order on a loaded station.";
    }

    private async Task UpgradeStation(Player actor,Session session,ForgeRequest request,InventoryContents inventory,ForgeStock stock)
    {
        int world=Volatile.Read(ref _forgeWorld);
        var player=actor.Entity;
        var station=session.Station.Id;
        var progress=session.View.Progress!;
        int tier=progress.Tier;
        if (!_upgrading.TryEnter(station)) return;
        async Task Report(string text)
        {
            await SettlePurchase(player,session,request,(false,text));
        }
        try
        {
            var work=Pending(station);
            var anchor=session.Rows.Select(row=>row.State).FirstOrDefault(state=>state is { HasEnhancementSlots:true,Level:>0 });
            var issue=StationAccess(actor,station,PaidReforge.Available,anchor!=null,work);
            if (issue.Length!=0 || progress.Paid!=(work?.Paid==true) || progress.StationReason(request.Target,session.View.Flame)!="" ||
                tier>=Crucibles.LastTier || request.Target!=tier+1 || work!=null && work.From!=tier ||
                Build.Prop(station) is not { } placed || placed.Template!=Crucibles.PropId(tier) || placed.ItemId!=Crucibles.Icon(tier))
            {
                await Report(issue.Length>0 ? issue : "The station changed. Review the current tier.");
                return;
            }
            Guard(station);
            if (work==null)
            {
                var costs=progress.Tiers[tier].Costs;
                if (tier==10)
                {
                    var fusion=FusionFor(actor,session.Rules);
                    if (fusion!=progress.Fusion || fusion.Issue(WorldProgress.FlameLevel??0)!="" ||
                        !ForgeRules.SamePrice(Ascendant(stock,session.Rules).Costs,costs) ||
                        stock.Sources[0].Count(CrucibleSettings.ForgeItem)<1)
                    {
                        await Report("Review fusion access and carry the Placeable Gem Forge in your backpack.");
                        return;
                    }
                    stock=stock.ForFusion();
                }
                costs=costs.Select(c=>stock.Cost(c.Item,c.Name,c.Needed) with {Standard=c.Standard}).ToArray();
                var payers=stock.Plan(costs);
                if (anchor==null || payers.Length==0 || !inventory.Slots.Any(s=>s.Ref==anchor.Item) ||
                    Items.GearOf(anchor.Item) is not { } current || !ForgeRules.SameGear(anchor,current))
                {
                    await Report("Your gear or materials changed. Review again.");
                    return;
                }
                work=new StationOrder {From=tier, Cost=string.Join(", ", costs.Select(c=>$"{c.Needed} {c.Name}"))};
                EntityData.Set(station,StationKey,work);
                if (!PaidReforge.TryStart(player,current,-1,costs,payers,out var ticket))
                {
                    EntityData.Remove(station,StationKey);
                    await Report("Payment could not start.");
                    return;
                }
                work.Ticket=ticket;
                EntityData.Set(station,StationKey,work);
                Log.Info($"Crucible order {work.Id:N}, tier {tier} to {tier+1}, payment ticket {ticket}, {work.Cost}.");
                var receipt=await Receipt(ticket);
                if (!SameForgeWorld(world)) return;
                if (!session.Station.IsAlive || Pending(station)?.Id!=work.Id)
                {
                    Log.Warn($"Check Crucible order {work.Id:N}, lost station during payment. Receipt {receipt}.");
                    return;
                }
                if (receipt==null || receipt.Status==0 && receipt.Exact!=1 || receipt.Status!=0 && receipt.Paid!=0)
                {
                    await Report("Payment outcome pending. Ask an admin to check the order.");
                    return;
                }
                if (receipt.Status!=0)
                {
                    EntityData.Remove(station,StationKey);
                    await Report("Payment declined. Check the station and materials.");
                    return;
                }
                if (!work.Settle(receipt.Status,receipt.Paid,receipt.Exact==1)) return;
                EntityData.Set(station,StationKey,work);
                Log.Info($"Crucible order {work.Id:N} paid.");
            }
            if (!work.Ready(TierOf(station),request.Target)) return;
            // If access changed during the native step the paid order stays on this station.
            if (!_sessions.TryGetValue(player,out var open) || !ReferenceEquals(open,session) ||
                !ValidVisit(player,session,Environment.TickCount64) ||
                Players.Find(player) is not { } buyer || StationAccess(buyer,station,true,true,work).Length>0 ||
                !ReferenceEquals(session.Rules,Rules()) || progress.RequireFlame &&
                (WorldProgress.FlameLevel??0)<progress.Tiers[tier].Flame)
            {
                await Report("Payment saved. Return with station access to finish installation.");
                return;
            }
            if (Build.Prop(station) is not { } live || live.Template!=placed.Template ||
                live.ItemId!=placed.ItemId || live.Position!=placed.Position || live.Rotation!=placed.Rotation)
            {
                await Report("Payment saved. Reopen the station to finish the upgrade.");
                return;
            }
            ReleaseGuard(station);

            // The template and UsedItem are both the tier. No pickup hook or return grant.
            // Change both in one synchronous server turn. Keep the original until placement succeeds.
            var options=new BuildOptions {Flags=BuildFlags.InBases | BuildFlags.RespectZones, Actor=player, Journal=false};
            var next=Build.PlaceProp(Crucibles.PropId(tier+1),
                placed.Position,placed.Rotation,Crucibles.Icon(tier+1),options);
            if (next.IsNone)
            {
                await Report("Payment saved. Confirm again to finish placement for free.");
                return;
            }
            bool removed=false;
            try
            {
                if (Build.Prop(next) is { } added && added.ItemId==Crucibles.Icon(tier+1) && added.Template==Crucibles.PropId(tier+1))
                    removed=Build.RemoveProp(station,options);
            }
            finally
            {
                if (!removed && !Build.RemoveProp(next,new BuildOptions {Flags=BuildFlags.InBases,Journal=false}))
                {
                    work.Paid=false;
                    EntityData.Set(station,StationKey,work);
                    Log.Warn($"Check Crucible order {work.Id:N}. Replacement rollback refused.");
                }
            }
            if (!removed) { await Report("Placement interrupted. Check the station and review again."); return; }
            QueueCrucible(next);
            SendRefreshing(player,session);
            await Context.Scheduler.NextTick();
            if (!SameForgeWorld(world)) return;
            Log.Info($"Crucible order {work.Id:N} installed tier {tier+1}.");
            foreach (var (id,visit) in _sessions.Where(p=>p.Value.Station==session.Station).ToArray())
            {
                string text=tier==10 ? "Fusion complete. Ascendant benefits are active." : $"Upgraded to {progress.Tiers[tier].Title}.";
                Publish(id,next,visit.Token,text,success:id==player ? ForgeAction.Station : null);
            }
        }
        finally
        {
            if (SameForgeWorld(world))
            {
                _upgrading.Exit(station);
                if (session.Station.IsAlive && Pending(station)!=null) Guard(station);
                else ReleaseGuard(station);
            }
        }
    }
}

