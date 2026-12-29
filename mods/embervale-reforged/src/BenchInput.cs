namespace EmbervaleReforged;

// Only directional movement repeats. Changing devices or losing focus requires neutral first.
internal sealed class BenchRepeat
{
    private int _direction, _stick;
    private long _started, _next;
    private bool _blocked;
    public void Reset() { _direction = _stick = 0; _blocked = true; }

    public int Vertical(int pad,float stick,long time,bool canRepeat)
    {
        if (Math.Abs(stick)<.30f) _stick=0;
        else if (Math.Abs(stick)>.62f) _stick=Math.Sign(stick);
        int direction = pad!=0 ? pad : _stick;
        if (_blocked)
        {
            if (pad==0 && Math.Abs(stick)<.30f) _blocked=false;
            return 0;
        }
        if (_direction!=direction)
        {
            _direction=direction;
            _started=time;
            _next=time+350;
            return direction;
        }
        if (direction==0 || time<_next || !canRepeat) return 0;
        int moves=0;
        while (time>=_next && moves<3)
        {
            _next += _next-_started>=1500 ? 83 : 167;
            moves++;
        }
        if (_next<=time) _next=time+83;
        return moves*direction;
    }
}

internal sealed class BenchScroll
{
    public BenchBox Region { get; private set; }
    public BenchBox Rail { get; private set; }
    public BenchBox Thumb { get; private set; }
    public bool Dragging { get; private set; }
    private float _offset;
    private int _last;
    public void Set(BenchBox list, BenchState state)
    {
        Region = list;
        _last=Math.Max(0,state.Rows.Count-state.Page);
        if (state.Station || _last==0 || state.Reviewing || state.Waiting)
        {
            Rail=Thumb=default;
            Release();
            return;
        }
        Rail = new(list.Right-25,list.Y,25,list.H);
        float h=Math.Max(34,Rail.H*state.Page/state.Rows.Count);
        Thumb = new(Rail.X,Rail.Y+(Rail.H-h)*state.Scroll/_last,Rail.W,h);
    }

    public void Release() => Dragging=false;

    public bool Handle(BenchState state,float x,float y,int wheel,bool down,bool press)
    {
        if (!down) Release();
        if (Rail.H==0) return false;
        if (press && Rail.Contains(x,y))
        {
            if (Thumb.Contains(x,y))
            {
                Dragging=true;
                _offset=y-Thumb.Y;
            }
            else state.ScrollTo(state.Scroll+(y<Thumb.Y ? -state.Page : state.Page));
            return true;
        }
        if (Dragging)
        {
            float fraction = Math.Clamp((y-_offset-Rail.Y)/(Rail.H-Thumb.H),0,1);
            state.ScrollTo((int)MathF.Round(fraction*_last));
            return true;
        }
        if (wheel==0 || !Region.Contains(x,y)) return false;
        state.Wheel(wheel);
        return true;
    }
}
