using Kiln;
using Kiln.Registry;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod
{
    private sealed record LooseGem(EntityRef Holder,ItemInstanceRef Item,SlotId Slot,ulong Mark,GemEntry Entry);
    private sealed record WorkshopState(ForgeStock Stock,WorkshopQuote Quote,Guid Base,LooseGem[] Loose)
    {
        public bool Same(WorkshopState? previous) => previous!=null && Base==previous.Base &&
            Quote.Essences.SequenceEqual(previous.Quote.Essences) &&
            Quote with { Gems=previous.Quote.Gems,Essences=previous.Quote.Essences } == previous.Quote && Loose.SequenceEqual(previous.Loose);
    }

    // Two visitors can quote the same Magic Chest gem before either confirmation is delivered.
    private readonly Dictionary<ItemInstanceRef,Guid> _gemOrders = [];
    private readonly HashSet<EntityRef> _workingForges = [];
    private IDisposable? _forgeInputGuard;

    private void StopGemServices(bool reap=false)
    {
        if (reap) _retiredOrreryParts.AddRange(_workingForges);
        _workingForges.Clear();
        _gemOrders.Clear();
        DisposeLifecycle(Interlocked.Exchange(ref _forgeInputGuard,null),"Gem Forge input guard");
    }

    // Player-originated requests cannot use the private helper. Kiln code actions
    // bypass this input event, so vanilla forge interactions keep their own rules.
    private void GuardForgeInput(GemCraftingEvent input)
    {
        if (_gemOrders.Keys.Any(item=>item.Entity.Id==input.Carrier.Entity.Id || item.Entity.Id==input.Gem.Entity.Id) ||
            !input.Forge.IsNone && (_workingForges.Any(f=>f.Id==input.Forge) ||
            Spawn.Inspect(input.Forge)?.TemplateName?.StartsWith("Reforged_Gem_",StringComparison.Ordinal)==true))
            input.Cancel();
    }

    private static bool ProfileMatches(ForgeType expected)
    {
        if (!Capabilities.Is("kiln.gamedata")) return false;
        try
        {
            var template=Content.Templates.Get(expected.Template);
            return template!=null && template.GetNumber("ShroudForge.maxGemLevel")==expected.Cap &&
                Math.Abs(template.GetNumber("ShroudForge.craftingCostModifier")-expected.Modifier)<.00001 &&
                template.Get("ShroudForge.upgradeMaterial").Guid==Items.Get(new ItemId(expected.Material))?.Guid;
        }
        catch (Exception error) when (error is KeyNotFoundException or KilnUnavailableException or ArgumentException)
        {
            return false;
        }
    }

    private static readonly string[] Artisans =
        [Blacksmith,"NPC_Workshop_Hunter01","NPC_Workshop_Alchemist01"];

    private static (int Known,int Rescued) RescueState(Player actor)
    {
        int known=0,rescued=0;
        foreach(var npc in WorldProgress.Survivors)
        {
            int index=Array.IndexOf(Artisans,npc.Id);
            if (index<0 || npc.RescuedFor(actor) is not bool unlocked) continue;
            known |= 1<<index;
            if (unlocked) rescued |= 1<<index;
        }
        return (known,rescued);
    }

    private readonly Dictionary<string,(long Time,string Message)> _priceDiagnostics = [];
    private Rates? _reportedRates;
    private float? _reportedSalvage;

    private void RecordPriceIssue(string domain,string? error)
    {
        if (error==null)
        {
            if (_priceDiagnostics.Remove(domain)) Log.Info($"{domain} pricing is available again.");
            return;
        }
        long now=Environment.TickCount64;
        if (!_priceDiagnostics.TryGetValue(domain,out var previous) || previous.Message!=error || now-previous.Time>=60_000)
        {
            _priceDiagnostics[domain]=(now,error);
            Log.Warn($"{domain} pricing unavailable. {error} Retrying while the bench is open. No default price was used.");
        }
    }

#pragma warning disable KILNX031
    private (Rates? Enhancement,string EnhancementIssue,float? Salvage) ReadPrices()
    {
        double Balance(string name)
        {
            if (!RegistryViews.Available)
                throw new InvalidOperationException($"Registry views not ready for balance.{name} (number).");
            var table=RegistryViews.Find("balance") ??
                throw new InvalidOperationException($"Balance view missing while reading {name} (number).");
            if (!table[RegistryId.Game("balance")].TryGet<System.Text.Json.Nodes.JsonNode>(name,out var cell,out var reason))
                throw new InvalidOperationException($"balance[game:balance].{name} (number): {reason}");
            if (cell is System.Text.Json.Nodes.JsonValue node && node.TryGetValue<double>(out double number))
                return number;
            if (cell is System.Text.Json.Nodes.JsonValue whole)
            {
                if (whole.TryGetValue<long>(out long integer)) return integer;
                if (whole.TryGetValue<int>(out int small)) return small;
                if (whole.TryGetValue<float>(out float single)) return single;
            }
            throw new InvalidCastException($"balance[game:balance].{name} expected a numeric cell.");
        }

        Rates? rates=null;
        string issue="";
        try
        {
            if (!Settings.Available || !Settings.Ready)
                throw new InvalidOperationException("Settings not ready for perkCostFactor (number).");
            rates=Rates.Read(Balance,WorkshopNumbers.Number("Settings.perkCostFactor",Settings.Get("perkCostFactor")));
            RecordPriceIssue("Enhancement",null);
            if (rates!=_reportedRates)
            {
                _reportedRates=rates;
                Log.Info($"Enhancement prices ready. World perkCostFactor {rates.Factor:0.###}. Balance source game:balance.");
            }
        }
        catch (Exception error) when (PriceReadFailed(error))
        {
            RecordPriceIssue("Enhancement",$"{error.GetType().Name}: {error.Message}");
            issue=!RegistryViews.Available || !Settings.Available || !Settings.Ready
                ? "The host is loading enhancement prices. This bench will refresh automatically."
                : "The host could not read its enhancement prices. Ask the host to check the Reforged log.";
        }

        float? salvage=null;
        try
        {
            salvage=WorkshopNumbers.Checked("balance.gemSalvage",Balance("gemSalvage"));
            RecordPriceIssue("Gem recycling",null);
            if (salvage!=_reportedSalvage)
            {
                _reportedSalvage=salvage;
                Log.Info($"Gem recycling prices ready. Native salvage factor {salvage:0.###}. Balance source game:balance.");
            }
        }
        catch (Exception error) when (PriceReadFailed(error))
        {
            RecordPriceIssue("Gem recycling",$"{error.GetType().Name}: {error.Message}");
        }
        return (rates,issue,salvage);
    }

    private static bool PriceReadFailed(Exception error) => error is InvalidCastException or KeyNotFoundException
        or KilnUnavailableException or ArgumentException or InvalidOperationException or OverflowException;
#pragma warning restore KILNX031

    private static (Guid Base,string Issue) GemAccess(Player actor,EntityId station)
    {
        if (!Capabilities.Is("gems.read") || !Capabilities.Is("gems.craft") ||
            !Capabilities.Is("spawn.world") || !Capabilities.Is("spawn.destroy") ||
            !Bases.Available || !BaseMembers.Available) return (Guid.Empty,"Waiting for the host’s forge service.");
        var home=Bases.Of(station);
        if (home==null || Bases.Of(actor.Entity)?.Id!=home.Id || !actor.PermissionsKnown ||
            !actor.Can(PlayerPermissions.AccessInventories) || BaseMembers.Of(home)?.Has(actor.SteamId)==false)
            return (Guid.Empty,"You need inventory access in this base.");
        return (home.Id.Value,"");
    }

    private WorkshopState WorkshopFor(Player actor,EntityId station,InventoryContents inventory,
        CrucibleSettings rules,int tier,int flame)
    {
        var loose=new List<LooseGem>();
        (Guid Base,string Issue) access;
        try { access=GemAccess(actor,station); }
        catch (KilnUnavailableException) { access=(Guid.Empty,"Waiting for the host’s forge service."); }
        (int Known,int Rescued) rescue;
        try { rescue=RescueState(actor); }
        catch (KilnUnavailableException) { rescue=(0,0); }
        var limits=GemProgression.Create(rules,tier,flame,rescue.Known,rescue.Rescued);
        string issue=limits.Lock.Length>0 ? limits.Lock : access.Issue;
        bool payers=Capabilities.Is("gems.payers");
        void ReadGems(EntityId owner,InventoryContents contents)
        {
            bool stored=owner!=actor.Entity;
            if (issue.Length>0 || stored && !payers) return;
            foreach(var slot in contents.Slots)
            {
                if (loose.Count>=MaxRows) break;
                if (slot.IsEmpty || slot.Ref.IsNone || slot.Level<1 || slot.Count!=1 ||
                    Items.Get(slot.Item) is not { Category:ItemCategory.WeaponGem, IsBlueprint:false } definition ||
                    !stored && slot.Category!=InventoryCategory.Generic) continue;
                var key=new GearKey(slot.ItemEntity.Value,slot.Ref.Entity.Serial,slot.Item.Value);
                var entry=new GemEntry(key,slot.DisplayName,slot.Level,slot.Rarity??ItemRarity.Common,stored,loose.Count+1,definition.LevelMax);
                loose.Add(new(EntityRef.Of(owner),slot.Ref,slot.Slot,slot.MoveMark,entry));
            }
        }
        var stock=ReadStock(actor,station,inventory,rules,ReadGems);
        var (rates,enhancementIssue,salvage)=ReadPrices();
        ForgeCost Unit(uint id) => stock.Cost(id,Items.Get(new ItemId(id))?.DisplayName??"Unavailable material",1);
        var essences=GemProgression.EssenceIds.Select(id=>{
            var cost=Unit(id);
            return payers ? cost : cost with {Held=cost.Held-cost.Stored,Stored=0};
        }).ToArray();
        var quote=new WorkshopQuote(rescue.Known,rescue.Rescued,rates,
            PaidReforge.EnhancementAvailable && Capabilities.Is("items.gear.upgrade"),
            Unit(1101501148),Unit(2835143812),limits,essences,salvage,
            inventory.FreeSlots()>0,issue,loose.Select(g=>g.Entry).ToArray(),enhancementIssue);
        return new(stock,quote,access.Base,loose.ToArray());
    }

    private async Task<(bool Ok,string Text)> WorkshopPurchase(Player player,Session session,ForgeRequest request,
        WorkshopState now,InventoryContents inventory)
    {
        const string stale="The gem or station changed before payment.";
        if (session.Workshop is not { } previous || (uint)request.Row>=session.View.Gear.Length)
            return (false,"The purchase quote expired.");
        var row=session.View.Gear[request.Row];
        var action=request.Action;
        if (row.Inspection!=EnhancementInspection.Existing)
            return (false,action==ForgeAction.Enhance ? now.Quote.Reason(row,action) :
                "This equipment is available for enhancement inspection only.");
        int target=request.Target;
        int oldTarget=target;
        var q=now.Quote;
        if (action==ForgeAction.Socket)
        {
            if ((uint)target>=previous.Loose.Length) return (false,"Choose a gem first.");
            var expected=previous.Loose[target];
            target=Array.FindIndex(now.Loose,g=>SameLoose(g,expected));
            if (target<0) return (false,"The gem to insert moved or changed.");
        }

        if (q.Reason(row,action) is { Length:>0 } denied) return (false,denied);
        if (action==ForgeAction.Socket && q.InsertionIssue(target) is { Length:>0 } insertionIssue)
            return (false,insertionIssue);
        if (!ForgeRules.SamePrice(previous.Quote.Price(row,action,oldTarget),q.Price(row,action,target)) ||
            action==ForgeAction.Recycle && (previous.Quote.Yield(row.GemLevel)!=q.Yield(row.GemLevel) ||
                previous.Quote.Material(row.GemLevel).Item!=q.Material(row.GemLevel).Item) ||
            action==ForgeAction.Improve && !SameGemSteps(previous.Quote,q,row.GemLevel,target))
            return (false,"The price or return changed. Review the updated materials.");
        if (!q.Payable(row,action,target))
            return (false,"The selected target is unavailable or there are insufficient materials.");

        ItemInstanceRef item;
        var holder=EntityId.None;
        LooseGem? source=null;
        if (row.Loose)
        {
            if (action is not (ForgeAction.Improve or ForgeAction.Recycle)) return (false,stale);
            int looseIndex=request.Row-session.Rows.Length;
            if ((uint)looseIndex>=previous.Loose.Length) return (false,"The loose gem quote expired.");
            var expected=previous.Loose[looseIndex];
            source=now.Loose.FirstOrDefault(g=>SameLoose(g,expected));
            if (source==null || !source.Holder.IsAlive) return (false,"The loose gem moved or changed.");
            item=source.Item;
            if (source.Entry.Stored) holder=source.Holder.Id;
        }
        else
        {
            var gear=session.Rows[request.Row];
            if (gear.State is not { } expectedGear) return (false,"The equipment changed. Select it again.");
            item=expectedGear.Item;
            if (!inventory.Slots.Any(s=>s.Ref==item && s.Slot==gear.Slot && s.MoveMark==gear.MoveMark &&
                s.Category is InventoryCategory.Generic or InventoryCategory.Equipment))
                return (false,"The equipment moved. Select it again.");
            if (Items.GearOf(item) is not { } current || !ForgeRules.SameGear(expectedGear,current))
                return (false,"The equipment's level, rarity or enhancements changed.");
            if (Socket(current)!=gear.Socket) return (false,"The equipment's socket changed.");
            if (action==ForgeAction.Enhance)
            {
                var price=q.Enhance(row,target);
                var payers=now.Stock.Plan(price);
                if (payers.Length==0) return (false,"The Runes cannot be drawn from the current inventories.");
                // Pass the live gear, including its newest durability, to the native transaction.
                if (!PaidReforge.TryStart(player.Entity,current,256+target,price,payers,out var ticket))
                    return (false,"Enhancement refused. Check the equipment and materials.");
                var receipt=await Receipt(ticket);
                if (receipt is { Status:0, Exact:1 } && receipt.Before==row.Level && receipt.Slots==row.Slots &&
                    receipt.Unlocked==target && receipt.After==row.Base+target)
                    return (true,$"{row.Name} enhanced to level {receipt.After}.");
                if (receipt is { Paid:0, Status:not 0 }) return (false,"Enhancement refused. Check the equipment and materials.");
                Log.Warn($"Unexpected enhancement receipt for ticket {ticket}: {receipt}");
                return (false,"Check your equipment and payment with the host before trying again.");
            }
        }
        if (now.Base==Guid.Empty || !Capabilities.Is("gems.craft") ||
            World.Position(session.Station.Id) is not { } position) return (false,stale);
        _forgeInputGuard ??= Events.On<GemCraftingEvent>(GuardForgeInput);
        var chosen=action==ForgeAction.Socket ? now.Loose[target] : null;
        if (chosen?.Entry.Stored==true) holder=chosen.Holder.Id;
        bool free=action==ForgeAction.Socket && q.Progress.FreeInsertion;
        var profile=q.Progress.Profile(chosen?.Entry.Level ?? row.GemLevel,action);
        if (action!=ForgeAction.Improve && !ProfileMatches(profile))
        {
            Log.Warn($"Regional forge unavailable or changed for cap {profile.Cap} and factor {profile.Modifier}.");
            return (false,"The host could not verify this regional forge. No payment was submitted.");
        }
        var options=new GemCraftOptions { GemHolder=holder,Cost=free ? GemCost.Free : null,
            PayFrom=!free && now.Stock.Base!=Guid.Empty && Capabilities.Is("gems.payers") &&
                action is ForgeAction.Socket or ForgeAction.Improve ? GemPayer.PlayerThenBaseStorage : GemPayer.Player };
        var subject=chosen?.Item ?? item;
        if (_gemOrders.ContainsKey(item) || _gemOrders.ContainsKey(subject))
            return (false,"This gem or equipment is already in use. Review again.");
        if (action==ForgeAction.Improve)
            return await ImproveGem(player,session,request,now,row,item,holder,source);
        _gemOrders[item]=session.Token;
        _gemOrders[subject]=session.Token;
        int world=Volatile.Read(ref _forgeWorld);
        GemCraftResult result;
        EntityRef forge=default;
        try
        {
            var spawned=Spawn.TryEntity(profile.Template,position,0,
                new SpawnOptions {Tag=ModId+":gem-service", Flags=SpawnFlags.Transient});
            if (!spawned.Ok) return (false,"Regional forge unavailable. Check the host package.");
            forge=spawned.Entity;
            _workingForges.Add(forge);
            if (!forge.IsAlive || Bases.Of(forge.Id)?.Id.Value!=now.Base ||
                !session.Station.IsAlive || TierOf(session.Station.Id)!=q.Progress.Tier)
                return (false,stale);
            result=await (action switch {
                ForgeAction.Socket=>Gems.Socket(player.Entity,item,chosen!.Item,forge.Id,options),
                ForgeAction.Extract=>Gems.Unsocket(player.Entity,item,forge.Id,options),
                ForgeAction.Recycle=>Gems.Recycle(player.Entity,item,forge.Id,options),
                _=>throw new InvalidOperationException("Unknown forge action")
            });
        }
        finally
        {
            if (SameForgeWorld(world))
            {
                ReleaseGem(subject,session.Token);
                ReleaseGem(item,session.Token);
                RetireGemForge(forge);
            }
        }
        if (!result.Ok) return (false,$"Gem Forge refused the action. {result.Reason?.Replace("Shroud Forge","Gem Forge")}");
        if (action==ForgeAction.Recycle && !row.Loose && result.Carrier.Entity.Id!=item.Entity.Id)
        {
            Log.Warn($"Recycling reported success for a different carrier. {result}");
            return (false,"Gem recycling reported success. Check the carrier and Essence with the host.");
        }
        var cost=q.Price(row,action,target).FirstOrDefault();
        if (cost==null && result.Paid.Count!=0 || cost!=null && (result.Paid.Item.Value!=cost.Item || result.Paid.Count!=cost.Needed) ||
            action==ForgeAction.Recycle && (result.Received.Item.Value!=q.Material(row.GemLevel).Item || result.Received.Count!=q.Yield(row.GemLevel)))
        {
            Log.Warn($"Forge receipt differs from preview for {action}: paid {result.Paid}, received {result.Received}.");
            return (true,"Forge action completed. Check the material totals with your host.");
        }
        return (true,action switch {
            ForgeAction.Socket=>$"{chosen!.Entry.Name} socketed into {row.Name}.",
            ForgeAction.Extract=>$"{row.GemName} returned to your backpack.",
            _=>$"{row.GemName} recycled for {result.Received.Count} {q.Material(row.GemLevel).Name}."
        });
    }

    private static bool SameLoose(LooseGem candidate,LooseGem expected) =>
        candidate.Item==expected.Item && candidate.Holder==expected.Holder && candidate.Slot==expected.Slot &&
        candidate.Mark==expected.Mark && candidate.Entry.Level==expected.Entry.Level;

    private static bool SameGemSteps(WorkshopQuote before,WorkshopQuote after,int level,int target)
    {
        if (target==0) target=level+1;
        if (target<=level || target>50) return false;
        for (int step=level;step<target;step++)
            if (before.Progress.Profile(step,ForgeAction.Improve)!=after.Progress.Profile(step,ForgeAction.Improve) ||
                !ForgeRules.SamePrice([before.UpgradeStep(step)],[after.UpgradeStep(step)])) return false;
        return true;
    }

    private void ReleaseGem(ItemInstanceRef item,Guid order)
    {
        if (_gemOrders.TryGetValue(item,out var owner) && owner==order) _gemOrders.Remove(item);
    }

    private void RetireGemForge(EntityRef forge)
    {
        if (!_workingForges.Remove(forge)) return;
        try
        {
            if (!forge.IsAlive || Spawn.DestroyIfAlive(forge)) return;
        }
        catch (KilnUnavailableException) { }
        _retiredOrreryParts.Add(forge);
    }

    private async Task<(bool Ok,string Text)> ImproveGem(Player player,Session session,ForgeRequest request,
        WorkshopState initial,ForgeGear row,ItemInstanceRef item,EntityId holder,LooseGem? loose)
    {
        int world=Volatile.Read(ref _forgeWorld);
        int first=row.GemLevel;
        int target=request.Target==0 ? first+1 : request.Target;
        var quote=initial.Quote;
        int total=target-first;
        var profiles=Enumerable.Range(first,total).Select(level=>quote.Progress.Profile(level,ForgeAction.Improve));
        if (profiles.Distinct().Any(profile=>!ProfileMatches(profile)))
            return (false,"The host could not verify every regional Gem Forge. No payment was submitted.");
        var gear=row.Loose ? null : session.Rows[request.Row];
        var actorId=player.Entity;
        var paid=new GemUpgradeReceipt(first,target,row.GemName??row.Name);
        var locked=new HashSet<ItemInstanceRef> { item };
        _gemOrders[item]=session.Token;
        EntityRef forge=default;
        ForgeType? active=null;
        ItemInstanceRef receiptGem=default;
        string stop="";
        bool awaitingReceipt=false;
        int pendingReads=0;
        bool reportedProjectionLag=false;
        try
        {
            while (paid.Level<target && SameForgeWorld(world))
            {
                if (!_sessions.TryGetValue(actorId,out var visit) || !ReferenceEquals(visit,session) ||
                    !ValidVisit(actorId,session,Environment.TickCount64) || TierOf(session.Station.Id)!=quote.Progress.Tier ||
                    _upgrading.Contains(session.Station.Id) ||
                    Players.Find(actorId) is not { } actor || Items.Read(actorId) is not { Initialized:true } bag ||
                    World.Position(session.Station.Id) is not { } position)
                {
                    stop="The Crucible visit ended.";
                    break;
                }
                RefreshCrucibleSettings();
                if (!ReferenceEquals(Rules(),session.Rules) || (WorldProgress.FlameLevel??0)!=session.View.Flame)
                {
                    stop="The world or Crucible requirements changed.";
                    break;
                }

                var context=paid.Level==first ? initial :
                    WorkshopFor(actor,session.Station.Id,bag,session.Rules,quote.Progress.Tier,session.View.Flame);
                var current=context.Quote;
                var step=quote.UpgradeStep(paid.Level);
                var updated=row with { GemLevel=paid.Level };
                var fresh=current.UpgradeStep(paid.Level);
                if (context.Base!=initial.Base || current.Progress!=quote.Progress || fresh.Item!=step.Item ||
                    fresh.Needed!=step.Needed || !current.Payable(updated,ForgeAction.Improve,paid.Level+1))
                {
                    stop="Available materials, pricing or access changed.";
                    break;
                }

                GemStepRead readback;
                if (loose!=null)
                {
                    var source=context.Loose.FirstOrDefault(g=>g.Item==item && g.Holder==loose.Holder &&
                        g.Slot==loose.Slot);
                    if (source==null)
                    {
                        stop="The original loose gem is no longer in its authorized holder and slot.";
                        break;
                    }
                    // Gems.Upgrade judges the Level attribute. InventorySlot.Level
                    // reads ItemState.itemLevelUi, which can still show the old
                    // level after the successful receipt.
                    int? level=Items.GearOf(source.Item)?.Level;
                    readback=GemUpgradeReadback.Check(loose.Mark,source.Mark,source.Entry.Level,level,paid.Level,paid.Level!=first);
                    if (!reportedProjectionLag && readback==GemStepRead.Ready && source.Entry.Level!=paid.Level)
                    {
                        reportedProjectionLag=true;
                        Log.Info($"Gem Forge sequence reconciled live level {level} while inventory showed {source.Entry.Level}.");
                    }
                }
                else
                {
                    var slot=gear==null ? null : bag.Slots.FirstOrDefault(s=>s.Ref==item && s.Slot==gear.Slot);
                    if (gear?.State is not { } expectedGear || slot==null ||
                    Items.GearOf(item) is not { } equipment || !ForgeRules.SameGear(expectedGear,equipment) ||
                        Socket(equipment) is not { } socket || socket.Gem.Value!=row.Gem)
                    {
                        stop="The socket or its equipment changed.";
                        break;
                    }
                    readback=GemUpgradeReadback.Check(gear.MoveMark,slot.MoveMark,socket.Level,null,paid.Level,paid.Level!=first);
                }
                if (readback==GemStepRead.Pending && pendingReads++<GemUpgradeReadback.MaxPendingReads)
                {
                    await Context.Scheduler.NextTick();
                    continue;
                }
                if (readback!=GemStepRead.Ready)
                {
                    stop=readback switch {
                        GemStepRead.MovementChanged => "The gem or equipment moved during the order.",
                        GemStepRead.LevelChanged => "The gem level changed outside this order.",
                        _ => "The inventory did not confirm the last upgrade in time. Check the gem and materials."
                    };
                    break;
                }

                var profile=current.Progress.Profile(paid.Level,ForgeAction.Improve);
                if (active!=profile || !forge.IsAlive)
                {
                    RetireGemForge(forge);
                    forge=default;
                    if (!ProfileMatches(profile))
                    {
                        stop="The host could not verify the next regional Gem Forge.";
                        break;
                    }
                    var spawned=Spawn.TryEntity(profile.Template,position,0,
                        new SpawnOptions { Tag=ModId+":gem-service",Flags=SpawnFlags.Transient });
                    if (!spawned.Ok)
                    {
                        stop="The regional Gem Forge could not be created.";
                        break;
                    }
                    forge=spawned.Entity;
                    _workingForges.Add(forge);
                    active=profile;
                }
                if (!forge.IsAlive || Bases.Of(forge.Id)?.Id.Value!=context.Base)
                {
                    stop="The regional Gem Forge is no longer in the authorized base.";
                    break;
                }

                var options=new GemCraftOptions { GemHolder=holder,
                    PayFrom=context.Stock.Base!=Guid.Empty && Capabilities.Is("gems.payers")
                        ? GemPayer.PlayerThenBaseStorage : GemPayer.Player };
                awaitingReceipt=true;
                var result=await Gems.Upgrade(actorId,item,forge.Id,options);
                if (!SameForgeWorld(world)) break;
                awaitingReceipt=false;
                if (!result.Ok && result.Paid.Count==0 && result.LevelAfter<=paid.Level)
                {
                    stop="The native Gem Forge refused the next upgrade.";
                    break;
                }
                // The native receipt may omit a serial for a gem in a chest or a socket.
                // Match its entity and type here; re-resolve the complete stamped ref before each step.
                bool SameReceiptItem(ItemInstanceRef prior, ItemInstanceRef found) =>
                    prior.Entity.Id==found.Entity.Id && (prior.Entity.Serial==0 || found.Entity.Serial==0 ||
                        prior.Entity.Serial==found.Entity.Serial);
                bool identity=!result.Gem.IsNone && result.Gem.Item.Value==row.Gem &&
                    (loose!=null ? SameReceiptItem(item,result.Gem) :
                        SameReceiptItem(item,result.Carrier) && (receiptGem.IsNone || SameReceiptItem(receiptGem,result.Gem)));
                if (!identity || result.Player!=actorId || result.Forge!=forge.Id ||
                    result.Action!=GemCraftAction.Upgrade || !result.Ok ||
                    !paid.Record(result.LevelBefore,result.LevelAfter,result.Paid.Item.Value,result.Paid.Count,step))
                {
                    Log.Warn($"Gem upgrade stopped after an unexpected native receipt. {result}");
                    stop="The last payment or upgrade could not be verified. Check the gem and materials before trying again.";
                    break;
                }
                if (receiptGem.IsNone || result.Gem.Entity.Serial!=0) receiptGem=result.Gem;
                pendingReads=0;
                if (_sessions.TryGetValue(actorId,out var owning) && ReferenceEquals(owning,session) &&
                    !_gemOrders.ContainsKey(result.Gem) && locked.Add(result.Gem)) _gemOrders[result.Gem]=session.Token;
                if (total>1 && paid.Level<target && _sessions.TryGetValue(actorId,out var open) && ReferenceEquals(open,session))
                    SendGemProgress(actorId,new(session.Token,session.View.Visit,paid.Level-first,total));
                if (paid.Level<target) await Context.Scheduler.NextTick();
            }
        }
        catch (Exception error)
        {
            Log.Warn($"Gem upgrade stopped after {paid.Level-first} verified steps. {error.Message}");
            stop=awaitingReceipt ? "The last payment could not be verified. Check the gem and materials before trying again."
                : "The next Gem Forge step became unavailable.";
        }
        finally
        {
            if (SameForgeWorld(world))
            {
                foreach (var subject in locked) ReleaseGem(subject,session.Token);
                RetireGemForge(forge);
            }
        }
        var text=paid.Summary(stop);
        Log.Info(text);
        return (paid.Level>first,text);
    }
}
