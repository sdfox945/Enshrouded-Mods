namespace EmbervaleCultivation;

internal static class GroundActionPolicy
{
    internal static bool OnFoot(bool? buildingFlight, bool? sitting, bool? dead) =>
        buildingFlight == false && sitting == false && dead == false;

    internal static bool PermitSample(bool activeBatch, bool samePlayer, bool sameWorld, bool sameItem,
        bool? usesSpark, long now, long leaseUntil) =>
        activeBatch && samePlayer && sameWorld && sameItem && usesSpark == false && leaseUntil > now;
}
