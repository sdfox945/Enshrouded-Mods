using Kiln;

namespace EmbervaleCultivation;

public sealed partial class EmbervaleCultivationMod
{
    private bool MaintainHotbar(PlacementBatch batch, long now, bool sameSelection)
    {
        bool requested = sameSelection && !batch.Stopping && !batch.YieldToPinned &&
            _preferences!.Value.LockHotbarDuringPlanting;
        var decision = batch.HotbarGuard.Check(requested, batch.NextInPass < batch.Pass.Length,
            batch.Hotbar?.Active, batch.PauseReason is null ? null : batch.PausedAt, now);
        switch (decision)
        {
            case HotbarDecision.Keep:
                return true;
            case HotbarDecision.Release:
                ReleaseHotbar(batch, "planting stopped or the preference was disabled");
                return true;
            case HotbarDecision.Suspend:
                ReleaseHotbar(batch, "waiting for repositioning or targeting");
                return true;
            case HotbarDecision.Interrupt:
                ReleaseHotbar(batch, batch.Hotbar is { Active: false } ended ? ended.Ended.ToString() : "gameplay input stopped");
                return false;
        }

        if (!ToolInput.HotbarAvailable || !GameInput.Available)
        {
            batch.Diagnostics?.Record("Hotbar protection unavailable. Keeping the exact selected-seedling checks.");
            return true;
        }

        try
        {
            var session = ToolInput.Begin(new ToolInputOptions { DisplayName = "Embervale Cultivation", Hotbar = true });
            if (!session.Ok || !session.Active)
            {
                batch.Diagnostics?.Record($"Hotbar protection declined: {session.Reason}");
                session.Dispose();
                return true;
            }

            batch.Hotbar = session;
            // Stock GameInput only calls this observer while play input is open, including window focus.
            batch.HotbarInput = GameInput.OnSample((ref GameInputSample _) => batch.HotbarGuard.ObserveOpenInput(Environment.TickCount64));
            batch.Diagnostics?.Record("Hotbar protection acquired for the confirmed grid.");
        }
        catch (Exception failure) when (failure is KilnUnavailableException or InvalidOperationException)
        {
            ReleaseHotbar(batch, "input monitoring unavailable");
            batch.Diagnostics?.Record($"Hotbar protection unavailable: {failure.Message}");
        }
        return true;
    }

    private static void ReleaseHotbar(PlacementBatch? batch, string reason)
    {
        if (batch is not { Hotbar: { } session })
            return;
        var observer = batch.HotbarInput;
        batch.Hotbar = null;
        batch.HotbarInput = null;
        try
        {
            session.Dispose();
        }
        catch (KilnUnavailableException)
        {
            // The tool service already revoked the session.
        }
        finally
        {
            observer?.Dispose();
            batch.Diagnostics?.Record($"Hotbar protection released: {reason.TrimEnd('.')}.");
        }
    }
}
