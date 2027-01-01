using Kiln;

namespace EmbervaleReforged;

public sealed partial class EmbervaleReforgedMod : Mod
{
    private const string ModId = "embervale-reforged";
    private const string PropBlockName = "ember-crucible-1";
    private const string Blacksmith = "NPC_Workshop_Blacksmith01";
    private const uint BlacksmithWorkshop = 0x41bf48ce;
    private static readonly uint CrucibleRecipe=BlockIds.Fnv(BlockIds.Derive(Crucibles.ContentDomain,"recipe",PropBlockName));
    private const int MaxRows=160;
    private const int RangeMetres=4;
    private static readonly HashSet<string> ReforgeSlotNames =
    [
        "MeleeWeapon", "MidRangeWeapon", "RangeWeapon", "Shield", "Armour_Ring",
        "Tool", "Glider", "HookShot",
    ];

    private readonly Dictionary<EntityId, Session> _sessions = [];
    private readonly Dictionary<EntityId,Guid> _busy = [];
    private Dictionary<byte, string>? _slotNames;
    private NetChannel? _channel;

    public override void OnLoad()
    {
        RegisterLegacyPlacement();
        RegisterCrucibleSettings();
        RegisterCrucibleSettingsWindow();
        RegisterLocalCrucibleMenu();
        StartOrrery();

        if (!Network.Available)
        {
            Log.Warn("Ember Crucible networking is unavailable.");
            return;
        }

        Context.Tick.Pre += SweepForge;
        _forgeDispatchActive = true;
        _channel = Network.Channel(ModId + ":forge", "8", maxMessageBytes: 512 * 1024)
            .RegisterJson<ForgeRequest>(ReceiveForgeRequest, NetDirection.ToServer)
            .RegisterJson<ForgeView>((view, context) => ReceiveForgeView(view,context.Sender), NetDirection.ToClient)
            .RegisterJson<GemOrderProgress>((progress, context) => ReceiveBench(_incomingProgress,progress,context.Sender), NetDirection.ToClient)
            .RegisterJson<ForgeRefreshing>((phase, context) => ReceiveBench(_incomingRefreshing,phase,context.Sender), NetDirection.ToClient);
        if (Client.Available && Client.IsClient && Ui.Available)
            RegisterForgeWindow();
    }

    public override void OnUnload()
    {
        _forgeDispatchActive = false;
        Interlocked.Increment(ref _forgeWorld);
        StopGemServices(reap:true);
        StopOrrery();
        _localCrucibleMenu?.Dispose();
        _crucibleSettingsWindow?.Dispose();
        Context.Tick.Pre -= PollCrucibleSettings;
        Context.Tick.Pre -= SweepForge;
        _channel?.Dispose();
        ReleaseGuards();
        DisposeGearBench();
        _sessions.Clear();
        _busy.Clear();
    }

    [Command("lootforge", Description = "How to use the Ember Crucible")]
    private string Help() => "Craft the Ember Crucible with Oswald Anders, place it in your base, and interact with it to open the Gear Bench.";

    [Command("lootforge status", Description = "Check the Crucible recipe and the native payment module", Permission = CommandPermission.Admin)]
    private string Status()
    {
        var gameName = Items.Available ? Items.Get(new ItemId(Crucibles.Icon(1)))?.Name : null;
        var recipe = Content.Available ? Content.Recipes.Get(CrucibleRecipe) : null;
        var smith = Knowledge.Available ? Knowledge.FindNpc(Blacksmith) : null;
        var description = recipe is null ? "pending" : $"0x{recipe.Id:x8} registered";
        var workshop = smith?.Workshop == BlacksmithWorkshop ? "Oswald workshop matched" : "Oswald workshop unavailable";
        return $"Crucible item {gameName ?? "pending"}, recipe {description}, {workshop}, native reforge {PaidReforge.Available}.";
    }

    [Subscribe]
    private void OnCraft(CraftEvent craft)
    {
        if (craft.RecipeId != CrucibleRecipe || IsOswald(craft.Station))
            return;

        craft.Cancel();
        if (craft.ByPlayer && Chat.Available)
            Chat.Tell(craft.Operator, "Only Oswald Anders can craft the Ember Crucible.");
    }

    private static bool IsOswald(EntityId entity)
    {
        if (!entity.IsNone && Knowledge.Available && Knowledge.FindNpc(Blacksmith) is { NpcId: not 0 } oswald &&
            Capabilities.Is("kiln.creatures") && Villagers.Of(entity) is { NpcId: not 0 } crafter)
            return crafter.NpcId == oswald.NpcId;
        return IsTemplate(entity, Blacksmith);
    }

    [Subscribe]
    private void OnInteract(InteractionResultEvent interaction)
    {
        if (!interaction.Accepted || _channel is null || !Players.Available ||
            Players.Find(interaction.Guest) is not { InGame: true } ||
            !AtForge(interaction.Guest, interaction.Host))
            return;

        if (!_busy.ContainsKey(interaction.Guest))
            Publish(interaction.Guest, interaction.Host, Guid.Empty, "");
    }

    [Subscribe]
    private void OnPlayerLeft(PlayerLeftEvent change) => _sessions.Remove(change.Player.Entity);

    private static bool IsTemplate(EntityId entity, string name) =>
        !entity.IsNone && Spawn.Available && Spawn.Inspect(entity) is { } info &&
        string.Equals(info.TemplateName, name, StringComparison.OrdinalIgnoreCase);

    private static bool AtForge(EntityId player, EntityId station) =>
        TierOf(station)>0 && World.Available && World.Position(player) is { } playerPosition &&
        World.Position(station) is { } stationPosition && playerPosition.DistanceTo(stationPosition) <= RangeMetres;

    private long _sweepAfter;
    private void SweepForge(in TickInfo tick)
    {
        long now = Environment.TickCount64;
        if (Client.IsDedicatedServer || Client.IsHosting) RestoreGuards(now);
        if (_sessions.Count == 0 || now < _sweepAfter) return;
        _sweepAfter = now + 5000;
        foreach (var (id,session) in _sessions.ToArray())
        {
            if (_busy.ContainsKey(id) || ValidVisit(id,session,now)) continue;
            _sessions.Remove(id);
            if (Players.Available && Players.Find(id)?.Handle == session.Handle)
                SendView(id,ForgeView.Closed(session.Token,"The Crucible is no longer accessible."));
        }
    }

    [Subscribe]
    private void EndForgeWorld(ServerStoppingEvent _)
    {
        Interlocked.Increment(ref _forgeWorld);
        EndOrreryWorld();
        StopGemServices();
        _sessions.Clear();
        _busy.Clear();
        _priceDiagnostics.Clear();
        ResetNativeWorkshops();
        _reportedNativeGear.Clear();
        _lastRejection.Clear();
        _reportedRates=null;
        _reportedSalvage=null;
        ReleaseGuards();
        _upgrading.Clear();
        InvalidateLocalCruciblePage();
        _hostSettingsLoaded = false;
        _lastChecked=null;
        _validSchedule=new();
        _crucibleConfig.MaterialExists=null;
    }

    private static bool ValidVisit(EntityId player, Session session, long now)
    {
        var actor = Players.Available ? Players.Find(player) : null;
        return session.Lease.Live(now, actor is { InGame:true } && actor.Handle == session.Handle,
            actor is { IsDead:false }, session.Station.IsAlive && AtForge(player,session.Station.Id));
    }

    private async Task ExecuteRequest(EntityId player, ForgeRequest request, Session session)
    {
        if (request.Action == ForgeAction.Close)
        {
            _sessions.Remove(player);
            return;
        }
        if (request.Action==ForgeAction.Recover)
        {
            if (_busy.ContainsKey(player)) return;
            if (!ValidVisit(player,session,Environment.TickCount64))
            {
                _sessions.Remove(player);
                SendView(player,ForgeView.Closed(request.Token,"The Crucible is no longer accessible."));
                return;
            }
            if (request.Token==session.Token)
                Publish(player,session.Station.Id,session.Token,"The result could not be confirmed. Check your item and materials.");
            else
                SendView(player,session.View with {Open=false,Previous=request.Token,Refresh=false,Success=null});
            return;
        }
        if (_busy.ContainsKey(player)) return;
        if (request.Token!=session.Token)
        {
            if (request.Action==ForgeAction.Refresh || session.PreviousQuote is not { } prior ||
                request.Token!=prior.Token) return;
            if (!prior.View.Remap(session.View,request,out var updated))
            {
                Reject(player,session,request,"The item, price or requirements changed. Check the updated quote.");
                return;
            }
            if (!SameSources(prior,session,request,updated))
            {
                Reject(player,session,request,"The selected equipment or gem moved. Select it again.");
                return;
            }
            request=updated;
        }
        long now = Environment.TickCount64;
        if (!ValidVisit(player,session,now))
        {
            _sessions.Remove(player);
            SendView(player,ForgeView.Closed(session.Token,"The Crucible is no longer accessible."));
            return;
        }
        if (_upgrading.Contains(session.Station.Id))
        {
            if (request.Action!=ForgeAction.Refresh)
                Publish(player,session.Station.Id,session.Token,"Someone is upgrading this Crucible. Review again shortly.");
            return;
        }
        if (request.Action == ForgeAction.Refresh)
        {
            if (session.Lease.Renew(now)) Publish(player,session.Station.Id,session.Token,"",session);
            return;
        }
        if (session.View.Progress is not { } progress || !_busy.TryAdd(player,session.Token)) return;
        if (!Enum.IsDefined(request.Action))
        {
            _busy.Remove(player);
            return;
        }
        try
        {
            var station=session.Station.Id;
            bool gemOperation=WorkshopQuote.IsGem(request.Action);
            bool equipmentLevel=request.Action is ForgeAction.Rarity or ForgeAction.Reforge;
            RefreshCrucibleSettings();
            if (!Items.GearReadAvailable || Items.Status() is not {Catalog:true} ||
                Items.Read(player) is not {Initialized:true} inventory || Players.Find(player) is not { } actor ||
                TierOf(station)!=progress.Tier || !ReferenceEquals(session.Rules,Rules()) ||
                equipmentLevel && session.View.Character!=(Progression.Available ? Progression.Get(player)?.Level ?? 0 : 0) ||
                request.Action!=ForgeAction.Enhance && session.View.Flame!=(WorldProgress.FlameLevel ?? 0) ||
                !gemOperation && (session.View.Bridge!=PaidReforge.Available || !Capabilities.Is("items.gear.upgrade")))
            {
                Reject(player,session,request,"The station, character progression or host service changed. Check the updated quote.");
                return;
            }
            bool extended=request.Action==ForgeAction.Enhance || WorkshopQuote.IsGem(request.Action);
            var context=extended ? WorkshopFor(actor,station,inventory,session.Rules,progress.Tier,session.View.Flame) : null;
            var stock=context?.Stock ?? ReadStock(actor,station,inventory,session.Rules);
            if (request.Action==ForgeAction.Station)
            {
                await UpgradeStation(actor,session,request,inventory,stock);
                return;
            }
            if (context!=null)
            {
                var outcome=await WorkshopPurchase(actor,session,request,context,inventory);
                await SettlePurchase(player,session,request,outcome);
                return;
            }
            if (!ForgeRules.ValidRequest(request,session.Token,session.Rows.Length,session.Lease.ExpiresAt,now))
            {
                Reject(player,session,request,"The purchase quote expired.");
                return;
            }
            var row=session.Rows[request.Row];
            if (row.State is not { } expectedGear || !ForgeRules.Quoted(row.View,request) ||
                !inventory.Slots.Any(slot => slot.Ref==expectedGear.Item && slot.Slot==row.Slot &&
                    slot.MoveMark==row.MoveMark && slot.Category is InventoryCategory.Generic or InventoryCategory.Equipment) ||
                Items.GearOf(expectedGear.Item) is not { } current || !ForgeRules.SameGear(expectedGear,current) ||
                Socket(current)!=row.Socket)
            {
                Reject(player,session,request,"The equipment or its socket changed. Select it again.");
                return;
            }
            var result=await Purchase(player,current,row.View,request,stock,session.View,session.Rules);
            await SettlePurchase(player,session,request,result);
        }
        finally
        {
            if (_busy.TryGetValue(player,out var order) && order==session.Token) _busy.Remove(player);
        }
    }

    private async Task<(bool Ok,string Text)> Purchase(EntityId player,GearState gear,ForgeGear row,
        ForgeRequest request,ForgeStock stock,ForgeView view,CrucibleSettings rules)
    {
        bool raise=request.Action==ForgeAction.Rarity;
        int target=raise ? 0 : request.Target;
        var costs=view.Price(row,request.Action,target);
        if (raise && !ForgeRules.SamePrice(RarityPrice(stock,rules,gear.BaseLevel,gear.Rarity,view.Progress!.Tier),costs))
            return (false,"The rarity price changed. Review the updated materials.");
        costs=costs.Select(c=>stock.Cost(c.Item,c.Name,c.Needed) with {Standard=c.Standard}).ToArray();
        var payers = stock.Plan(costs);
        if (payers.Length == 0) return (false,"Check your backpack and connected Magic Chests.");
        string success = raise ? $"{row.Name} upgraded to {gear.Rarity+1}." : $"{row.Name} reforged to level {target}.";
        // Keep Kiln's managed upgrade events when the charge has a single source.
        if (raise && payers.Length == 1)
        {
            var step=new UpgradeStep();
            foreach (var c in costs) step.Cost.Add(Items.Get(new ItemId(c.Item))!.Name,c.Needed);
            var rule=new RarityUpgradeRule {Durability=DurabilityRule.KeepRatio, Socket=SocketRule.Keep,
                Steps={ [gear.Rarity+1]=step }};
            var result = await Items.UpgradeRarity(player,gear.Item,rule,
                new UpgradeOptions { PayFrom = new EntityId(payers[0]) });
            if (!result.Ok) return (false,$"Upgrade refused. {result.Reason}");
            if (result.After is { } after && after.Item == gear.Item && after.Rarity == gear.Rarity+1 &&
                after.Level == gear.Level && after.Unlocked == gear.Unlocked && after.Enhancements == gear.Enhancements+1 &&
                result.Paid.Count == costs.Length && costs.All(c => result.Paid.GetValueOrDefault(new(c.Item)) == c.Needed))
                return (true,success);
            Log.Warn($"Crucible: unexpected managed receipt for {gear.Item}.");
            return (false,"Unexpected result. Check equipment and materials before continuing.");
        }
        if (!PaidReforge.TryStart(player,gear,target,costs,payers,out var ticket))
            return (false,"Payment could not start. Check the installation and materials.");
        var receipt=await Receipt(ticket);
        if (receipt==null) return (false,"No receipt received. Check your equipment and materials.");
        if (receipt.Status==0 && receipt.Exact==1 && receipt.Before==gear.Level &&
            receipt.After==(raise ? gear.Level : target) && receipt.Slots==gear.Enhancements+(raise ? 1 : 0) &&
            receipt.Unlocked==gear.Unlocked) return (true,success);
        if (receipt.Paid!=0)
        {
            Log.Warn($"Crucible {ticket} for {player} returned an unexpected receipt {receipt}.");
            return (false,"Unexpected payment result. Contact the host.");
        }
        return (false,"The item or payment changed. Review the new price.");
    }

    private async Task<PaidReforge.Receipt?> Receipt(ulong ticket)
    {
        int world=Volatile.Read(ref _forgeWorld);
        long expires=Environment.TickCount64+15000;
        while (SameForgeWorld(world) && Environment.TickCount64<expires)
        {
            if (PaidReforge.TryRead(ticket) is { } receipt) return receipt;
            await Context.Scheduler.NextTick();
        }
        return null;
    }

    private string SlotName(ItemInfo? info)
    {
        if (_slotNames is null && GameTypes.Find("keen::EquipmentSlotType") is { } slots)
            _slotNames = slots.EnumValues.Where(entry => entry.Value is >= 0 and <= byte.MaxValue)
                .DistinctBy(entry => entry.Value).ToDictionary(entry => (byte)entry.Value, entry => entry.Name);
        return info is null ? "" : _slotNames?.GetValueOrDefault(info.EquipSlot) ?? "";
    }

    internal static bool SupportsReforge(string slot, string name) =>
        ReforgeSlotNames.Contains(slot) && !name.StartsWith("Armor_", StringComparison.OrdinalIgnoreCase)
            && !name.StartsWith("Armour_", StringComparison.OrdinalIgnoreCase);

    private static SocketedGem? Socket(GearState gear) =>
        gear.HasSocket && Capabilities.Is("gems.read") ? Gems.Socket(gear.Item) : null;

    private void Publish(EntityId player,EntityId station,Guid previous,string status,Session? refresh=null,
        ForgeAction? success=null)
    {
        if (!AtForge(player,station) || !Players.Available || Players.Find(player) is not { InGame:true, IsDead:false } actor)
        {
            _sessions.Remove(player);
            SendView(player,ForgeView.Closed(previous,status.Length>0 ? status : "The Crucible is no longer accessible."));
            return;
        }

        bool opening = previous == Guid.Empty;
        var visit = opening ? Guid.NewGuid() : _sessions[player].View.Visit;
        var lease = opening ? new ForgeLease(Environment.TickCount64) : _sessions[player].Lease;
        int character = Progression.Available ? Progression.Get(player)?.Level ?? 0 : 0;
        int flame = WorldProgress.FlameLevel ?? 0;
        var token = Guid.NewGuid();
        var stationRef = EntityRef.Of(station);
        bool bridge = PaidReforge.Available;
        bool canUpgrade = Capabilities.Is("items.gear.upgrade");
        // The dedicated server can report ready while the item catalog is still empty.
        // Do not cache unresolved IDs or present a zero-price quote during that interval.
        bool catalogReady = Capabilities.Is("kiln.items") && Items.Status() is { Catalog:true };
        if (!catalogReady || !Items.GearReadAvailable || Items.Read(player) is not { Initialized:true } inventory)
        {
            if (refresh?.View.Issue.Length > 0) return;
            var waiting = new ForgeView(token,previous,opening,status,character,flame,[],null,"",bridge,success,
                visit,catalogReady ? "Your inventory is unavailable. The Crucible will try again automatically."
                    : "The host is loading its items. Your gear and materials will appear when ready.");
            _sessions[player] = new(token,actor.Handle,stationRef,[],waiting,lease,new([],"",Guid.Empty),_validSchedule);
            SendView(player,waiting);
            return;
        }

        int tier=TierOf(station);
        if (tier==0) return;
        var rules=Rules();
        var workshop=WorkshopFor(actor,station,inventory,rules,tier,flame);
        var stock=workshop.Stock;
        var work=Pending(station);
        bool anchor=inventory.Slots.Any(s=>!s.IsEmpty && s.IsGear && s.Category is InventoryCategory.Equipment or InventoryCategory.Generic &&
            Items.GearOf(s.Ref) is { HasEnhancementSlots:true,Level:>0 });
        string access=StationAccess(actor,station,bridge,anchor,work);
        var fusion=FusionFor(actor,rules);
        bool stable=refresh?.View.Progress is { } old && old.Fusion==fusion && old.Tier==tier && old.StationIssue==access &&
            old.Paid==(work?.Paid==true) && ReferenceEquals(refresh.Rules,rules) && refresh.View.Bridge==bridge &&
            refresh.View.Character==character && refresh.View.Flame==flame && refresh.Stock.Same(stock);
        var progress=stable ? refresh!.View.Progress! : Offers(tier,rules,stock,access,work?.Paid==true,fusion);
        var targets=new Dictionary<(int,int),(int Safe,int Affordable)>();
        var rows = new List<GearRow>();
        foreach (var slot in inventory.Slots)
        {
            if (slot.IsEmpty || slot.ItemEntity.IsNone ||
                slot.Category is not (InventoryCategory.Generic or InventoryCategory.Equipment)) continue;
            var info=Items.Get(slot.Item);
            if (info?.Category==ItemCategory.WeaponGem) continue;
            int craftsmen=WorkshopCatalog.Craftsmen.GetValueOrDefault(slot.Item.Value);
            bool inspect=craftsmen==0 && slot.Count==1;
            if (!slot.IsGear && !inspect) continue;
            var state=Items.GearOf(slot.Ref);
            var cached=stable && rows.Count<refresh!.Rows.Length ? refresh.Rows[rows.Count] : null;
            if (inspect && InspectNativeEquipment(slot,info,state) is { } inspection)
            {
                ReportNativeInspection(inspection.View);
                if (cached!=null && cached.Slot==slot.Slot && cached.MoveMark==slot.MoveMark &&
                    cached.View.Perks is { } previousPerks && inspection.View.Perks is { } currentPerks &&
                    previousPerks.SequenceEqual(currentPerks) && cached.View.PerkRefs is { } previousRefs &&
                    previousRefs.SequenceEqual(inspection.View.PerkRefs!) &&
                    cached.View==inspection.View with {Perks=previousPerks,PerkRefs=previousRefs})
                    inspection=inspection with {View=cached.View};
                rows.Add(inspection);
                if (rows.Count>=MaxRows) break;
                continue;
            }
            if (!slot.IsGear || state==null) continue;

            var gem = Socket(state);
            bool read = state.HasSocket && Capabilities.Is("gems.read");
            bool equipped = slot.IsEquipped || state.IsEquipped;
            if (cached?.State is { } previousState && cached.View.Inspection==EnhancementInspection.Existing &&
                cached.Slot == slot.Slot && cached.MoveMark == slot.MoveMark && cached.Socket == gem &&
                cached.View.SocketRead == read && cached.View.Equipped == equipped && cached.View.Name == slot.DisplayName &&
                previousState.Durability == state.Durability && previousState.DurabilityMax == state.DurabilityMax &&
                cached.Service == canUpgrade && ForgeRules.SameGear(previousState,state))
            {
                rows.Add(cached);
                if (rows.Count >= MaxRows) break;
                continue;
            }
            string name = SlotName(info);
            var (group,kind)=ForgeRules.Category(name);
            bool supports=info!=null && SupportsReforge(name,info.Name);
            var limits=ForgeRules.Evaluate(state,group,supports,progress,character,flame,canUpgrade,bridge);
            var price=state.HasEnhancementSlots && state.MaxRarity>state.Rarity && state.Enhancements==(int)state.Rarity+1
                ? RarityPrice(stock,rules,state.BaseLevel,state.Rarity,tier) : [];
            bool blocked=price.Length>0 && price.All(c=>c.Enough) && stock.Plan(price,bridge ? 8 : 1).Length==0;
            var range=(state.BaseLevel,Cap:limits.Reforge.Length==0 ? limits.Cap : state.BaseLevel);
            if (!targets.TryGetValue(range,out var span))
                targets.Add(range,span=progress.Targets(range.BaseLevel,range.Cap,stock));
            var gemName = gem is { } known ? Items.Get(known.Gem)?.DisplayName ?? "Socketed gem" : null;
            var (names,refs,mask)=ReadEnhancementTrack(state);
            var key = new GearKey(state.Item.Entity.Id.Value,state.Item.Entity.Serial,state.Type.Value);
            var gear = new ForgeGear(key,slot.DisplayName,kind,group,equipped,state.Rarity,state.Level,
                state.Enhancements,state.Unlocked,mask,state.Durability,state.DurabilityMax,state.HasSocket,
                gem?.Gem.Value ?? 0,gemName,gem?.Level ?? 0,limits.Upgrade,price,
                limits.Cap+state.Unlocked,limits.Reforge,limits.Detail,blocked,state.MaxLevel,names,read,
                state.TypeLevelMax,span.Affordable+state.Unlocked,span.Safe+state.Unlocked,
                supports || group==GearGroup.Armor || state.HasEnhancementSlots && state.MaxRarity>state.Rarity,
                limits.RarityBlock,limits.LevelBlock,canUpgrade,
                state.HasEnhancementSlots ? craftsmen : 0,
                GemLimit:gem is { } socket ? Items.Get(socket.Gem)?.LevelMax ?? 0 : 0,PerkRefs:refs);
            rows.Add(new(state,slot.Slot,slot.MoveMark,gem,gear,canUpgrade));
            if (rows.Count >= MaxRows) break;
        }
        string issue = "";
        float? gemCreep=ReadGemCreep();
        var notes=EnhancementNotes(rows);
        if (stable && refresh!.View.GemCreep==gemCreep && workshop.Same(refresh.Workshop) && refresh.Rows.Length == rows.Count && refresh.View.Issue == issue &&
            rows.Zip(refresh.Rows).All(p => ReferenceEquals(p.First.View,p.Second.View)) &&
            (refresh.View.Perks is { } previousNotes ? previousNotes.SequenceEqual(notes) : notes.Count==0)) return;
        var view = new ForgeView(token,previous,opening,status,character,flame,rows.Select(r=>r.View).Concat(
            workshop.Quote.Gems.Select(g=>g.Display())).ToArray(),
            progress,stock.Notice,bridge,success,visit,issue,workshop.Quote,Refresh:refresh!=null,GemCreep:gemCreep,Perks:notes);
        _sessions[player] = new(token,actor.Handle,stationRef,rows.ToArray(),view,lease,stock,rules,workshop,
            refresh is null ? null : refresh with { PreviousQuote=null });
        SendView(player,view);
    }

    private void SendView(EntityId player, ForgeView view)
    {
        if (Client.Available && Client.IsClient && Client.IsHosting && Client.LocalPlayer == player)
            ReceiveForgeView(view);
        else if (_channel?.SendTo(player, view) != true && Chat.Available)
            Chat.Tell(player, "The Ember Crucible requires the matching Embervale Reforged client mod.");
    }

    private sealed record Session(Guid Token,uint Handle,EntityRef Station,GearRow[] Rows,ForgeView View,
        ForgeLease Lease,ForgeStock Stock,CrucibleSettings Rules,WorkshopState? Workshop=null,Session? PreviousQuote=null);

    private static bool SameSources(Session old,Session next,ForgeRequest prior,ForgeRequest updated)
    {
        if (old.Station!=next.Station || !ReferenceEquals(old.Rules,next.Rules)) return false;
        if (prior.Action==ForgeAction.Station) return true;
        if (prior.Row<old.Rows.Length && updated.Row<next.Rows.Length)
        {
            var a=old.Rows[prior.Row];
            var b=next.Rows[updated.Row];
            if (a.Slot!=b.Slot || a.MoveMark!=b.MoveMark || a.Socket!=b.Socket ||
                a.State is not { } before || b.State is not { } after || !ForgeRules.SameGear(before,after))
                return false;
        }
        else
        {
            if (old.Workshop==null || next.Workshop==null || prior.Row<old.Rows.Length || updated.Row<next.Rows.Length)
                return false;
            var a=old.Workshop.Loose[prior.Row-old.Rows.Length];
            var b=next.Workshop.Loose[updated.Row-next.Rows.Length];
            if (a.Holder!=b.Holder || a.Slot!=b.Slot || a.Mark!=b.Mark) return false;
        }
        if (prior.Action!=ForgeAction.Socket) return true;
        if (old.Workshop==null || next.Workshop==null) return false;
        var previous=old.Workshop.Loose[prior.Target];
        var current=next.Workshop.Loose[updated.Target];
        return previous.Holder==current.Holder && previous.Slot==current.Slot && previous.Mark==current.Mark;
    }

    private void SendGemProgress(EntityId player,GemOrderProgress progress)
    {
        if (Client.Available && Client.IsClient && Client.IsHosting && Client.LocalPlayer==player)
            ReceiveBench(_incomingProgress,progress,null);
        else
            _channel?.SendTo(player,progress);
    }
    private sealed record GearRow(GearState? State,SlotId Slot,ulong MoveMark,SocketedGem? Socket,ForgeGear View,bool Service);
}



