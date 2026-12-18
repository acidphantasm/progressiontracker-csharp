namespace ProgressionTracker.Models;

using SPTarkov.Server.Core.Models.Enums;

public enum QuestMapStatus
{
    Locked,
    Available,
    InProgress,
    Completed,
    Failed,
    ReadyToTurnIn,
    Waiting,
    Restartable,
    Expired,
    AutoStarting,
    Unknown
}

public class QuestNode
{
    public string QuestId { get; set; } = "";
    public string QuestName { get; set; } = "";
    public string TraderId { get; set; } = "";
    public List<LevelRequirement> LevelRequirements { get; set; } = [];
    public List<QuestRequirement> QuestRequirements { get; set; } = [];
    public bool HasUnsupportedStartRequirements { get; set; }
    public int MinPlayerLevel { get; set; }
    public bool KappaRequired { get; set; }
    public bool KappaContributor { get; set; }
    public List<string> Prerequisites { get; set; } = [];
    public List<string> Unlocks { get; set; } = [];
    public List<TraderRequirement> TraderStandingRequirements { get; set; } = [];
    public List<TraderRequirement> TraderLoyaltyRequirements { get; set; } = [];
    public int Tier { get; set; }
    public int ColumnIndex { get; set; }
    public int RowSlot { get; set; }
}

public class QuestLinkInfo
{
    public string QuestId { get; set; } = "";
    public string QuestName { get; set; } = "";
    public bool Exists { get; set; } = true;
    public bool IsStory { get; set; }
}

public class QuestDetailInfo
{
    public bool IsStory { get; set; }
    public string QuestId { get; set; } = "";
    public string QuestName { get; set; } = "";
    public string Description { get; set; } = "";
    public string TraderName { get; set; } = "";
    public int MinPlayerLevel { get; set; }
    public bool KappaRequired { get; set; }
    public bool KappaContributor { get; set; }
    public List<string> Objectives { get; set; } = [];
    public List<string> Rewards { get; set; } = [];
    public List<QuestLinkInfo> Prerequisites { get; set; } = [];
    public List<QuestLinkInfo> Unlocks { get; set; } = [];
}

public sealed class TraderRequirement
{
    public string TraderId { get; set; } = "";
    public string CompareMethod { get; set; } = ">=";
    public double Value { get; set; }
}

public sealed class LevelRequirement
{
    public string CompareMethod { get; set; } = ">=";
    public double Value { get; set; }
}

public sealed class QuestRequirement
{
    public List<string> QuestIds { get; set; } = [];
    public HashSet<QuestStatusEnum> Statuses { get; set; } = [];
    public int DelaySeconds { get; set; }
}
