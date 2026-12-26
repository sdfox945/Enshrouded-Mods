using Kiln;
namespace EmbervaleHud;

// This annotation is meaningful only with the exact Classic viewer, world and accepted sequence.
// It has no coordinates, names, world search or client-supplied entity identifiers.
internal enum Relation:byte { Creature,Boss,NonHostile,Opponent }
internal sealed record CombatTag(EntityId Entity,Relation Kind,bool TargetsViewer,bool Reviving,uint Effect);
internal sealed record Annotations(uint Session,uint Sequence,CombatTag[] Tags):INetMessage<Annotations>
{
    public void Encode(NetWriter writer)
    {
        writer.UInt32(Session).UInt32(Sequence).Int32(Tags.Length);
        foreach(var tag in Tags)
            writer.Entity(tag.Entity).Byte((byte)tag.Kind).Bool(tag.TargetsViewer).Bool(tag.Reviving).Byte(0).UInt32(tag.Effect);
    }
    public static Annotations Decode(ref NetReader reader)
    {
        uint session=reader.UInt32(),sequence=reader.UInt32();
        int count=reader.Int32();
        if(count<1||count>EnemySnapshot.MaxTargets+1||sequence==0)throw new InvalidDataException();
        var tags=new CombatTag[count];
        for(int i=0;i<count;i++)
        {
            var entity=reader.Entity();
            var kind=(Relation)reader.Byte();
            bool targets=reader.Bool(),reviving=reader.Bool();
            if(entity.IsNone||reader.Byte()!=0||!Enum.IsDefined(kind)||
                entity.IsPlayer!=(kind is Relation.NonHostile or Relation.Opponent)||
                targets&&entity.IsPlayer||reviving&&kind!=Relation.NonHostile)throw new InvalidDataException();
            uint effect=reader.UInt32();
            if(kind==Relation.Opponent&&effect!=0)throw new InvalidDataException();
            for(int j=0;j<i;j++)if(tags[j].Entity==entity)throw new InvalidDataException();
            tags[i]=new(entity,kind,targets,reviving,effect);
        }
        if(!reader.End)throw new InvalidDataException();
        return new(session,sequence,tags);
    }
}
internal sealed partial class PersonalAuthority
{
    internal static Relation? Relationship(bool hostile,bool reverse,bool pvp,bool nearby,ulong mask)
    {
        if(hostile||reverse)return hostile&&pvp&&mask.Has(Slot.Opponents)?Relation.Opponent:null;
        return nearby&&mask.Has(Slot.Nearby)?Relation.NonHostile:null;
    }

    // Read only after Classic has completed its own eligibility, visibility, range and limit checks.
    internal Annotations? Annotate(EntityId viewer,EnemySnapshot snapshot,ServerSettings classic)
    {
        if(!_people.TryGetValue(viewer,out var interest)||interest.Combat==0||snapshot.Session!=interest.Session||
            Environment.TickCount64>=interest.CombatUntil||!classic.Access.Enabled)return null;
        var permission=settings.Value;
        ulong mask=Filter(interest.Combat,permission);
        if(mask==0)return null;
        List<CombatTag>? selected=null;
        void Add(EnemyReading row,bool panel)
        {
            var id=row.Entity;
            if(selected!=null)foreach(var tag in selected)if(tag.Entity==id)return;
            Relation kind;
            bool effects,reviving=false;
            if(id.IsPlayer)
            {
                if(panel||!PlayerHostility.Available)return;
                var relation=Relationship(PlayerHostility.IsHostile(viewer,id),PlayerHostility.IsHostile(id,viewer),
                    classic.Targets.ShowPvpOpponents,classic.Targets.ShowPlayerHealthOverhead,mask);
                if(relation==null)return;
                kind=relation.Value;
                effects=kind==Relation.NonHostile && permission.NearbyEffects;
                if(kind==Relation.NonHostile && PlayerStates.Available)
                    reviving=PlayerStates.Check(id,PlayerStateId.ReviveGettingRevived)==true;
            }
            else
            {
                if(row.IsSpawner||row.IsPassiveWildlife)return;
                kind=row.Boss?Relation.Boss:Relation.Creature;
                if(!(panel?mask.Has(Slot.Target):row.Boss&&mask.Has(Slot.Boss)))return;
                effects=permission.TargetEffects;
            }
            uint effect=0;
            if(effects&&Capabilities.Is("abilities.buff_list"))
            {
                var list=Abilities.BuffsOf(id);
                foreach(var buff in list)
                    if(buff.Id!=0 && (buff.Slot=="Debuff"||buff.Slot=="TerrainDebuff")){effect=buff.Id;break;}
                if(effect==0&&list.Count>0)effect=list[0].Id;
            }
            (selected??=[]).Add(new(id,kind,!id.IsPlayer&&row.TargetsViewer,reviving,effect));
        }
        if(classic.Access.AllowCrosshairPanel&&snapshot.Crosshair is {} panel)Add(panel,true);
        if(classic.Access.AllowOverheadStrip)foreach(var row in snapshot.Overhead)Add(row,false);
        return selected==null?null:new(snapshot.Session,snapshot.Sequence,selected.ToArray());
    }
}

internal sealed partial class PlayerFeed
{
    internal Func<OverlayView?>? Classic;
    private Annotations? _facts;
    private long _received;
    private Readout[][] _frames=[[],[],[],[]];
    private uint _shownSeq;
    private bool _hadPanel;
    internal void ReceiveTags(Annotations report)
    {
        lock(_lock)
        {
            if(_view==null||!_shown||report.Session!=_session||(_requested&Demand.Combat)==0||
               _facts!=null&&_facts.Sequence>=report.Sequence)return;
            _facts=report;_received=Environment.TickCount64;
        }
    }
    private void ForgetCombat()
    {
        _facts=null;_received=0;_shownSeq=0;_hadPanel=false;
        for(int i=0;i<_frames.Length;i++)Volatile.Write(ref _frames[i],[]);
    }
    private void CombatStep(ulong mask,long now)
    {
        if((mask&Demand.Combat)==0)return;
        var view=Classic?.Invoke();
        if(view==null||view.Expires<=now||_facts==null||_facts.Sequence!=view.Sequence||now-_received>850)
        {
            if(_shownSeq!=0)
            {
                for(int i=0;i<_frames.Length;i++)Volatile.Write(ref _frames[i],[]);
                _shownSeq=0;
            }
            return;
        }
        if(_shownSeq==view.Sequence && _hadPanel==(view.Panel!=null))return;
        _shownSeq=view.Sequence;
        _hadPanel=view.Panel!=null;
        for(int k=0;k<_frames.Length;k++)
        {
            Slot slot=(Slot)((int)Slot.Target+k);
            if(!mask.Has(slot))continue;
            var card=_view![(int)slot];
            List<Readout>? result=null;
            foreach(var tag in _facts.Tags)
            {
                EnemyReading? reading=null;
                if(slot==Slot.Target)
                {
                    if(tag.Kind is Relation.Creature or Relation.Boss && view.Panel?.Reading.Entity==tag.Entity)reading=view.Panel.Reading;
                }
                else
                {
                    if(slot==Slot.Boss&&tag.Kind!=Relation.Boss || slot==Slot.Nearby&&tag.Kind!=Relation.NonHostile ||
                       slot==Slot.Opponents&&tag.Kind!=Relation.Opponent)continue;
                    foreach(var label in view.Overhead)if(label.Reading.Entity==tag.Entity){reading=label.Reading;break;}
                }
                if(reading==null||!float.IsFinite(reading.Distance)||reading.Distance<0||!float.IsFinite(reading.Health))continue;
                var eligible=card.Combat??CombatOptions.Default;
                string labelText=reading.Name;
                if(eligible.Level&&reading.Level>0)labelText+="  Lv "+reading.Level;
                string health=reading.MaxHealth>0?$"{reading.CurrentHealth} / {reading.MaxHealth}":$"{reading.Health:P0}";
                string value=eligible.Distance?$"{health}   {reading.Distance:0} m":health;
                if(eligible.State&&tag.TargetsViewer)labelText="On you • "+labelText;
                if(eligible.State&&tag.Reviving)labelText="Reviving • "+labelText;
                if(eligible.Effect&&tag.Effect!=0)value+=" • "+new BuffId(tag.Effect).DisplayName;
                long until=Math.Min(view.Expires,_received+eligible.Persistence);
                var display=slot==Slot.Target?view.Panel:Array.Find(view.Overhead,d=>d.Reading.Entity==tag.Entity);
                if(display==null)continue;
                string state=eligible.State&&tag.TargetsViewer?"On you":eligible.State&&tag.Reviving?"Reviving":
                    slot==Slot.Nearby?"Non-hostile":slot==Slot.Opponents?"Opponent":slot==Slot.Boss?"Boss":"";
                var data=new Encounter(reading.Name,eligible.Level?display.LevelLabel:null,
                    EnemyOverlay.LevelColor(reading.Level,view.PlayerLevel,view.Style),display.ShowsStun(view.Style)?Math.Clamp(reading.Stun,0,1):0,
                    display.Badges,!reading.IsPlayer&&reading.Entity==view.LockedTarget,state,reading.Distance);
                (result??=[]).Add(new Readout(labelText,value,Math.Clamp(reading.Health,0,1),Until:until){Encounter=data});
                if(slot is Slot.Boss or Slot.Target)break;
            }
            if(result!=null)
            {
                var settings=card.Combat??CombatOptions.Default;
                if(settings.Sort==1)result.Sort(static(a,b)=>a.Encounter!.Distance.CompareTo(b.Encounter!.Distance));
                if(settings.Sort==2)result.Sort(static(a,b)=>a.Fraction.CompareTo(b.Fraction));
                if(result.Count>settings.Rows)result.RemoveRange(settings.Rows,result.Count-settings.Rows);
            }
            Volatile.Write(ref _frames[k],result?.ToArray()??[]);
        }
    }
    internal Readout[] CombatRows(Slot slot,long now)
    {
        var view=Classic?.Invoke();
        if(!_shown||_session!=Client.ClientWorldSession||view==null||view.Expires<=now||view.Sequence!=_shownSeq||
            slot==Slot.Target&&view.Panel==null)return [];
        return Volatile.Read(ref _frames[(int)slot-(int)Slot.Target]);
    }
}
