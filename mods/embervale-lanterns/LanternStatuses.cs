using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    // 0 is shared frost resistance. 3..7 are the five specialties in tier order.
    private const int Heat = 0, NamedHeat = 8;
    private readonly Dictionary<(int Kind, int Points), Guid> _definitions = [];
    private readonly HashSet<Guid> _registered = [];
    private bool _traceEnabled;
    private readonly Dictionary<(EntityId Player, int Role), Grant> _grants = [];
    private long _probeAt;
    private int _probes;
    private bool _buffService;
    private string _buffReason = "Waiting for the world";
    private uint _serverFeatures;
    private bool _orbCapabilitiesWarned;
    private const uint OrbHealth = 1u << 8, OrbStamina = 1u << 9, OrbMana = 1u << 10;
    private const uint OrbShroudTime = 1u << 22;
    private const uint NativeSlot = 1u << 11;
    private const uint WarmRegistration = 1u;

    private sealed class Grant
    {
        public Guid Key;
        public int Kind;
        public Task? Work;
        public bool Removing;
        public long Renew, CheckBy, Expires, Started;
        public int Attempts;
        public bool Trace, Seen, Observe;
    }

    private void DeclareStatuses()
    {
        // Fixed GUIDs on every peer. A live setting selects an existing definition.
        // No new definitions on ticks or swaps. Reapplication renews a single status.
        void Register(int role, int max, int step, string id, string label, Stat stat, double factor)
        {
            for (int n=step; n<=max; n+=step)
            {
                try
                {
                    var definition = Blocks.Define($"lantern-{id}-{n}", new StatusBlock
                    {
                        Name = label, Kind = StatusKind.Buff, Seconds = 4, Refreshes = true,
                        Modifies = { [stat] = n * factor }
                    });
                    if (definition.Guid != Guid.Empty) _definitions[(role,n)] = definition.Guid;
                }
                catch (Exception ex)
                {
                    Log.Warn($"Lantern status {id} {n} unavailable: {ex.Message}");
                }
            }
        }
        Register(3,10,1,"camp","Camp · Stamina regeneration",Stat.StaminaRegen,1);
        Register(4,90,15,"shroud","Shroud · Maximum time",Stat.ShroudTime,1);
        Register(5,5,1,"guardian","Guardian · Physical resistance",Stat.ResistPhysical,.01);
        Register(6,25,5,"wayfarer","Wayfarer · Sprint efficiency",Stat.StaminaUseSprint,-.01);
        Register(7,3,1,"arcanist","Arcanist · Mana regeneration",Stat.ManaRegen,1);
        try
        {
            // Change the additive base, leaving the native heat-source slot and
            // current body heat entirely to the game. No Rested or shelter.
            Register(Heat,10,1,"frost","Lanterns — Frost Resistance",
                Stat.Of(GameAttributes.FreezingResistance_Base),1);
            // Kiln names definitions, not applications. One extra identity per
            // default source, never one per source per possible server value.
            var defaults=new LanternGameplay();
            for(int i=0;i<Tiers.Length;i++)
            {
                int n=defaults.For(i).Frost;
                Register(NamedHeat+i,n,n,"frost-"+Tiers[i].GlowName,Tiers[i].Name+" — Frost Resistance",
                    Stat.Of(GameAttributes.FreezingResistance_Base),1);
            }
        }
        catch (Exception ex) { Log.Warn($"Frost resistance unavailable: {ex.Message}"); }
    }

    private bool ServicesReady() => Capabilities.Is("gamedata.buff_registration") &&
        Capabilities.Is("abilities.buffs") && Capabilities.Is("abilities.buff_list");

    private void ProbeStatuses(long now)
    {
        if (_definitions.Count==0)
        {
            _buffReason=_gameplay?.Value.RegisterModifiers==false ? "Status registration disabled" : "Status definitions unavailable";
            return;
        }
        if (now < _probeAt || !Spawn.WorldRunning) return;
        _probeAt = now + 2000;
        bool ready = ServicesReady();
        if (ready && _buffService && _registered.Count == _definitions.Count)
        {
            ClearBuffFault();
            return;
        }
        if (!ready && _buffService)
        {
            _registered.Clear();
            _buffService = false;
            _probes = 0;
        }
        _probes = Math.Min(4, _probes + 1);
        _probeAt = now + (500L << (_probes-1));
        if (ready)
        {
            var reports = Content.GameDataDefinitions();
            var registeredDefinitions = reports
                .Where(report => report.Section == GameDataSection.Buffs &&
                    RegistrationReady(report.State, report.Error))
                .Select(report => report.Guid).ToHashSet();
            _registered.Clear();
            foreach (var guid in _definitions.Values)
                if (registeredDefinitions.Contains(guid)) _registered.Add(guid);
            _buffService = true;
            int core=_definitions.Count(x=>x.Key.Kind<NamedHeat && _registered.Contains(x.Value));
            _buffReason = $"{core}/39 lantern buffs registered, {_registered.Count-core}/8 frost labels";
            var failed = reports.FirstOrDefault(report => _definitions.Values.Contains(report.Guid) &&
                report.State == "error");
            if (failed is not null)
                BuffFault("Buff registration failed. " + (failed.Error ?? "Kiln rejected a lantern buff."));
            else if (_registered.Count == _definitions.Count)
                ClearBuffFault();
        }
        else
        {
            var row = Capabilities.Get("gamedata.buff_registration");
            _buffReason = row.State + " " + row.ReasonText;
            if (Capabilities.Is("gamedata.buff_registration"))
                _buffReason = "Buff application or slot reads unavailable";
        }
        if (_probes==4 || (ready && _registered.Count==_definitions.Count))
        {
            if (ready && _registered.Count==47) Log.Info(_buffReason);
            else if (_buffFault is null)
            {
                Log.Warn($"Lantern modifiers limited: {_buffReason}. Unverified bonuses are off. Recall and orbs do not require buffs.");
                BuffFault("Lantern buff registration is incomplete. " + _buffReason);
            }
        }
    }

    private Guid Verified(int role, int value) =>
        _buffService && _definitions.TryGetValue((role,value),out var id) &&
        _registered.Contains(id) ? id : Guid.Empty;

    private static uint ResourceBit(Restoration type) => type switch
    {
        Restoration.Vitality => OrbHealth, Restoration.Endurance => OrbStamina,
        Restoration.Arcane => OrbMana, Restoration.ShroudTime => OrbShroudTime, _ => 0,
    };

    private uint CurrentFeatures(LanternGameplay cfg)
    {
        uint mask = _sheet is null ? 0 : NativeSlot;
        if (!cfg.Bonuses) return mask;
        bool canGrant=_buffService && ServicesReady();
        if (cfg.Passives && canGrant)
            for (int i=3;i<=7;i++)
                if (Verified(i,cfg.For(i).Passive)!=Guid.Empty) mask |= 1u << i;
        if (cfg.Warmth && canGrant)
            for (int n=1;n<=10;n++)
                if (Verified(Heat,n)!=Guid.Empty) mask |= WarmRegistration | (1u << (11+n));
        if (cfg.Orbs && !_queryWarning && Attributes.Available && Capabilities.Is("queries.ground") &&
            Capabilities.Is("queries.voxel_ray"))
        {
            if (Attributes.ShroudTimeRestoreAvailable) mask |= OrbShroudTime;
            foreach (var type in OrbTypes)
                if (!_failedResources.Contains(type))
                {
                    try { if (Attributes.Ids(Resource(type)) is not null) mask |= ResourceBit(type); }
                    catch(Exception ex)
                    {
                        _failedResources.Add(type);
                        Log.Warn($"{type} orbs unavailable for this session: {ex.Message}");
                    }
                }
        }
        if (cfg.Orbs && !_orbCapabilitiesWarned && Spawn.WorldRunning &&
            (mask & (OrbHealth|OrbMana|OrbStamina))!=(OrbHealth|OrbMana|OrbStamina))
        {
            _orbCapabilitiesWarned=true;
            Log.Warn($"Orb checks incomplete. Attributes={Attributes.Available}, ground={Capabilities.Is("queries.ground")}, "+
                $"voxel ray={Capabilities.Is("queries.voxel_ray")}, health={(mask&OrbHealth)!=0}, "+
                $"stamina={(mask&OrbStamina)!=0}, mana={(mask&OrbMana)!=0}.");
        }
        return mask;
    }

    // The four-second native lifetime bounds cleanup. Completion of ApplyBuff means
    // the impact ran, not that the target's next slot snapshot must already contain it.
    private readonly Dictionary<(EntityId Player,int Kind),long> _recoveries=[];
    private readonly HashSet<(EntityId Player,int Kind)> _paused=[];
    private readonly Dictionary<EntityId,ulong> _joined=[];
    private readonly HashSet<(EntityId Player,int Kind)> _traced=[];
    private int _traceBudget=160;

    private static AttributeId Readback(int kind) => kind switch
    {
        3=>GameAttributes.Stamina_Recharge, 4=>GameAttributes.FogResistance_MaxAdder,
        5=>GameAttributes.DamageSusceptibility_Physical, 6=>GameAttributes.StaminaDepletionMod_Sprint,
        7=>GameAttributes.Mana_Recharge, _=>GameAttributes.FreezingResistance
    };

    private void TraceGrant(EntityId player,Grant grant,long now,string stage,bool warning=false)
    {
        if (!_traceEnabled || (!warning && (!grant.Trace || _traceBudget<=0))) return;
        if (!warning) _traceBudget--;
        string reading="unavailable",fog="";
        try
        {
            reading=AttributeValues.Read(player,Readback(grant.Kind))?.Value.ToString()??"unavailable";
            if (grant.Kind==4) fog=$" fog={AttributeValues.Read(player,GameAttributes.FogResistance)?.Value}";
        }
        catch (Exception) { /* Diagnostic reads must never change gameplay. */ }
        var message=$"Modifier player={player.Value} role={grant.Kind} key={grant.Key} {stage} "+
            $"elapsed={now-grant.Started}ms stat={reading}{fog}";
        if (warning) Log.Warn(message);
        else Log.Info(message);
    }

    private void PauseGrant(EntityId player,Grant grant,long now,string reason)
    {
        if (_paused.Add((player,grant.Kind)))
        {
            BuffFault("A lantern bonus failed to apply or clear after recovery. Check the server log.");
            TraceGrant(player,grant,now,"suspended for this player until rejoin: "+reason,true);
        }
    }

    private void TrackSessions()
    {
        foreach (var player in _joined.Keys.ToArray())
        {
            if (Players.Find(player) is {InGame:true} p && p.JoinedStep==_joined[player]) continue;
            _joined.Remove(player);
            _paused.RemoveWhere(x=>x.Player==player);
            _traced.RemoveWhere(x=>x.Player==player);
            foreach(var k in _recoveries.Keys.Where(x=>x.Player==player).ToArray()) _recoveries.Remove(k);
            _grants.Remove((player,0));
            _grants.Remove((player,1));
            _previousPositions.Remove(player);
            _orbSources.Remove(player);
            _shroudClaims.Remove(player);
        }
        foreach(var p in Players.All) if (p.InGame) _joined[p.Entity]=p.JoinedStep;
    }

    private bool RetryOnce(EntityId player,int kind,long now)
    {
        if (_recoveries.TryGetValue((player,kind),out var next) && now<next) return false;
        _recoveries[(player,kind)]=now+30000;
        return true;
    }

    // One outstanding task per player and channel. A replacement cannot overtake
    // removal. Never renew on an unverified absence until a full lifetime elapsed.
    private bool Reconcile(EntityId player, int kind, Guid wanted, long now)
    {
        var index=(player,kind==Heat?0:1);
        if (_paused.Contains((player,kind))) wanted=Guid.Empty;
        if (!_grants.TryGetValue(index,out var grant))
        {
            if (wanted==Guid.Empty) return true;
            grant=new Grant {Key=wanted,Kind=kind,Started=now,Trace=_traced.Add((player,kind))};
            _grants[index]=grant;
        }
        try
        {
            if (grant.Work is { } task)
            {
                if (!task.IsCompleted)
                {
                    if (now>=grant.CheckBy) PauseGrant(player,grant,now,"task timeout");
                    return false;
                }
                grant.Work=null;
                task.GetAwaiter().GetResult();
                if (task is Task<BuffRemoveResult> removal)
                {
                    var result=removal.GetAwaiter().GetResult();
                    TraceGrant(player,grant,now,$"remove completed ok={result.Ok} reason={result.Reason}",!result.Ok);
                }
                else if (task is Task<EntityId> application)
                {
                    grant.Expires=now+4300;
                    grant.Renew=now+2000;
                    TraceGrant(player,grant,now,$"apply completed impact={application.GetAwaiter().GetResult().Value}");
                }
            }
            if (!Capabilities.Is("abilities.buffs") || !Capabilities.Is("abilities.buff_list"))
            {
                if (now>=grant.Expires) _grants.Remove(index);
                return false;
            }
            var slots=Abilities.BuffsOf(player);
            var match=slots.FirstOrDefault(x=>x.Is(grant.Key));
            bool present=match!=null;
            if (grant.Trace && (grant.Seen!=present || grant.Observe))
                TraceGrant(player,grant,now,$"slots={slots.Count} present={present} remaining={match?.Remaining}");
            grant.Observe=false;
            grant.Seen=present;
            if (grant.Removing)
            {
                if (!present) { _grants.Remove(index); return true; }
                if (now>=grant.CheckBy) PauseGrant(player,grant,now,"removal did not settle");
                return false;
            }
            if (wanted!=grant.Key || _paused.Contains((player,grant.Kind)))
            {
                // Submit removal even if the first read missed a just-created buff.
                if (!present && (grant.Renew==0 || now>=grant.Expires))
                {
                    _grants.Remove(index);
                    return true;
                }
                grant.Removing=true;
                grant.Started=now;
                grant.CheckBy=now+5000;
                grant.Observe=true;
                TraceGrant(player,grant,now,"remove requested");
                grant.Work=Abilities.RemoveBuff(player,grant.Key);
                return false;
            }
            if (!present && grant.Renew!=0)
            {
                if (now<grant.Expires) return false;
                if (!RetryOnce(player,grant.Kind,now))
                {
                    PauseGrant(player,grant,now,$"absent after expiry and recovery, slots={slots.Count}");
                    _grants.Remove(index);
                    return true;
                }
                TraceGrant(player,grant,now,$"absent after lifetime slots={slots.Count}, one recovery",true);
            }
            if (now>=grant.Renew)
            {
                if (++grant.Attempts>2) grant.Trace=false;
                TraceGrant(player,grant,now,grant.Renew==0?"apply requested":"refresh requested");
                grant.Started=now;
                grant.CheckBy=now+5000;
                grant.Observe=true;
                grant.Work=Abilities.ApplyBuff(player,grant.Key,TimeSpan.FromSeconds(4),source:player);
            }
        }
        catch(Exception ex)
        {
            PauseGrant(player,grant,now,ex.Message);
            grant.Removing=true;
            grant.CheckBy=now+5000;
        }
        return false;
    }

    private void EndStatuses(bool unload)
    {
        if (unload && _serverSession==Client.ServerWorldSession)
            foreach (var (index,grant) in _grants)
                try
                {
                    if (Capabilities.Is("abilities.buffs"))
                        _ = Abilities.RemoveBuff(index.Player,grant.Key);
                }
                catch (Exception ex) { Log.Warn($"Lantern cleanup will use natural expiry: {ex.Message}"); }
        _grants.Clear();
        _registered.Clear(); _failedResources.Clear();
        _paused.Clear(); _recoveries.Clear(); _joined.Clear(); _traced.Clear(); _traceBudget=160;
        _probes=0; _probeAt=0; _buffService=false; _serverFeatures=0; _orbCapabilitiesWarned=false;
        _buffReason="Waiting for the world";
        ResetBuffAlerts();
    }
}
