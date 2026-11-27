using System;

namespace PvPEAK.Model;

internal readonly struct LevelScore
{
    public LevelScore(double firstFinish, double support)
    {
        FirstFinish = firstFinish;
        Support = support;
    }

    public double FirstFinish { get; }
    public double Support { get; }
    public double Total => FirstFinish + Support;
}

internal static class LevelScoring
{
    // When finish times are tied, pass the same authoritative time for each team.
    public static LevelScore Calculate(LevelProgress progress, double multiplier, double parSeconds,
        double firstBase, double supportMaximum, double? tiedFinishTime = null)
    {
        Validate(multiplier, nameof(multiplier), allowZero: false);
        Validate(parSeconds, nameof(parSeconds), allowZero: false);
        Validate(firstBase, nameof(firstBase), allowZero: true);
        Validate(supportMaximum, nameof(supportMaximum), allowZero: true);

        if (progress.FirstFinishTime == null || progress.FirstFinisherId == null)
            return new LevelScore(0, 0);

        double firstTime = tiedFinishTime ?? progress.FirstFinishTime.Value;
        Validate(firstTime, nameof(tiedFinishTime), allowZero: true);
        double first = firstBase * multiplier * (1 + TimeFactor(firstTime, parSeconds));
        double supportSum = 0;
        int supportCount = 0;
        bool singlePlayer = progress.Players.Count == 1;
        foreach (var entry in progress.Players)
        {
            if (!singlePlayer && entry.Key == progress.FirstFinisherId)
                continue;

            supportCount++;
            var player = entry.Value;
            if (player.IsConnected && player.HasProgress)
            {
                // Divide by the maximum speed multiplier so support never exceeds its cap.
                supportSum += player.MaxNormalizedHeight * (1 + TimeFactor(player.TimeAtMaxHeight, parSeconds)) / 1.5;
            }
        }

        double support = supportCount == 0 ? 0 : supportMaximum * multiplier * supportSum / supportCount;
        return new LevelScore(first, support);
    }

    private static double TimeFactor(double elapsedSeconds, double parSeconds) =>
        Math.Max(0, (parSeconds - elapsedSeconds) / parSeconds) * 0.5;

    private static void Validate(double value, string name, bool allowZero)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0 || (!allowZero && value == 0))
            throw new ArgumentOutOfRangeException(name);
    }
}
