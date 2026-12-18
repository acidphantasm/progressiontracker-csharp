namespace ProgressionTracker.Services;

using System.Globalization;
using Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Quest;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils.Json;

[Injectable(InjectionType.Singleton)]
public class QuestProgressionReader(
    TemplateTable templates,
    QuestConfig config,
    QuestAvailabilityHelper availability,
    MainStoryChapterHelper chapters,
    LocaleService localeService,
    TradersTable traders)
{
    public Dictionary<string, List<string>> VariableGroups()
    {
        return (templates.VariableGroups ?? []).ToDictionary(group => group.Id.ToString(), group => group.Variables.Select(id => id.ToString()).ToList());
    }

    public bool IsStory(Quest quest)
    {
        return quest.IsStoryQuest == true || chapters.IsStoryChapter(quest.Id) || chapters.ChapterOf(quest.Id) is not null;
    }

    public bool IsInternal(Quest quest)
    {
        return quest.NotDisplayedQuest == true || config.ProfileOnlyQuests.ContainsKey(quest.Id);
    }

    public IEnumerable<string> Contributors(Quest quest)
    {
        var groupIds = (quest.Conditions.AvailableForStart ?? [])
            .Where(condition => condition.ConditionType == "GlobalVariableValue")
            .SelectMany(condition => Targets(condition.Target))
            .Where(Valid)
            .Select(id => new MongoId(id))
            .ToHashSet();
        if (config.HiddenVariableGates.TryGetValue(quest.Id, out var gate))
        {
            AddGate(gate);
        }
        foreach (var groupId in groupIds)
        {
            if (templates.QuestVariables?.TryGetValue(groupId, out var mapping) != true || mapping is null)
            {
                continue;
            }
            foreach (var id in mapping.Quests.Keys.Concat(mapping.Fillers.SelectMany(pool => pool.Quests)))
            {
                yield return id.ToString();
            }
        }
        var tradersNeeded = (quest.Conditions.AvailableForStart ?? [])
            .Where(condition => condition.ConditionType is "TraderStanding" or "TraderLoyalty")
            .SelectMany(condition => Targets(condition.Target))
            .ToHashSet();
        foreach (var candidate in templates.Quests.Values)
        {
            if ((candidate.Rewards?.GetValueOrDefault("Success") ?? []).Any(reward =>
                reward.Type == RewardType.TraderStanding && reward.Value > 0 && tradersNeeded.Contains(reward.Target ?? "")))
            {
                yield return candidate.Id.ToString();
            }
        }

        void AddGate(HiddenVariableGate value)
        {
            if (value.Target is {} target)
            {
                groupIds.Add(target);
            }
            foreach (var alternative in value.AnyOf ?? [])
            {
                AddGate(alternative);
            }
        }
    }

    public QuestAccessInfo Access(PmcData profile, Quest quest, QuestObjectiveEvaluator evaluator)
    {
        var record = profile.Quests?.LastOrDefault(state => state.QId == quest.Id);
        var played = record?.Status is not null and not (QuestStatusEnum.Locked or QuestStatusEnum.AvailableForStart or QuestStatusEnum.AvailableAfter);
        var visible = played || !config.WithheldQuests.Contains(quest.Id)
            && availability.ShowEventQuestToPlayer(quest.Id)
            && !availability.QuestIsForOtherSide(profile.Info?.Side, quest.Id)
            && !availability.QuestIsProfileBlacklisted(profile.Info?.GameVersion, quest.Id)
            && availability.QuestIsProfileWhitelisted(profile.Info?.GameVersion, quest.Id);
        var requirements = Requirements(profile, quest, evaluator);
        return new QuestAccessInfo
        {
            Visible = visible, Available = visible && requirements.All(requirement => requirement.Complete == true), Requirements = requirements
        };
    }

    public List<ProgressRequirement> Requirements(PmcData profile, Quest quest, QuestObjectiveEvaluator evaluator)
    {
        var result = new List<ProgressRequirement>();
        if (profile.TradersInfo?.ContainsKey(quest.TraderId) != true)
        {
            result.Add(new ProgressRequirement("Trader contact", TraderName(quest.TraderId.ToString()), false));
        }
        if ((quest.Conditions.AutoStart?.Count ?? 0) > 0)
        {
            result.Add(new ProgressRequirement("Read the item that starts this quest", "", quest.AutoStartConditionsMet(profile)));
        }
        foreach (var condition in quest.Conditions.AvailableForStart ?? [])
        {
            var target = Targets(condition.Target).FirstOrDefault();
            double? current = null;
            bool? complete;
            string label;
            switch (condition.ConditionType)
            {
                case "TraderLoyalty":
                    current = Valid(target) ? profile.TradersInfo?.GetValueOrDefault(target!)?.LoyaltyLevel ?? 0 : null;
                    label = "Trader loyalty";
                    complete = current.HasValue ? Compare(current.Value, condition) : null;
                    break;
                case "GlobalVariableValue":
                    current = Valid(target) ? chapters.GetVariableValue(profile, target!) : null;
                    label = "Quest progression";
                    complete = current.HasValue ? Compare(current.Value, condition) : null;
                    break;
                case "PrestigeLevel":
                    label = "Prestige level";
                    complete = quest.PrestigeLevelRequirementsMet(profile);
                    break;
                case "Quest":
                    label = "Required quest";
                    current = evaluator.Current(null, condition);
                    complete = current.HasValue ? current > 0 : null;
                    break;
                case "Level":
                case "TraderStanding":
                case "CompletableItem":
                case "HideoutArea":
                case "Skill":
                    label = condition.ConditionType switch
                    {
                        "Level" => "Player level",
                        "TraderStanding" => "Trader standing",
                        "CompletableItem" => "Read required item",
                        "HideoutArea" => "Hideout area",
                        _ => "Skill level"
                    };
                    current = evaluator.Current(null, condition);
                    complete = current.HasValue ? Compare(current.Value, condition) : null;
                    break;
                default:
                    label = "Additional quest requirement";
                    complete = null;
                    break;
            }
            if (condition.ConditionType == "Quest")
            {
                label += ": " + string.Join(" or ", Targets(condition.Target).Select(QuestName));
            }
            else if (condition.ConditionType is "TraderLoyalty" or "TraderStanding")
            {
                label += ": " + TraderName(target);
            }
            result.Add(new ProgressRequirement(label, current.HasValue ? $"{Number(current.Value)} / {Number(QuestObjectiveEvaluator.RequiredValue(condition))}" : "", complete));
        }
        if (quest.TierAccessory is > 1)
        {
            var loyalty = profile.TradersInfo?.GetValueOrDefault(quest.TraderId)?.LoyaltyLevel ?? 0;
            result.Add(new ProgressRequirement("Trader tier", $"{loyalty} / {quest.TierAccessory}", loyalty >= quest.TierAccessory));
        }
        if (config.HiddenVariableGates.ContainsKey(quest.Id))
        {
            result.Add(new ProgressRequirement("Additional progression requirements", "", chapters.HiddenGateMet(quest.Id, profile)));
        }
        return result;
    }

    public QuestMapStatus Status(PmcData profile, Quest quest, QuestObjectiveEvaluator evaluator, QuestAccessInfo access)
    {
        var record = profile.Quests?.LastOrDefault(state => state.QId == quest.Id);
        return record?.Status switch
        {
            QuestStatusEnum.Success => QuestMapStatus.Completed,
            QuestStatusEnum.AvailableForFinish => QuestMapStatus.ReadyToTurnIn,
            QuestStatusEnum.Started when !chapters.IsStoryChapter(quest.Id) && evaluator.IsReady(quest.Id.ToString()) => QuestMapStatus.ReadyToTurnIn,
            QuestStatusEnum.Started => QuestMapStatus.InProgress,
            QuestStatusEnum.FailRestartable => QuestMapStatus.Restartable,
            QuestStatusEnum.Expired => QuestMapStatus.Expired,
            QuestStatusEnum.Fail or QuestStatusEnum.MarkedAsFailed => QuestMapStatus.Failed,
            QuestStatusEnum.AutoStart => QuestMapStatus.AutoStarting,
            _ when record?.AvailableAfter > DateTimeOffset.UtcNow.ToUnixTimeSeconds() => QuestMapStatus.Waiting,
            _ when access.Available => QuestMapStatus.Available,
            _ when access.Requirements.Any(requirement => requirement.Complete is null) => QuestMapStatus.Unknown,
            _ => QuestMapStatus.Locked
        };
    }

    private string QuestName(string id)
    {
        return Valid(id) && templates.Quests.TryGetValue(id, out var quest)
            ? QuestTextResolver.Name(quest, QuestTextResolver.Locale(quest, localeService.GetLocaleDb(), localeService.GetDesiredGameLocale()))
            : "Unavailable quest";
    }

    private string TraderName(string? id)
    {
        var trader = Valid(id) ? traders.GetValueOrDefault(id!) : null;
        return TraderDisplay.Name(id ?? "", trader?.Base.Nickname, trader?.Base.Name, localeService.GetLocaleDb());
    }

    private static bool Valid(string? value)
    {
        return value is not null && MongoId.IsValidMongoId(value);
    }

    private static string Number(double value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static bool Compare(double value, QuestCondition condition)
    {
        var expected = QuestObjectiveEvaluator.RequiredValue(condition);
        return (condition.CompareMethod ?? ">=") switch
        {
            ">=" => value >= expected,
            ">" => value > expected,
            "<=" => value <= expected,
            "<" => value < expected,
            "=" or "==" => Math.Abs(value - expected) < 0.0001,
            "!=" => Math.Abs(value - expected) >= 0.0001,
            _ => false
        };
    }

    public static IEnumerable<string> Targets(ListOrT<string>? target)
    {
        return target?.IsList == true ? target.List ?? [] : target?.IsItem == true && target.Item is not null ? [target.Item] : [];
    }
}
