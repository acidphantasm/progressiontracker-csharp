namespace ProgressionTracker.Models;

using SPTarkov.Server.Core.Models.Enums;

public sealed class ProgressionSnapshot
{
    public Dictionary<string, List<StoryChapterProgress>> ProfileStoryChapters { get; } = new();
    public Dictionary<string, bool> ProfileStoryLocked { get; } = new();
    public Dictionary<string, List<ProgressRequirement>> ProfileCollectorAccess { get; } = new();
    public Dictionary<string, Dictionary<string, QuestAccessInfo>> ProfileQuestAccess { get; } = new();
    public Dictionary<string, Dictionary<string, QuestStatusEnum>> ProfileNativeQuestStatus { get; } = new();
    public DateTime UpdatedAt { get; internal set; } = DateTime.Now;

    public Dictionary<string, ProfileOverview> ProfileDetails { get; } = new();

    public Dictionary<string, Dictionary<string, List<QuestConditionDisplay>>> ProfileQuestObjectives { get; } = new();

    public Dictionary<string, string> ProfilesIdToName { get; } = new();

    public Dictionary<string, ProfileHideoutProgress> ProfileHideoutProgressData { get; } = new();

    public Dictionary<string, List<QuestDisplayInfo>> CollectorInProgressDisplay { get; } = new();

    public Dictionary<string, Dictionary<string, bool>> ProfileCollectorQuestsInProgressStatus { get; } = new();

    public Dictionary<string, Dictionary<string, bool>> ProfileCollectorQuestsCompletedStatus { get; } = new();

    public Dictionary<string, Dictionary<string, bool>> ProfileCollectorItemsCollected { get; } = new();

    public Dictionary<string, Dictionary<string, bool>> ProfileCollectorItemsCompleted { get; } = new();

    public Dictionary<string, Dictionary<string, int>> ProfileTraderLoyaltyStatus { get; } = new();

    public Dictionary<string, Dictionary<string, double>> ProfileTraderStandingStatus { get; } = new();

    public Dictionary<string, Dictionary<string, QuestMapStatus>> ProfileQuestMapStatus { get; } = new();
}

public sealed class ProfileOverview
{
    public int Level { get; init; }

    public string Side { get; init; } = "";

    public int Experience { get; init; }
}
