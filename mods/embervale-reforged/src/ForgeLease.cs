namespace EmbervaleReforged;

// A visit can span many one-use price quotes. Only a live open client renews it.
internal sealed class ForgeLease(long now)
{
    public long ExpiresAt { get; private set; } = now + 90_000;
    public long NextRefresh { get; private set; } = now + 1200;
    public bool Live(long now, bool samePlayer, bool alive, bool atStation) =>
        samePlayer && alive && atStation && now < ExpiresAt;

    public bool Renew(long now)
    {
        if (now >= ExpiresAt || now < NextRefresh) return false;
        ExpiresAt = now + 90_000;
        NextRefresh = now + 1200;
        return true;
    }
}
