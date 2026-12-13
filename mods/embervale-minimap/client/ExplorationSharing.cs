// SPDX-License-Identifier: MIT
using System.Collections.Concurrent;
using Kiln;

namespace EmbervaleMinimap;

internal static class ExplorationFog
{
    // Allow for the game's soft edge and the difference between a texel's centre and its corners.
    private const int EdgeMargin = ExplorationDisc.TexelMetres;

    public static bool MatchesGrid(MapFogGrid? grid) => grid is
    {
        Width: ExplorationDisc.Side, Height: ExplorationDisc.Side, TexelMetres: ExplorationDisc.TexelMetres,
        WorldDepth: ExplorationDisc.WorldMetres
    };

    public static ExplorationDisc? NewArea(MapFogMask sample, int column, int row, byte[] seen)
    {
        double radiusSquared = ExplorationDisc.MaxRadius * ExplorationDisc.MaxRadius;
        for (int y = sample.Row; y < sample.Row + sample.Height; y++)
        for (int x = sample.Column; x < sample.Column + sample.Width; x++)
        {
            if (sample[x, y] < MapFogMask.ExploredThreshold)
                radiusSquared = Math.Min(radiusSquared, DistanceSquared(column, row, x, y));
        }
        int radius = (int)Math.Sqrt(radiusSquared) - EdgeMargin;
        if (radius < ExplorationDisc.TexelMetres) return null;
        var area = new ExplorationDisc((ushort)column, (ushort)row, (ushort)radius);
        return HasUnseenTexel(area, seen) ? area : null;
    }

    private static bool HasUnseenTexel(ExplorationDisc area, byte[] seen)
    {
        int reach = area.Radius / ExplorationDisc.TexelMetres;
        int radiusSquared = area.Radius * area.Radius;
        for (int y = Math.Max(0, area.Row - reach); y <= Math.Min(ExplorationDisc.Side - 1, area.Row + reach); y++)
        for (int x = Math.Max(0, area.Column - reach); x <= Math.Min(ExplorationDisc.Side - 1, area.Column + reach); x++)
        {
            if (DistanceSquared(area.Column, area.Row, x, y) <= radiusSquared &&
                seen[y * ExplorationDisc.Side + x] < MapFogMask.ExploredThreshold) return true;
        }
        return false;
    }

    public static void Remember(ExplorationDisc area, byte[] seen, bool received = false)
    {
        // Include the soft edge in the receive mask, so it cannot feed back into a later outgoing sample.
        int radius = area.Radius + (received ? EdgeMargin : 0);
        int reach = radius / ExplorationDisc.TexelMetres;
        for (int y = Math.Max(0, area.Row - reach); y <= Math.Min(ExplorationDisc.Side - 1, area.Row + reach); y++)
        for (int x = Math.Max(0, area.Column - reach); x <= Math.Min(ExplorationDisc.Side - 1, area.Column + reach); x++)
        {
            if (DistanceSquared(area.Column, area.Row, x, y) <= radius * radius)
                seen[y * ExplorationDisc.Side + x] = byte.MaxValue;
        }
    }

    public static bool AlreadyExplored(MapFogMask sample, ExplorationDisc area)
    {
        int reach = area.Radius / ExplorationDisc.TexelMetres;
        for (int y = Math.Max(0, area.Row - reach); y <= Math.Min(ExplorationDisc.Side - 1, area.Row + reach); y++)
        for (int x = Math.Max(0, area.Column - reach); x <= Math.Min(ExplorationDisc.Side - 1, area.Column + reach); x++)
        {
            if (DistanceSquared(area.Column, area.Row, x, y) <= area.Radius * area.Radius &&
                sample[x, y] < MapFogMask.ExploredThreshold) return false;
        }
        return true;
    }

    private static double DistanceSquared(int column, int row, int x, int y)
    {
        int dx = (x - column) * ExplorationDisc.TexelMetres;
        int dy = (y - row) * ExplorationDisc.TexelMetres;
        return dx * dx + dy * dy;
    }
}

internal sealed class ExplorationSharing : IDisposable
{
    private const int SampleMs = 750;
    private readonly ModContext _context;
    private readonly ExplorationRelay _relay;
    private readonly ConcurrentQueue<ExplorationUpdate> _incoming = new();
    private byte[]? _seen;
    private Task<MapFogRevealResult>? _reveal;
    private ExplorationDisc? _queuedArea;
    private uint _world, _token;
    private long _nextSample;
    private bool _loggedReveal, _loggedRefusal;

    public ExplorationSharing(ModContext context)
    {
        _context = context;
        _relay = new(context, Receive);
    }

    private void Receive(ExplorationUpdate update)
    {
        if (_incoming.Count < 32) _incoming.Enqueue(update);
    }

    public void Poll(uint world, bool enabled, WorldPosition? player, long now)
    {
        if (_world != world)
        {
            _world = world;
            Stop(sendOptOut: false);
            _reveal = null;
            _queuedArea = null;
            _loggedReveal = _loggedRefusal = false;
        }
        if (!enabled || world == 0 || !_relay.Available || !MapFog.CanRead || !MapFog.CanReveal)
        {
            if (_seen is not null) Stop(sendOptOut: true);
            return;
        }
        var grid = MapFog.Grid;
        if (!ExplorationFog.MatchesGrid(grid) || grid is null) return;
        try
        {
            if (_seen is null)
            {
                var baseline = MapFog.Read();
                if (baseline is null || baseline.Texels.Length != ExplorationDisc.Side * ExplorationDisc.Side) return;
                _seen = baseline.Texels.ToArray();
                if (_queuedArea is { } pendingArea) ExplorationFog.Remember(pendingArea, _seen, received: true);
                _token = _token == uint.MaxValue ? 1 : _token + 1;
                _nextSample = 0;
            }
            ApplyIncoming();
            if (now < _nextSample) return;
            _nextSample = now + SampleMs;
            var area = Sample(grid, player, _seen);
            if (_relay.Submit(new(_token, true, area)) && area is { } sent)
                ExplorationFog.Remember(sent, _seen);
        }
        catch (KilnUnavailableException)
        {
            Stop(sendOptOut: true);
        }
    }

    private static ExplorationDisc? Sample(MapFogGrid grid, WorldPosition? player, byte[] seen)
    {
        if (player is not { } position || !double.IsFinite(position.X) || !double.IsFinite(position.Z)) return null;
        var (column, row) = grid.TexelOf(position);
        if (!grid.Contains(column, row)) return null;
        var sample = MapFog.Read(grid.CenterOf(column, row), ExplorationDisc.MaxRadius + ExplorationDisc.TexelMetres);
        return sample is null ? null : ExplorationFog.NewArea(sample, column, row, seen);
    }

    private void ApplyIncoming()
    {
        if (_reveal is { } pending)
        {
            if (!pending.IsCompleted) return;
            _reveal = null;
            _queuedArea = null;
            if (pending.IsCompletedSuccessfully && pending.Result.Ok)
            {
                if (!_loggedReveal)
                {
                    _context.Log.Info("Shared exploration revealed on the active character's world map.");
                    _loggedReveal = true;
                }
            }
            else if (!_loggedRefusal)
            {
                _context.Log.Warn("Kiln could not apply a shared exploration reveal in this world.");
                _loggedRefusal = true;
            }
        }
        // Several opted-in players can send in one step. Limit rejected/duplicate mask reads per tick.
        for (int read = 0; read < 2 && _incoming.TryDequeue(out var update); read++)
        {
            if (update.Token != _token) continue;
            var area = update.Area;
            var sample = MapFog.Read(area.Center, area.Radius + ExplorationDisc.TexelMetres);
            if (sample is null || ExplorationFog.AlreadyExplored(sample, area)) continue;
            ExplorationFog.Remember(area, _seen!, received: true);
            _reveal = MapFog.Reveal(area.Center, area.Radius);
            _queuedArea = area;
            break;
        }
    }

    private void Stop(bool sendOptOut)
    {
        if (sendOptOut && _seen is not null) _relay.Submit(new(_token, false));
        _seen = null;
        _incoming.Clear();
    }

    public void Dispose()
    {
        Stop(sendOptOut: true);
        _relay.Dispose();
    }
}
