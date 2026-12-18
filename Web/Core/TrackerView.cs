namespace ProgressionTracker.Web.Core;

using System.Globalization;
using System.Text.RegularExpressions;
using Models;
using SPTarkov.Server.Core.Models.Enums.Hideout;

public static class TrackerView
{

    public static readonly QuestMapStatus[] Statuses =
    [
        QuestMapStatus.Locked,
        QuestMapStatus.Available,
        QuestMapStatus.InProgress,
        QuestMapStatus.ReadyToTurnIn,
        QuestMapStatus.Completed,
        QuestMapStatus.Failed,
        QuestMapStatus.Waiting,
        QuestMapStatus.Restartable,
        QuestMapStatus.Expired,
        QuestMapStatus.AutoStarting,
        QuestMapStatus.Unknown
    ];
    public static double Percent(double value, double total)
    {
        return total > 0 ? Math.Clamp(100 * value / total, 0, 100) : 0;
    }

    public static string Number(double value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static string StatusName(QuestMapStatus status)
    {
        return status switch
        {
            QuestMapStatus.InProgress => "In progress",
            QuestMapStatus.ReadyToTurnIn => "Ready to turn in",
            QuestMapStatus.Restartable => "Can restart",
            QuestMapStatus.AutoStarting => "Starting automatically",
            QuestMapStatus.Unknown => "Requirements unverified",
            _ => status.ToString()
        };
    }

    public static bool IsActive(QuestMapStatus status)
    {
        return status is QuestMapStatus.InProgress or QuestMapStatus.ReadyToTurnIn;
    }

    public static int ActivityOrder(QuestMapStatus status)
    {
        return status switch
        {
            QuestMapStatus.ReadyToTurnIn => 0,
            QuestMapStatus.InProgress => 1,
            QuestMapStatus.Available => 2,
            QuestMapStatus.Completed => 3,
            QuestMapStatus.Failed => 4,
            _ => 5
        };
    }

    public static string StatusClass(QuestMapStatus status)
    {
        return status.ToString().ToLowerInvariant();
    }

    public static string Initials(string name)
    {
        return string.Concat(name.EnumerateRunes().Take(2)).ToUpperInvariant();
    }

    public static string AreaName(HideoutAreas area)
    {
        return Regex.Replace(area.ToString(), "(?<!^)([A-Z])", " $1");
    }

    public static IEnumerable<HideoutAreas> Areas(ProfileHideoutProgress progress, Func<HideoutAreas, string>? areaName = null)
    {
        return progress.ItemsNeededByArea.Keys
            .Where(a => a != HideoutAreas.WeaponStandSecondary)
            .OrderBy(a => (areaName ?? AreaName)(a), StringComparer.OrdinalIgnoreCase);
    }

    public static int Requirements(ProfileHideoutProgress progress, HideoutAreas area)
    {
        return (progress.ItemsNeededByArea.GetValueOrDefault(area)?.Count ?? 0)
               + (progress.SkillsNeededByArea.GetValueOrDefault(area)?.Count ?? 0)
               + (progress.TraderLoyaltyNeededByArea.GetValueOrDefault(area)?.Count ?? 0)
               + (progress.AreasNeededByArea.GetValueOrDefault(area)?.Count ?? 0);
    }

    public static int MetRequirements(ProfileHideoutProgress progress, HideoutAreas area, IReadOnlyDictionary<string, int> loyalty)
    {
        return (progress.ItemsNeededByArea.GetValueOrDefault(area)?.Count(i => i.Complete) ?? 0)
               + (progress.SkillsNeededByArea.GetValueOrDefault(area)?.Count(i => i.CurrentLevel >= i.RequiredLevel) ?? 0)
               + (progress.TraderLoyaltyNeededByArea.GetValueOrDefault(area)?.Count(i => loyalty.GetValueOrDefault(i.Key) >= (i.Value ?? 0)) ?? 0)
               + (progress.AreasNeededByArea.GetValueOrDefault(area)?.Count(i => i.Value.currentLevel >= i.Value.requiredLevel) ?? 0);
    }

    public static bool Ready(ProfileHideoutProgress progress, HideoutAreas area, IReadOnlyDictionary<string, int> loyalty)
    {
        return !progress.AreasInConstruction.ContainsKey(area)
               && MetRequirements(progress, area, loyalty) == Requirements(progress, area);
    }

    public static string Ago(DateTime time)
    {
        var span = DateTime.UtcNow - time.ToUniversalTime();
        if (span.TotalSeconds < 60)
        {
            return "just now";
        }

        if (span.TotalMinutes < 60)
        {
            return $"{(int)span.TotalMinutes}m ago";
        }

        if (span.TotalHours < 24)
        {
            return $"{(int)span.TotalHours}h ago";
        }

        return $"{(int)span.TotalDays}d ago";
    }

    public static string Remaining(DateTime end)
    {
        var span = end - DateTime.UtcNow;
        if (span.TotalSeconds <= 0)
        {
            return "Ready to install";
        }

        if (span.TotalDays >= 1)
        {
            return $"{(int)span.TotalDays}d {span.Hours}h remaining";
        }

        if (span.TotalHours >= 1)
        {
            return $"{(int)span.TotalHours}h {span.Minutes}m remaining";
        }

        return $"{Math.Max(1, (int)Math.Ceiling(span.TotalMinutes))}m remaining";
    }
}
