using Kiln;

namespace EmbervaleLanterns;

public sealed partial class EmbervaleLanternsMod
{
    // The fake used in lifecycle tests owns only numeric handles, never game objects.
    private class LanternFx
    {
        public static readonly LanternFx Live=new();
        public virtual bool CanMove => Vfx.Available && Vfx.MoveAvailable;
        public virtual bool Playing(VfxHandle h) => Vfx.IsPlaying(h);
        public virtual void Stop(VfxHandle h)
        {
            if(Vfx.Available) Vfx.Stop(h,immediate:true);
        }
        public virtual VfxHandle Create(VfxId effect,WorldPosition at,VfxParams args) =>
            Vfx.PlayAt(effect,at,parameters:args,lifetime:Vfx.UntilStopped);
        public virtual bool Move(VfxHandle h,WorldPosition at,float gain)
        {
            if(Vfx.Move(h,at)!=VfxMoveResult.Moved) return false;
            Vfx.Set(h,"brightness",gain);
            return true;
        }
    }
}
