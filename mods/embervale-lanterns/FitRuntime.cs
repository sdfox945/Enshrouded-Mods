using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    private sealed class FitCache
    {
        internal long CheckAt,RemindAt;
        internal Guid Character;
        internal ItemId Lamp;
        internal Outfit Gear;
        internal HipPose Auto;
        internal bool Ready;
        internal FitSurface? Surface;
        internal BodyFit Profile;
        internal byte Sources;
        internal Adjustment? Applied;
        internal HipPose Solved;
        internal FitCard? Card;
        internal Adjustment? Saved;
        internal FitPatch? LastPatch;
    }
    private readonly Dictionary<EntityId,FitCache> _fits=[];

    private HipPose ResolveFit(EntityId player,LanternTier lamp,GearPreferences prefs,bool force)
    {
        long now=Environment.TickCount64;
        if(!_fits.TryGetValue(player,out var cache))
            _fits[player]=cache=new FitCache();
        bool changed=false;
        if(now>=cache.CheckAt || cache.Lamp!=lamp.Item || (force && !cache.Ready))
        {
            cache.CheckAt=now+1200;
            var character=Players.Find(player)?.CharacterId??Guid.Empty;
            if((character!=Guid.Empty && character!=cache.Character) || cache.Lamp!=lamp.Item)
            {
                cache=new FitCache {Character=character,Lamp=lamp.Item,CheckAt=now+500};
                _fits[player]=cache;
            }
            try
            {
                if(Capabilities.Is("items.instances") && character!=Guid.Empty && Items.Read(player)?.Initialized==true)
                {
                    var top=Items.Equipped(player,EquipmentSlot.ArmourUpperBody).Item;
                    var topStyle=Items.Equipped(player,EquipmentSlot.VanityUpperBody).Item;
                    var legs=Items.Equipped(player,EquipmentSlot.ArmourLowerBody).Item;
                    var legStyle=Items.Equipped(player,EquipmentSlot.VanityLowerBody).Item;
                    var gear=Outfit.Visible(top,topStyle,legs,legStyle);
                    byte sources=(byte)((topStyle.IsNone?0:1)|(legStyle.IsNone?0:2));
                    if(Visuals.Available)
                    {
                        gear=new Outfit(ResolveLayer(gear.Chest,Visuals.Effective(player,VisualSlot.UpperBody),
                            (prefs.VisibleMask&1)!=0,4,ref sources),
                            ResolveLayer(gear.Legs,Visuals.Effective(player,VisualSlot.LowerBody),
                            (prefs.VisibleMask&2)!=0,8,ref sources));
                    }
                    if(prefs.HiddenTorso) gear=gear with { Chest=0 };
                    if(prefs.HiddenLegs) gear=gear with { Legs=0 };
                    var profile=ReadProfile(player);
                    if(profile==BodyFit.Combined && cache.Ready) profile=cache.Profile;
                    if(!cache.Ready || cache.Gear!=gear || cache.Profile!=profile || cache.Sources!=sources)
                    {
                        cache.Gear=gear;
                        cache.Profile=profile;
                        cache.Sources=sources;
                        cache.Surface=new FitSurface(gear,profile);
                        cache.Auto=cache.Surface.Solve(TierIndex(lamp.Item),default).Pose;
                        cache.Ready=true;
                        cache.Applied=null;
                        ulong look=((ulong)HipCatalog.Looks.GetValueOrDefault(gear.Chest,gear.Chest)<<32)
                            |HipCatalog.Looks.GetValueOrDefault(gear.Legs,gear.Legs);
                        ulong person=BitConverter.ToUInt64(System.Security.Cryptography.SHA256.HashData(
                            character.ToByteArray()),0);
                        var next=new FitCard(player,person,look,lamp.Item.Value,cache.Auto,gear.Known,gear,profile,sources);
                        if(cache.Card?.Look!=look) cache.Saved=null;
                        cache.Card=next;
                        cache.LastPatch=null;
                        changed=true;
                    }
                }
            }
            catch(Exception ex) when(ex is KilnUnavailableException or InvalidOperationException)
            {
                cache.CheckAt=now+500; // retain last valid reading in this session
            }
        }
        if(cache.Card is { } card && (changed || cache.LastPatch==null && now>=cache.RemindAt))
        {
            cache.RemindAt=now+1500;
            if(Client.IsHosting && Client.LocalPlayer==player)
                Client.Post(()=>ReceiveFit(card));
            else _channel?.SendTo(player,card);
        }
        if(prefs.Manual || cache.Surface==null) return prefs.DefaultAdjustment.On(default);
        var active=cache.Saved??prefs.DefaultAdjustment;
        if(cache.Applied!=active)
        {
            cache.Solved=active==default ? cache.Auto : cache.Surface.Solve(TierIndex(lamp.Item),active).Pose;
            cache.Applied=active;
        }
        return cache.Solved;
    }

    private void AcceptFit(EntityId player,FitPatch patch)
    {
        if(!_fits.TryGetValue(player,out var cache) || cache.Card is not { } card || !patch.Matches(card)) return;
        cache.LastPatch=patch;
        cache.Saved=patch.UseSaved ? patch.Tune.Safe : null;
    }

    private static uint ResolveLayer(uint equipped,VisualOverride? layer,bool visible,int flag,ref byte sources)
    {
        if(layer is not { } current) return equipped;
        if(current.Hidden && !visible) { sources|=(byte)flag; return 0; }
        if(current.Item is { IsNone:false } item &&
            (equipped!=0 || (current.Flags & VisualOverrideFlags.ApplyWhenEmpty)!=0))
        { sources|=(byte)flag; return item.Value; }
        return equipped;
    }

    // The optional stock public Appearance.Of contract arrived in dev.33.17.
    // Resolve it once without binding the loader to a later minimum assembly.
    private static readonly System.Reflection.MethodInfo? LookOf=typeof(Visuals).Assembly
        .GetType("Kiln.Appearance")?.GetMethod("Of",new[]{typeof(EntityId)});
    private static readonly System.Reflection.PropertyInfo? LookBody=LookOf?.ReturnType.GetProperty("Body");
    private static BodyFit ReadProfile(EntityId player)
    {
        if(LookBody==null) return BodyFit.Combined;
        try
        {
            if(LookOf!.Invoke(null,new object[]{player}) is { } look)
                return LookBody.GetValue(look)?.ToString() switch
                { "Female"=>BodyFit.Female,"Male"=>BodyFit.Base,_=>BodyFit.Combined };
        }
        catch(System.Reflection.TargetInvocationException) { }
        return BodyFit.Combined;
    }
}
