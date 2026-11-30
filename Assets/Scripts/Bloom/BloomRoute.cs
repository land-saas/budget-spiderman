using System;

namespace Bloom
{
    internal enum BloomStopKind { Relay, Spillway, Switchyard, Reservoir, Warden, Town }

    internal sealed class BloomRoute
    {
        internal const int LegCount = 3;
        internal const int FinalLeg = LegCount - 1;

        private readonly BloomStopKind[] stops = new BloomStopKind[4];
        private readonly int[] visited = new int[LegCount];
        internal int Seed { get; private set; }

        internal void Generate(int seed)
        {
            Seed = seed;
            stops[0] = BloomStopKind.Relay;
            stops[1] = BloomStopKind.Spillway;
            stops[2] = BloomStopKind.Switchyard;
            stops[3] = BloomStopKind.Reservoir;
            var random = new Random(seed);
            for (int i = stops.Length - 1; i > 0; i--)
            {
                int other = random.Next(i + 1);
                (stops[i], stops[other]) = (stops[other], stops[i]);
            }

            for (int leg = 0; leg < LegCount; leg++)
                visited[leg] = -1;
        }

        internal int Options(int leg) => leg == 1 ? 2 : 1;

        internal BloomStopKind StopAt(int leg, int choice)
        {
            if (leg == 0) return BloomStopKind.Town;
            return leg == FinalLeg ? BloomStopKind.Warden : stops[choice];
        }

        internal int SeedAt(int leg, int choice)
        {
            return unchecked((Seed * 486187739) ^ ((leg + 1) * 48271) ^ ((choice + 1) * 907));
        }

        internal int ChosenAt(int leg) => visited[leg];
        internal void Record(int leg, int choice) => visited[leg] = choice;

        internal static string Name(BloomStopKind kind) => kind switch
        {
            BloomStopKind.Relay => "Relay",
            BloomStopKind.Spillway => "Spillway",
            BloomStopKind.Switchyard => "Switchyard",
            BloomStopKind.Reservoir => "Reservoir",
            BloomStopKind.Town => "Crosswind",
            _ => "Warden"
        };

        internal static int FuelFor(BloomStopKind kind, BloomGameplaySettings settings = null) =>
            BloomGameplaySettings.Resolve(settings).Fuel.Quota(kind);

        internal static string Reward(BloomStopKind kind, int recovery, int extendedRecovery) => kind switch
        {
            BloomStopKind.Relay or BloomStopKind.Town => $"+{recovery} HP",
            BloomStopKind.Spillway => "Swing boost",
            BloomStopKind.Switchyard => "Melee-speed boost",
            BloomStopKind.Reservoir => $"+{extendedRecovery} HP",
            _ => "Final encounter"
        };
    }
}
