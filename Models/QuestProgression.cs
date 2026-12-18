namespace ProgressionTracker.Models;

using SPTarkov.Server.Core.Models.Enums;

public sealed record ProgressRequirement(string Label, string Progress, bool? Complete);

public sealed class QuestAccessInfo
{
    public bool Visible { get; init; }
    public bool Available { get; init; }
    public List<ProgressRequirement> Requirements { get; init; } = [];
}

public sealed class StoryChapterProgress
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public QuestMapStatus Status { get; init; }
    public bool FinalStepComplete { get; init; }
    public bool Ordered { get; init; } = true;
    public List<StoryStepProgress> Steps { get; init; } = [];
    public List<StoryNoteProgress> Notes { get; init; } = [];
    public int ResolvedSteps
    {
        get
        {
            return Steps.Count(step => step.Complete);
        }
    }
    public int AvailableSteps
    {
        get
        {
            return Steps.Count(step => step.Tasks.Any(task => task.Exists));
        }
    }
}

public sealed class StoryStepProgress
{
    public int Number { get; init; }
    public bool Complete
    {
        get
        {
            return Tasks.Any(task => task.NativeStatus == QuestStatusEnum.Success);
        }
    }
    public List<StoryTaskProgress> Tasks { get; init; } = [];
}

public sealed class StoryTaskProgress
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string TraderId { get; init; } = "";
    public bool Exists { get; init; }
    public bool Hidden { get; init; }
    public bool DialogueAcceptance { get; init; }
    public bool BriefingRead { get; init; }
    public bool RouteClosed { get; set; }
    public QuestStatusEnum? NativeStatus { get; init; }
    public QuestMapStatus Status { get; init; }
    public List<ProgressRequirement> Requirements { get; init; } = [];
}

public sealed record StoryNoteProgress(string Id, string Name, bool Found, bool Read);
