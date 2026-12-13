namespace ProgressionTracker.Models;

using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils.Json;

public sealed class QuestObjectiveEvaluator
{
    private readonly HashSet<string> _evaluating = [];
    private readonly double _now;
    private readonly PmcData _profile;
    private readonly Dictionary<string, QuestStatus> _quests;
    private readonly Dictionary<string, bool> _ready = new();
    private readonly IReadOnlyDictionary<MongoId, Quest> _templates;
    private readonly TradersTable _traders;

    public QuestObjectiveEvaluator(
        PmcData profile,
        TradersTable traders,
        IReadOnlyDictionary<MongoId, Quest> templates,
        DateTimeOffset? now = null)
    {
        _profile = profile;
        _traders = traders;
        _templates = templates;
        _quests = (profile.Quests ?? [])
            .GroupBy(quest => quest.QId.ToString())
            .ToDictionary(group => group.Key, group => group.Last());
        _now = (now ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds() / 1000d;
    }

    public static bool IsRequired(QuestCondition condition)
    {
        return string.IsNullOrWhiteSpace(condition.ParentId) || condition.IsNecessary == true;
    }

    public static double RequiredValue(QuestCondition condition)
    {
        return condition.ConditionType == "Quest" ? 1 : condition.Value ?? 1;
    }

    public bool IsReady(string questId)
    {
        if (_ready.TryGetValue(questId, out var cached))
        {
            return cached;
        }

        if (!_quests.TryGetValue(questId, out var state))
        {
            return false;
        }

        if (state.Status == QuestStatusEnum.AvailableForFinish)
        {
            return true;
        }

        if (state.Status != QuestStatusEnum.Started || !_evaluating.Add(questId))
        {
            return false;
        }

        try
        {
            var conditions = _templates.GetValueOrDefault(state.QId)?.Conditions.AvailableForFinish;
            var ready = conditions is not null && conditions.Where(IsRequired).All(condition => IsComplete(state, condition));

            _ready[questId] = ready;
            return ready;
        }
        finally
        {
            _evaluating.Remove(questId);
        }
    }

    public bool IsComplete(QuestStatus? state, QuestCondition condition)
    {
        return IsComplete(state, condition, new HashSet<string>());
    }

    private bool IsComplete(QuestStatus? state, QuestCondition condition, HashSet<string> visiting)
    {
        if (state?.Status is QuestStatusEnum.Success or QuestStatusEnum.AvailableForFinish && IsRequired(condition))
        {
            return true;
        }

        if (!visiting.Add(condition.Id.ToString()))
        {
            return false;
        }

        try
        {
            var current = Current(state, condition);
            var completed = current.HasValue ? Matches(current.Value, condition) : state?.CompletedConditions?.Contains(condition.Id.ToString()) == true;
            if (!completed || state is null)
            {
                return completed;
            }

            var children = _templates.GetValueOrDefault(state.QId)?.Conditions.AvailableForFinish ?? [];
            return children
                .Where(child => child.ParentId == condition.Id.ToString() && IsRequired(child))
                .All(child => IsComplete(state, child, visiting));
        }
        finally
        {
            visiting.Remove(condition.Id.ToString());
        }
    }

    public double? Current(QuestStatus? state, QuestCondition condition)
    {
        var target = Targets(condition.Target).FirstOrDefault();
        switch (condition.ConditionType)
        {
            case "Skill":
                var skill = _profile.Skills?.Common.FirstOrDefault(candidate => string.Equals(candidate.Id.ToString(), target, StringComparison.OrdinalIgnoreCase));
                return skill is not null
                    ? Math.Floor(skill.Progress / 100)
                    : null;

            case "Level":
                return _profile.Info?.Level;

            case "TraderStanding":
                return IsMongoId(target) && _profile.TradersInfo?.TryGetValue(target!, out var standing) == true
                    ? standing.Standing
                    : null;

            case "TraderLoyalty":
                if (!IsMongoId(target) || _profile.TradersInfo?.TryGetValue(target!, out var trader) != true)
                {
                    return null;
                }
                _traders.TryGetValue(target!, out var definition);
                return TraderLoyalty.Calculate(
                    _profile.Info?.Level ?? 0,
                    trader?.SalesSum ?? 0,
                    trader?.Standing ?? 0,
                    definition?.Base.LoyaltyLevels,
                    trader?.LoyaltyLevel ?? 0);

            case "Quest":
                return QuestProgress(condition);

            case "CompleteCondition":
                return target is not null && state?.CompletedConditions is {} completed
                    ? completed.Contains(target) ? 1 : 0
                    : null;

            case "GlobalVariableValue":
                return IsMongoId(target) && _profile.Variables is {} variables
                    ? variables.GetValueOrDefault(target!)
                    : null;

            case "ExamineItem":
                return IsMongoId(target) && _profile.Encyclopedia is {} encyclopedia
                    ? encyclopedia.GetValueOrDefault(target!) ? 1 : 0
                    : null;

            case "HideoutArea":
                return condition.AreaType is {} area && _profile.Hideout?.Areas is {} areas
                    ? areas.FirstOrDefault(candidate => candidate.Type == area)?.Level
                    : null;

            default:
                return CounterProgress(state, condition);
        }
    }

    private double? QuestProgress(QuestCondition condition)
    {
        var targets = Targets(condition.Target).ToList();
        if (targets.Count == 0 || condition.Status is null)
        {
            return null;
        }

        var unknown = false;
        foreach (var target in targets)
        {
            if (!_quests.TryGetValue(target, out var quest) || _evaluating.Contains(target))
            {
                unknown = true;
                continue;
            }

            var status = quest.Status == QuestStatusEnum.Started && IsReady(target)
                ? QuestStatusEnum.AvailableForFinish
                : quest.Status;

            if (!condition.Status.Contains(status))
            {
                continue;
            }

            if (condition.AvailableAfter is not > 0)
            {
                return 1;
            }

            if (!quest.StatusTimers.TryGetValue(status, out var changedAt))
            {
                unknown = true;
                continue;
            }

            if (changedAt + condition.AvailableAfter.Value <= _now)
            {
                return 1;
            }
        }

        return unknown ? null : 0;
    }

    private double? CounterProgress(QuestStatus? state, QuestCondition condition)
    {
        if (_profile.TaskConditionCounters?.TryGetValue(condition.Id, out var counter) != true || counter is null)
        {
            return null;
        }

        if (state is not null && counter.SourceId is {} source && source != state.QId)
        {
            return null;
        }

        return counter.Value;
    }

    private static bool Matches(double current, QuestCondition condition)
    {
        var actual = (double)(float)current;
        var required = (double)(float)RequiredValue(condition);

        if (!double.IsFinite(actual) || !double.IsFinite(required))
        {
            return false;
        }

        return (condition.CompareMethod ?? ">=") switch
        {
            ">=" => actual >= required,
            ">" => actual > required,
            "<=" => actual <= required,
            "<" => actual < required,
            "=" or "==" => Math.Abs(actual - required) < float.Epsilon,
            "!=" => Math.Abs(actual - required) >= float.Epsilon,
            _ => false
        };
    }

    private static bool IsMongoId(string? value)
    {
        return value is not null && MongoId.IsValidMongoId(value);
    }

    private static IEnumerable<string> Targets(ListOrT<string>? input)
    {
        return input?.IsList == true
            ? input.List ?? []
            : input?.IsItem == true && input.Item is not null
                ? [input.Item]
                : [];
    }
}
