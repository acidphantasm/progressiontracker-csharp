namespace ProgressionTracker.Models;

using SPTarkov.Server.Core.Models.Eft.Common.Tables;

public static class TraderLoyalty
{
    public static int Calculate(
        int profileLevel,
        double salesSum,
        double standing,
        IReadOnlyList<TraderLoyaltyLevel>? levels,
        int storedLevel)
    {
        if (levels is null || levels.Count == 0)
        {
            return storedLevel;
        }

        for (var i = levels.Count - 1; i >= 0; i--)
        {
            var level = levels[i];
            if (profileLevel >= (level.MinLevel ?? 0) && salesSum >= (level.MinSalesSum ?? 0) && standing >= (level.MinStanding ?? 0))
            {
                return i + 1;
            }
        }

        return 1;
    }
}
