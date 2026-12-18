namespace ProgressionTracker.Services;

using Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Quest;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;

[Injectable(InjectionType.Singleton)]
public class StoryProgressReader
{
    private readonly MainStoryChapterHelper _chapters;
    private readonly LocaleService _locales;
    private readonly QuestProgressionReader _progression;
    private readonly TemplateTable _templates;

    public StoryProgressReader(
        TemplateTable templates,
        MainStoryChapterHelper chapters,
        QuestProgressionReader progression,
        LocaleService locales)
    {
        _templates = templates;
        _chapters = chapters;
        _progression = progression;
        _locales = locales;
    }

    public List<StoryChapterProgress> Read(PmcData profile, QuestObjectiveEvaluator evaluator)
    {
        var result = new List<StoryChapterProgress>();
        var records = (profile.Quests ?? []).GroupBy(record => record.QId).ToDictionary(group => group.Key, group => group.Last());
        var ordered = (_templates.MainQuests?.Chapters ?? []).Select(chapter => chapter.ChapterId)
            .Concat((_templates.MainQuestNotes ?? []).Select(note => new MongoId(note.ChapterId))).Distinct();
        foreach (var chapterId in ordered)
        {
            if (!_templates.Quests.TryGetValue(chapterId, out var chapter))
            {
                continue;
            }
            var taskIds = _chapters.ChapterTasks(chapterId);
            var steps = new List<StoryStepProgress>();
            for (var end = taskIds.Count - 1; end >= 0;)
            {
                var start = StepStart(taskIds, end);
                var tasks = new List<StoryTaskProgress>();
                for (var index = start; index <= end; index++)
                {
                    var id = taskIds[index];
                    records.TryGetValue(id, out var record);
                    if (!_templates.Quests.TryGetValue(id, out var task))
                    {
                        tasks.Add(new StoryTaskProgress
                        {
                            Id = id.ToString(), Name = "Unavailable story step", Status = QuestMapStatus.Unknown
                        });
                        continue;
                    }
                    var access = _progression.Access(profile, task, evaluator);
                    var status = _progression.Status(profile, task, evaluator, access);
                    var closed = _chapters.FailConditionsMet(profile, task);
                    if (record is null || record.Status is QuestStatusEnum.Locked or QuestStatusEnum.AvailableForStart or QuestStatusEnum.AvailableAfter)
                    {
                        var chapterComplete = records.GetValueOrDefault(chapterId)?.Status == QuestStatusEnum.Success;
                        var explicitStart = (task.Conditions.AvailableForStart ?? []).Any(condition => condition.ConditionType == "Quest");
                        var predecessor = _chapters.PredecessorCompleted(profile, chapterId, id)
                                          || _chapters.AcceptedInDialogue(id) && _chapters.AwaitedByRunningTask(profile, id);
                        var canOpen = !chapterComplete && !closed && access.Available
                                      && (explicitStart || records.GetValueOrDefault(chapterId)?.Status == QuestStatusEnum.Started && predecessor);

                        status = record?.AvailableAfter > DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                            ? QuestMapStatus.Waiting
                            : canOpen
                                ? QuestMapStatus.Available
                                : QuestMapStatus.Locked;
                    }
                    tasks.Add(new StoryTaskProgress
                    {
                        Id = id.ToString(),
                        Name = Name(task),
                        TraderId = task.TraderId.ToString(),
                        Exists = _chapters.IsAvailableTask(id),
                        Hidden = task.NotDisplayedQuest == true,
                        DialogueAcceptance = _chapters.AcceptedInDialogue(id),
                        BriefingRead = profile.ReadQuestData?.Contains(id) == true,
                        NativeStatus = record?.Status,
                        Status = status,
                        RouteClosed = closed && record?.Status != QuestStatusEnum.Success,
                        Requirements = access.Requirements
                    });
                }
                if (tasks.Any(task => task.NativeStatus == QuestStatusEnum.Success))
                {
                    foreach (var alternative in tasks.Where(task => task.NativeStatus != QuestStatusEnum.Success))
                    {
                        alternative.RouteClosed = true;
                    }
                }
                steps.Insert(0, new StoryStepProgress
                {
                    Number = start + 1, Tasks = tasks
                });
                end = start - 1;
            }
            var numbered = steps.Select((step, index) => new StoryStepProgress
            {
                Number = index + 1, Tasks = step.Tasks
            }).ToList();
            var chapterNotes = (_templates.MainQuestNotes ?? []).Where(note => note.ChapterId == chapterId)
                .Select(note => new StoryNoteProgress(note.Id.ToString(), NoteName(note.Id.ToString()),
                    profile.QuestNotes?.ContainsKey(note.Id) == true, profile.QuestNotes?.GetValueOrDefault(note.Id) == true)).ToList();
            var chapterStatus = records.GetValueOrDefault(chapterId)?.Status switch
            {
                QuestStatusEnum.Success => QuestMapStatus.Completed,
                QuestStatusEnum.Started => QuestMapStatus.InProgress,
                QuestStatusEnum.AvailableForFinish => QuestMapStatus.ReadyToTurnIn,
                _ when numbered.Any(step => step.Tasks.Any(task => task.Status is QuestMapStatus.InProgress or QuestMapStatus.ReadyToTurnIn)) => QuestMapStatus.InProgress,
                _ when numbered.Any(step => step.Tasks.Any(task => task.Status == QuestMapStatus.Available && !task.RouteClosed)) => QuestMapStatus.Available,
                _ => QuestMapStatus.Locked
            };
            result.Add(new StoryChapterProgress
            {
                Id = chapterId.ToString(),
                Name = Name(chapter),
                Status = chapterStatus,
                FinalStepComplete = _chapters.FinalStepDone(profile, taskIds),
                Steps = numbered,
                Notes = chapterNotes
            });
        }
        var assigned = result.SelectMany(chapter => chapter.Steps).SelectMany(step => step.Tasks).Select(task => task.Id).ToHashSet();
        var additional = new List<StoryStepProgress>();
        foreach (var quest in _templates.Quests.Values.Where(quest => quest.IsStoryQuest == true
                                                                      && !_chapters.IsStoryChapter(quest.Id) && !assigned.Contains(quest.Id.ToString())))
        {
            var access = _progression.Access(profile, quest, evaluator);
            additional.Add(new StoryStepProgress
            {
                Number = additional.Count + 1,
                Tasks =
                [
                    new StoryTaskProgress
                    {
                        Id = quest.Id.ToString(),
                        Name = Name(quest),
                        TraderId = quest.TraderId.ToString(),
                        Exists = _chapters.IsAvailableTask(quest.Id),
                        Hidden = quest.NotDisplayedQuest == true,
                        DialogueAcceptance = _chapters.AcceptedInDialogue(quest.Id),
                        BriefingRead = profile.ReadQuestData?.Contains(quest.Id) == true,
                        NativeStatus = records.GetValueOrDefault(quest.Id)?.Status,
                        Status = _progression.Status(profile, quest, evaluator, access),
                        Requirements = access.Requirements
                    }
                ]
            });
        }
        if (additional.Count > 0)
        {
            result.Add(new StoryChapterProgress
            {
                Id = "additional-story-quests",
                Name = "Additional story quests",
                Ordered = false,
                Status = additional.All(step => step.Complete) ? QuestMapStatus.Completed : QuestMapStatus.InProgress,
                Steps = additional
            });
        }
        return result;
    }

    // The host registers derived helpers as replacements for their base type. Keep these layout
    // queries local rather than subclassing MainStoryChapterHelper and replacing the game's service.
    private int StepStart(List<MongoId> tasks, int index)
    {
        while (index > 0 && (FailsOnSuccessOf(tasks[index], tasks[index - 1])
                             || StartedFromOutside(tasks[index], tasks) && StartedFromOutside(tasks[index - 1], tasks)))
        {
            index--;
        }
        return index;
    }

    private bool FailsOnSuccessOf(MongoId taskId, MongoId previous)
    {
        return (_templates.Quests.GetValueOrDefault(taskId)?.Conditions.Fail ?? [])
            .Any(condition => condition.IsQuestConditionOn(previous) && condition.Status?.Contains(QuestStatusEnum.Success) == true);
    }

    private bool StartedFromOutside(MongoId taskId, List<MongoId> tasks)
    {
        var prerequisites = (_templates.Quests.GetValueOrDefault(taskId)?.Conditions.AvailableForStart ?? []).GetQuestTargets();
        return prerequisites.Count > 0 && prerequisites.All(id => !tasks.Contains(id));
    }

    private string Name(Quest quest)
    {
        return QuestTextResolver.Name(quest, QuestTextResolver.Locale(quest, _locales.GetLocaleDb(), _locales.GetDesiredGameLocale()));
    }

    private string NoteName(string id)
    {
        var locale = _locales.GetLocaleDb();
        return locale.GetValueOrDefault($"{id} name") ?? locale.GetValueOrDefault(id) ?? "Story note";
    }
}
