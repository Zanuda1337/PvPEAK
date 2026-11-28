using System.Collections.Generic;

namespace PvPEAK.Model;

internal static class HillRules
{
    internal static bool HasReadinessConfirmation(bool isLocal, bool remoteConfirmed) => isLocal || remoteConfirmed;

    internal readonly struct Presence
    {
        internal readonly int Player;
        internal readonly bool Known, Inside, Standing;
        internal Presence(int player, bool known, bool inside, bool standing)
        {
            Player = player; Known = known; Inside = inside; Standing = standing;
        }
    }

    // Unknown status blocks scoring until the host receives a fresh report.
    internal static int Scorer(IEnumerable<Presence> players)
    {
        int occupant = 0;
        bool standing = false;
        foreach (var player in players)
        {
            if (!player.Known) return 0;
            if (!player.Inside) continue;
            if (occupant != 0) return 0;
            occupant = player.Player;
            standing = player.Standing;
        }
        return standing ? occupant : 0;
    }
}
