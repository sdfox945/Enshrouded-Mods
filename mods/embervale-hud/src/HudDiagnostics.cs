using System.Diagnostics;
using Kiln;

namespace EmbervaleHud;

internal static class HudDiagnostics
{
#if HUD_LAB
    // Phase counters exist only in the non-distributable lab build.
    internal static long State, Direct, Camera, Tracking, Level, Assets, Overlay, Tick, Editor;
    internal readonly ref struct Section
    {
        private readonly ref long _counter;
        private readonly long _start;
        internal Section(ref long counter)
        {
            _counter=ref counter;
            _start=Stopwatch.GetTimestamp();
        }
        public void Dispose()=>Interlocked.Add(ref _counter,Stopwatch.GetTimestamp()-_start);
    }
    internal static long Mark(ref long counter,long start)
    {
        long now=Stopwatch.GetTimestamp();
        Interlocked.Add(ref counter,now-start);
        return now;
    }
    internal static long Samples, Requests, Frames, Failed, ServerTicks, Reads;
    internal readonly struct Timer(long start) : IDisposable
    {
        public void Dispose()
        {
            Interlocked.Add(ref ServerTicks, Stopwatch.GetTimestamp() - start);
            Interlocked.Increment(ref Reads);
        }
    }

    internal static Timer MeasureServer() => new(Stopwatch.GetTimestamp());

    internal static void LogCapabilities(Action<string> log)
    {
        log("Classic lab API " + Mods.RuntimeApiVersion);
        foreach (var row in new[] { "kiln.world", "kiln.players", "kiln.creatures", "kiln.net", "kiln.spawn",
                    "kiln.chat", "kiln.gamedata", "players.aim", "queries.line_of_sight", "combat.attributes",
                    "combat.pvp", "tasks.pool" })
            log($"Classic lab {row}={Capabilities.Is(row)}");
    }
#endif

    [Conditional("HUD_LAB")]
    internal static void Sample()
    {
#if HUD_LAB
        Interlocked.Increment(ref Samples);
#endif
    }

    [Conditional("HUD_LAB")]
    internal static void Request()
    {
#if HUD_LAB
        Interlocked.Increment(ref Requests);
#endif
    }

    [Conditional("HUD_LAB")]
    internal static void SendFailed()
    {
#if HUD_LAB
        Interlocked.Increment(ref Failed);
#endif
    }

    [Conditional("HUD_LAB")]
    internal static void Frame()
    {
#if HUD_LAB
        Interlocked.Increment(ref Frames);
#endif
    }
}
