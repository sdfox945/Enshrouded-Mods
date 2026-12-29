namespace EmbervaleReforged;

internal static class PurchaseReadback
{
    internal static bool Matches(ForgeGear before,ForgeAction action,int target,ForgeGear? after,GemEntry? inserted=null)
    {
        if (before.Loose)
            return action==ForgeAction.Recycle ? after==null :
                action==ForgeAction.Improve && after is { } updated && updated.Key==before.Key &&
                updated.GemLevel>before.GemLevel && updated.GemLevel<=target;
        if (after is not { } live || live.Key!=before.Key) return false;
        return action switch
        {
            ForgeAction.Enhance=>live.Unlocked==target && live.Slots==before.Slots && live.Base==before.Base && live.Rarity==before.Rarity,
            ForgeAction.Rarity=>live.Rarity==before.Rarity+1 && live.Level==before.Level && live.Slots==before.Slots+1,
            ForgeAction.Reforge=>live.Rarity==before.Rarity && live.Level==target && live.Unlocked==before.Unlocked,
            ForgeAction.Socket=>inserted!=null && live.Gem==inserted.Key.Type && live.GemLevel==inserted.Level,
            ForgeAction.Extract or ForgeAction.Recycle=>live.Gem==0,
            ForgeAction.Improve=>live.Gem==before.Gem && live.GemLevel>before.GemLevel && live.GemLevel<=target,
            _=>false
        };
    }
}

