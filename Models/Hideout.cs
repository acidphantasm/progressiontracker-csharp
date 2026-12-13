namespace ProgressionTracker.Models;

using SPTarkov.Server.Core.Models.Enums.Hideout;

public class ProfileHideoutProgress
{
    public Dictionary<HideoutAreas, int> CurrentLevels { get; set; } = new();

    public Dictionary<HideoutAreas, int> TargetLevels { get; set; } = new();

    public Dictionary<HideoutAreas, List<HideoutItemRequirement>> ItemsNeededByArea { get; set; } = new();

    public Dictionary<HideoutAreas, Dictionary<string, int?>> TraderLoyaltyNeededByArea { get; set; } = new();

    public Dictionary<HideoutAreas, Dictionary<HideoutAreas, (int currentLevel, int requiredLevel)>> AreasNeededByArea { get; set; } = new();

    public Dictionary<HideoutAreas, List<HideoutSkillRequirement>> SkillsNeededByArea { get; set; } = new();

    public Dictionary<HideoutAreas, AreaConstructionProgress> AreasInConstruction { get; set; } = new();
}

public class HideoutItemRequirement
{
    public string TemplateId { get; set; } = string.Empty;

    public string ItemName { get; set; } = string.Empty;

    public bool RequiresFoundInRaid { get; set; }

    public int? CountNeeded { get; set; }

    public int CountOwned { get; set; }

    public int TotalCountOwned { get; set; }

    public int FoundInRaidCountOwned { get; set; }

    public bool Complete
    {
        get
        {
            return CountOwned >= CountNeeded;
        }
    }
}

public class AreaConstructionProgress
{
    public bool Completed { get; set; }

    public DateTime CompleteTime { get; set; }

    public double? TotalConstructionTime { get; set; }
}

public sealed class HideoutSkillRequirement
{
    public string Name { get; set; } = "";

    public double CurrentLevel { get; set; }

    public double RequiredLevel { get; set; }
}
