namespace Bloom
{
    internal enum BloomStopKind { Relay, Spillway, Switchyard, Reservoir, Warden, Town }

    internal static class BloomRoute
    {
        internal static int CrosswindSeed(int runSeed) => unchecked((runSeed * 486187739) ^ 48271 ^ 907);

        internal static int FuelFor(BloomStopKind kind, BloomGameplaySettings settings = null) =>
            BloomGameplaySettings.Resolve(settings).Fuel.Quota(kind);
    }
}
