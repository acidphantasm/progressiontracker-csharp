namespace ProgressionTracker;

using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using Globals;
using Models;
using Services;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Enums.Hideout;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Utils.Json;
using Web.Core;
using Path=Path;

[Injectable(InjectionType = InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad)]
public class ProgressionTrackerOnLoad(
    ISptLogger<ProgressionTrackerOnLoad> logger,
    TemplateTable templateTable,
    HideoutTable hideoutTable,
    TradersTable tradersTable,
    ProfileHelper profileHelper,
    ItemHelper itemHelper,
    ModHelper modHelper,
    LocaleService localeService,
    QuestProgressionReader progressionReader,
    StoryProgressReader storyReader) : IOnLoad, IOnUpdate
{

    private const string CollectorId = "5c51aac186f77432ea65c552";
    private const string QuestIconSourceRelativePath = "SPT_Data/images/quest/icon";
    private const long FirstServerStartupValue = 1767419877;
    public readonly Dictionary<string, QuestNode> QuestGraph = new();

    public readonly Dictionary<string, string> RequiredCollectorItems = new();
    public readonly Dictionary<string, string> RequiredCollectorQuests = new();

    public readonly ConcurrentDictionary<string, string> TraderIdToName = new();
    private readonly Dictionary<string, string> _cachedHideoutItemNameMap = new();

    private readonly Lock _refreshLock = new();

    private readonly ConcurrentDictionary<(string ModPath, string TraderId), string> _traderImageUrls = new();
    private volatile bool _loaded;
    private string _modPath = string.Empty;
    private ProgressionSnapshot _snapshot = new();

    public ProgressionSnapshot Snapshot
    {
        get
        {
            return Volatile.Read(ref _snapshot);
        }
    }

    public IEnumerable<KeyValuePair<string, string>> QuestTraders
    {
        get
        {
            return QuestGraph.Values
                .Select(q => q.TraderId)
                .Distinct()
                .Select(id => new KeyValuePair<string, string>(id, GetTraderName(id)));
        }
    }

    private DateTime LastUpdateCheck
    {
        get
        {
            return Snapshot.UpdatedAt;
        }
    }

    public DateTime LastUpdateCheckCollectorQuests
    {
        get
        {
            return Snapshot.UpdatedAt;
        }
    }

    public Task OnLoadAsync(CancellationToken token)
    {
        _modPath = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        GetCollectorRequirements();
        BuildQuestGraph();
        MarkKappaRequiredQuests();
        MarkKappaContributors();
        CacheTraderNames();
        AssignQuestMapLayout();
        CacheHideoutItemRequirementNames();
        GetProfileStatusInformation();
        _loaded = true;
        return Task.CompletedTask;
    }

    public Task<bool> OnUpdateAsync(long timeSinceLastRun, CancellationToken token)
    {
        if (timeSinceLastRun < ModConfig.Config.ConfigAppSettings.UpdateTimer)
        {
            return Task.FromResult(false);
        }

        GetProfileStatusInformation();
        NotifyProgressionUpdated();
        if (!ModConfig.Config.ConfigAppSettings.LogUpdatesInConsole)
        {
            return Task.FromResult(true);
        }

        var lastRunText = timeSinceLastRun == FirstServerStartupValue ? "Now" : LastUpdateCheck.ToString("g", CultureInfo.InvariantCulture);
        logger.Success($"[ProgressionTracker] Updating Profile Data... Last Update Time : {lastRunText}");

        return Task.FromResult(true);
    }

    public event Action? OnProgressionUpdated;

    public string GetHideoutAreaName(HideoutAreas area)
    {
        var visibleArea = area == HideoutAreas.WeaponStandSecondary ? HideoutAreas.WeaponStand : area;
        var key = $"hideout_area_{(int)visibleArea}_name";

        var locale = localeService.GetLocaleDb();
        return locale.TryGetValue(key, out var name) && !string.IsNullOrWhiteSpace(name) && name != key
            ? name
            : TrackerView.AreaName(visibleArea);
    }

    private void CacheHideoutItemRequirementNames()
    {
        var hideoutAreas = hideoutTable.Areas;
        var itemTemplateIds = hideoutAreas
            .Where(area => area.Stages is not null)
            .SelectMany(area => area.Stages!.Values)
            .Where(stage => stage.Requirements != null)
            .SelectMany(stage => stage.Requirements ?? [])
            .Where(req => req.Type == "Item")
            .Select(req => req.TemplateId)
            .Distinct();

        foreach (var tpl in itemTemplateIds)
        {
            if (!_cachedHideoutItemNameMap.ContainsKey(tpl))
            {
                _cachedHideoutItemNameMap[tpl] = itemHelper.GetItemName(tpl);
            }
        }
    }

    private void GetCollectorRequirements()
    {
        var allQuests = templateTable.Quests;
        if (!allQuests.TryGetValue(CollectorId, out var collector))
        {
            logger.Warning("[ProgressionTracker] Collector is missing from the quest database.");
            return;
        }

        foreach (var requiredCondition in collector.Conditions.AvailableForFinish)
        {
            if (requiredCondition.ConditionType != "HandoverItem")
            {
                continue;
            }

            foreach (var itemId in Targets(requiredCondition.Target))
            {
                var itemName = itemHelper.GetItemName(itemId);
                RequiredCollectorItems[itemId] = itemName;
            }
        }

        foreach (var requiredQuest in collector.Conditions.AvailableForStart)
        {
            if (requiredQuest.ConditionType != "Quest")
            {
                continue;
            }

            var questId = FirstOrDefault(requiredQuest.Target);
            if (questId is null)
            {
                continue;
            }

            if (!allQuests.TryGetValue(questId, out var quest))
            {
                continue;
            }

            var questName = GetQuestName(quest);
            RequiredCollectorQuests[questId] = questName;
        }
    }

    private List<QuestDisplayInfo> GetActiveQuestDisplayData(
        PmcData pmc,
        Dictionary<string, bool> active,
        QuestObjectiveEvaluator evaluator)
    {
        var result = new List<QuestDisplayInfo>();
        if (!active.Values.Any(value => value))
        {
            return result;
        }

        foreach (var (questId, inProgress) in active)
        {
            if (!inProgress || !templateTable.Quests.TryGetValue(questId, out var quest))
            {
                continue;
            }

            var localeDb = QuestLocale(quest);
            var status = pmc.Quests?.LastOrDefault(q => q.QId.ToString() == questId);
            var info = new QuestDisplayInfo
            {
                QuestId = questId, QuestName = GetQuestName(quest)
            };
            foreach (var condition in quest.Conditions.AvailableForFinish ?? [])
            {
                var completed = evaluator.IsComplete(status, condition);
                var required = QuestObjectiveEvaluator.RequiredValue(condition);
                var current = completed ? required : evaluator.Current(status, condition);
                info.Conditions.Add(new QuestConditionDisplay
                {
                    ConditionId = condition.Id.ToString(),
                    Text = BuildObjectiveText(condition, localeDb),
                    Completed = completed,
                    Current = current,
                    Required = required,
                    IsOptional = !QuestObjectiveEvaluator.IsRequired(condition)
                });
            }

            result.Add(info);
        }

        return result;
    }

    private static IEnumerable<string> Targets(ListOrT<string>? input)
    {
        return input?.IsList == true
            ? input.List ?? []
            : input?.IsItem == true && input.Item is not null
                ? [input.Item]
                : [];
    }

    private static string? FirstOrDefault(ListOrT<string>? input)
    {
        if (input?.IsList == true && input.List?.Count > 0)
        {
            return input.List[0];
        }

        return input?.IsItem == true ? input.Item : null;

    }

    private void GetProfileStatusInformation()
    {
        lock (_refreshLock)
        {
            var next = new ProgressionSnapshot();
            foreach (var (id, profile) in profileHelper.GetProfiles())
            {
                var pmc = profile.CharacterData?.PmcData;
                var name = pmc?.Info?.Nickname;
                if (string.IsNullOrWhiteSpace(name) || name.Contains("headless_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var profileId = id.ToString();
                try
                {
                    var quests = pmc!.Quests?.ToList() ?? [];
                    next.ProfileCollectorQuestsInProgressStatus[profileId] = RequiredCollectorQuests.Keys.ToDictionary(
                        quest => quest,
                        quest => quests.Any(s => s.QId.ToString() == quest && s.Status is QuestStatusEnum.Started or QuestStatusEnum.AvailableForFinish));
                    next.ProfileCollectorQuestsCompletedStatus[profileId] = RequiredCollectorQuests.Keys.ToDictionary(q => q, q => quests.Any(s => s.QId.ToString() == q && s.Status == QuestStatusEnum.Success));

                    var evaluator = new QuestObjectiveEvaluator(pmc, tradersTable, templateTable.Quests, variableGroups: progressionReader.VariableGroups());
                    next.ProfileNativeQuestStatus[profileId] = quests.GroupBy(q => q.QId.ToString()).ToDictionary(group => group.Key, group => group.Last().Status);
                    next.ProfileStoryLocked[profileId] = profile.SptData?.TutorialCompleted is null;
                    next.ProfileStoryChapters[profileId] = storyReader.Read(pmc, evaluator);
                    next.ProfileQuestAccess[profileId] = templateTable.Quests.Values
                        .Where(quest => QuestGraph.ContainsKey(quest.Id.ToString()))
                        .ToDictionary(quest => quest.Id.ToString(), quest => progressionReader.Access(pmc, quest, evaluator));
                    if (templateTable.Quests.TryGetValue(CollectorId, out var collector))
                    {
                        next.ProfileCollectorAccess[profileId] = progressionReader.Requirements(pmc, collector, evaluator);
                    }
                    var activeDisplays = GetActiveQuestDisplayData(
                        pmc,
                        quests
                            .Where(q => q.Status is QuestStatusEnum.Started or QuestStatusEnum.AvailableForFinish)
                            .DistinctBy(q => q.QId)
                            .ToDictionary(q => q.QId.ToString(), _ => true),
                        evaluator);

                    next.ProfileQuestObjectives[profileId] = activeDisplays.ToDictionary(q => q.QuestId, q => q.Conditions);
                    next.CollectorInProgressDisplay[profileId] = activeDisplays.Where(q => RequiredCollectorQuests.ContainsKey(q.QuestId)).ToList();
                    next.ProfileTraderLoyaltyStatus[profileId] = new Dictionary<string, int>();
                    next.ProfileTraderStandingStatus[profileId] = new Dictionary<string, double>();

                    foreach (var (traderId, trader) in pmc.TradersInfo ?? [])
                    {
                        tradersTable.TryGetValue(traderId, out var definition);
                        next.ProfileTraderLoyaltyStatus[profileId][traderId.ToString()] = TraderLoyalty.Calculate(
                            pmc.Info?.Level ?? 0,
                            trader.SalesSum ?? 0,
                            trader.Standing ?? 0,
                            definition?.Base.LoyaltyLevels,
                            trader.LoyaltyLevel ?? 0);

                        next.ProfileTraderStandingStatus[profileId][traderId.ToString()] = trader.Standing ?? 0;
                    }

                    UpdateQuestMapStatusForProfile(next, profileId, quests, pmc.Info?.Level ?? 0, evaluator);
                    UpdateRequiredHideoutItemsForProfile(next, profileId, pmc);
                    UpdateInventoryData(next, profileId, pmc, evaluator);

                    next.ProfilesIdToName[profileId] = name;
                    next.ProfileDetails[profileId] = new ProfileOverview
                    {
                        Level = pmc.Info?.Level ?? 0, Side = pmc.Info?.Side ?? "", Experience = pmc.Info?.Experience ?? 0
                    };
                }
                catch (Exception ex)
                {
                    logger.Error($"[ProgressionTracker] Could not refresh profile {profileId}: {ex.Message}");
                }
            }

            next.UpdatedAt = DateTime.Now;
            Volatile.Write(ref _snapshot, next);
        }
    }

    public void RefreshProfileData()
    {
        if (!_loaded || ProgressionReadScope.IsProcessing)
        {
            return;
        }

        try
        {
            GetProfileStatusInformation();
            NotifyProgressionUpdated();
        }
        catch (Exception ex)
        {
            logger.Error($"[ProgressionTracker] Could not refresh profile data: {ex.Message}");
        }
    }

    private void NotifyProgressionUpdated()
    {
        foreach (var subscriber in OnProgressionUpdated?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action)subscriber)();
            }
            catch (Exception ex)
            {
                logger.Warning($"[ProgressionTracker] UI refresh failed: {ex.Message}");
            }
        }
    }

    private void BuildQuestGraph()
    {
        var allQuests = templateTable.Quests;
        foreach (var (questId, quest) in allQuests)
        {
            if (progressionReader.IsStory(quest) || progressionReader.IsInternal(quest))
            {
                continue;
            }

            var node = new QuestNode
            {
                QuestId = questId, QuestName = GetQuestName(quest), TraderId = quest.TraderId
            };

            foreach (var condition in quest.Conditions.AvailableForStart)
            {
                switch (condition.ConditionType)
                {
                    case "Quest":
                        {
                            var targets = Targets(condition.Target).ToList();
                            node.Prerequisites.AddRange(targets.Where(id => !node.Prerequisites.Contains(id)));
                            node.QuestRequirements.Add(new QuestRequirement
                            {
                                QuestIds = targets, Statuses = condition.Status?.ToHashSet() ?? [QuestStatusEnum.Success], DelaySeconds = Math.Max(0, condition.AvailableAfter ?? 0)
                            });
                            break;
                        }

                    case "Level":
                        if (condition.Value is not null)
                        {
                            node.LevelRequirements.Add(new LevelRequirement
                            {
                                CompareMethod = condition.CompareMethod ?? ">=", Value = condition.Value.Value
                            });
                            if (condition.CompareMethod is null or ">=" or ">")
                            {
                                node.MinPlayerLevel = Math.Max(node.MinPlayerLevel, (int)condition.Value);
                            }
                        }
                        break;

                    case "TraderStanding":
                        {
                            var traderId = FirstOrDefault(condition.Target);
                            if (traderId is not null && condition.Value is not null)
                            {
                                node.TraderStandingRequirements.Add(new TraderRequirement
                                {
                                    TraderId = traderId, CompareMethod = condition.CompareMethod ?? ">=", Value = condition.Value.Value
                                });
                            }
                            break;
                        }

                    case "TraderLoyalty":
                        {
                            var traderId = FirstOrDefault(condition.Target);
                            if (traderId is not null && condition.Value is not null)
                            {
                                node.TraderLoyaltyRequirements.Add(new TraderRequirement
                                {
                                    TraderId = traderId, CompareMethod = condition.CompareMethod ?? ">=", Value = condition.Value.Value
                                });
                            }
                            break;
                        }

                    default:
                        node.HasUnsupportedStartRequirements = true;
                        break;
                }
            }

            QuestGraph[questId] = node;
        }

        foreach (var node in QuestGraph.Values)
        {
            foreach (var prereqId in node.Prerequisites)
            {
                if (QuestGraph.TryGetValue(prereqId, out var prereqNode))
                {
                    prereqNode.Unlocks.Add(node.QuestId);
                }
            }
        }

    }

    private void MarkKappaRequiredQuests()
    {
        var visited = new HashSet<string>();
        var pending = new Queue<string>();
        pending.Enqueue(CollectorId);
        while (pending.TryDequeue(out var id))
        {
            if (!visited.Add(id) || !QuestGraph.TryGetValue(id, out var node))
            {
                continue;
            }
            foreach (var requirement in node.QuestRequirements)
            {
                foreach (var prerequisite in requirement.QuestIds)
                {
                    if (!QuestGraph.TryGetValue(prerequisite, out var parent))
                    {
                        continue;
                    }
                    if (requirement.QuestIds.Count == 1)
                    {
                        parent.KappaRequired = true;
                        pending.Enqueue(prerequisite);
                    }
                    else
                    {
                        parent.KappaContributor = true;
                    }
                }
            }
        }
    }

    private void MarkKappaContributors()
    {
        var pending = new Queue<string>(QuestGraph.Values.Where(node => node.KappaRequired || node.KappaContributor || node.QuestId == CollectorId).Select(node => node.QuestId));
        var visited = new HashSet<string>();
        while (pending.TryDequeue(out var id))
        {
            if (!visited.Add(id) || !templateTable.Quests.TryGetValue(id, out var quest))
            {
                continue;
            }
            if (QuestGraph.TryGetValue(id, out var current) && current.KappaContributor)
            {
                foreach (var prerequisite in current.Prerequisites)
                {
                    if (QuestGraph.TryGetValue(prerequisite, out var parent))
                    {
                        parent.KappaContributor = true;
                        pending.Enqueue(prerequisite);
                    }
                }
            }
            foreach (var contributorId in progressionReader.Contributors(quest))
            {
                if (QuestGraph.TryGetValue(contributorId, out var contributor))
                {
                    contributor.KappaContributor = true;
                    pending.Enqueue(contributorId);
                    foreach (var prerequisite in contributor.Prerequisites)
                    {
                        if (QuestGraph.TryGetValue(prerequisite, out var parent))
                        {
                            parent.KappaContributor = true;
                            pending.Enqueue(prerequisite);
                        }
                    }
                }
            }
        }
    }

    private void CacheTraderNames()
    {
        foreach (var id in tradersTable.Keys.Select(id => id.ToString()).Concat(QuestGraph.Values.Select(q => q.TraderId)).Distinct())
        {
            GetTraderName(id);
        }
    }

    public string GetTraderName(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return "Trader";
        }

        Trader? trader = null;
        if (MongoId.IsValidMongoId(id))
        {
            tradersTable.TryGetValue(id, out trader);
        }

        var name = TraderDisplay.Name(
            id,
            trader?.Base.Nickname,
            trader?.Base.Name,
            localeService.GetLocaleDb(),
            TraderIdToName.GetValueOrDefault(id));

        TraderIdToName[id] = name;
        return name;
    }

    private void AssignQuestMapLayout()
    {
        var memo = new Dictionary<string, int>();
        var visiting = new HashSet<string>();

        int GetProgressionTier(string questId)
        {
            if (memo.TryGetValue(questId, out var cached))
            {
                return cached;
            }

            if (!QuestGraph.TryGetValue(questId, out var node))
            {
                return 0;
            }

            if (!visiting.Add(questId))
            {
                return 0;
            }

            var prerequisites = node.Prerequisites.Where(id => QuestGraph.ContainsKey(id)).ToList();
            node.Tier = prerequisites.Count == 0 ? 0 : prerequisites.Select(GetProgressionTier).Max() + 1;
            visiting.Remove(questId);
            memo[questId] = node.Tier;
            return node.Tier;
        }

        foreach (var node in QuestGraph.Values)
        {
            GetProgressionTier(node.QuestId);
        }
    }

    private void UpdateQuestMapStatusForProfile(
        ProgressionSnapshot data,
        string profileId,
        List<QuestStatus> quests,
        int playerLevel,
        QuestObjectiveEvaluator evaluator)
    {
        var statusMap = new Dictionary<string, QuestMapStatus>();
        foreach (var node in QuestGraph.Values)
        {
            if (!templateTable.Quests.TryGetValue(node.QuestId, out var quest))
            {
                continue;
            }
            var access = data.ProfileQuestAccess[profileId][node.QuestId];
            statusMap[node.QuestId] = progressionReader.Status(evaluator.Profile, quest, evaluator, access);
        }
        data.ProfileQuestMapStatus[profileId] = statusMap;
    }

    public string GetTraderImageUrl(string? traderId)
    {
        const string placeholder = "/acidphantasm-progressiontracker/images/traders/blank.png";
        if (string.IsNullOrWhiteSpace(_modPath) || string.IsNullOrWhiteSpace(traderId) || traderId.Length != 24
            || !traderId.All(Uri.IsHexDigit))
        {
            return placeholder;
        }

        return _traderImageUrls.GetOrAdd(
            (_modPath, traderId),
            key => File.Exists(Path.Combine(key.ModPath, "wwwroot", "images", "traders", key.TraderId + ".png"))
                ? $"/acidphantasm-progressiontracker/images/traders/{key.TraderId}.png"
                : placeholder);
    }

    public QuestDetailInfo GetQuestDetail(string questId)
    {
        var detail = new QuestDetailInfo
        {
            QuestId = questId
        };
        if (!templateTable.Quests.TryGetValue(questId, out var quest))
        {
            detail.QuestName = "Unknown Quest";
            return detail;
        }

        var localeDb = QuestLocale(quest);
        detail.QuestName = GetQuestName(quest);
        detail.IsStory = progressionReader.IsStory(quest);
        localeDb.TryGetValue($"{questId} description", out var localizedDescription);
        detail.Description = localizedDescription ?? "";
        detail.TraderName = GetTraderName(quest.TraderId);

        if (QuestGraph.TryGetValue(questId, out var node))
        {
            detail.MinPlayerLevel = node.MinPlayerLevel;
            detail.KappaRequired = node.KappaRequired;
            detail.KappaContributor = node.KappaContributor;
            detail.Prerequisites = node.Prerequisites
                .Select(p => QuestGraph.TryGetValue(p, out var prereqNode)
                    ? new QuestLinkInfo
                    {
                        QuestId = p, QuestName = prereqNode.QuestName, Exists = true
                    }
                    : new QuestLinkInfo
                    {
                        QuestId = p, QuestName = templateTable.Quests.TryGetValue(p, out var source) ? GetQuestName(source) : "Unavailable quest", Exists = source is not null, IsStory = source is not null && progressionReader.IsStory(source)
                    })
                .ToList();

            detail.Unlocks = node.Unlocks
                .Select(u => QuestGraph.TryGetValue(u, out var unlockNode)
                    ? new QuestLinkInfo
                    {
                        QuestId = u, QuestName = unlockNode.QuestName, Exists = true
                    }
                    : new QuestLinkInfo
                    {
                        QuestId = u, QuestName = "Unknown Quest", Exists = false
                    })
                .ToList();
        }

        if (detail.Prerequisites.Count == 0)
        {
            detail.Prerequisites = quest.Conditions.AvailableForStart
                .Where(condition => condition.ConditionType == "Quest")
                .SelectMany(condition => Targets(condition.Target))
                .Distinct()
                .Select(id => Link(id))
                .ToList();
        }
        foreach (var story in templateTable.Quests.Values.Where(progressionReader.IsStory))
        {
            if (story.Conditions.AvailableForStart.Any(condition =>
                condition.ConditionType == "Quest" && Targets(condition.Target).Contains(questId)))
            {
                detail.Unlocks.Add(Link(story.Id.ToString()));
            }
        }

        foreach (var condition in quest.Conditions.AvailableForFinish)
        {
            var text = BuildObjectiveText(condition, localeDb);
            if (!string.IsNullOrWhiteSpace(text))
            {
                detail.Objectives.Add(text);
            }
        }

        var successRewards = quest.Rewards?.GetValueOrDefault("Success") ?? [];
        foreach (var reward in successRewards)
        {
            var text = BuildRewardText(reward);
            if (!string.IsNullOrWhiteSpace(text))
            {
                detail.Rewards.Add(text);
            }
        }

        return detail;

        QuestLinkInfo Link(string id)
        {
            templateTable.Quests.TryGetValue(id, out var linked);
            return new QuestLinkInfo
            {
                QuestId = id, QuestName = linked is null ? "Unavailable quest" : GetQuestName(linked), Exists = linked is not null, IsStory = linked is not null && progressionReader.IsStory(linked)
            };
        }
    }

    private IReadOnlyDictionary<string, string> QuestLocale(Quest quest)
    {
        return QuestTextResolver.Locale(quest, localeService.GetLocaleDb(), localeService.GetDesiredGameLocale());
    }

    private string GetQuestName(Quest quest)
    {
        return QuestTextResolver.Name(quest, QuestLocale(quest));
    }

    private static string BuildObjectiveText(QuestCondition condition, IReadOnlyDictionary<string, string> localeDb)
    {
        localeDb.TryGetValue(condition.Id.ToString(), out var localeText);
        var label = string.IsNullOrWhiteSpace(localeText) ? BuildObjectiveFallbackLabel(condition) : localeText;
        if (string.IsNullOrWhiteSpace(label))
        {
            return "";
        }

        return condition.Value is > 1 ? $"{label} (x{FormatCount(condition.Value.Value)})" : label;
    }

    private static string BuildObjectiveFallbackLabel(QuestCondition condition)
    {
        if (string.Equals(condition.ConditionType, "CounterCreator", StringComparison.OrdinalIgnoreCase))
        {
            var killTarget = TryGetKillTargetLabel(condition);
            if (killTarget is not null)
            {
                return $"Eliminate {killTarget}";
            }

            return condition.Type ?? "Objective";// Elimination / Exploration / Completion
        }

        return condition.ConditionType switch
        {
            "HandoverItem" => "Hand over item",
            "FindItem" => "Find item",
            "LeaveItemAtLocation" => "Leave item at location",
            "PlaceBeacon" => "Place beacon",
            "Skill" => "Reach skill level",
            "WeaponAssembly" => "Assemble weapon",
            _ => condition.ConditionType
        };
    }

    private static string? TryGetKillTargetLabel(QuestCondition condition)
    {
        var subConditions = condition.Counter?.Conditions;
        if (subConditions is null)
        {
            return null;
        }

        foreach (var sub in subConditions)
        {
            if (!string.Equals(sub.ConditionType, "Kills", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var target = FirstOrDefault(sub.Target);
            return target switch
            {
                "Savage" => "Scavs",
                "AnyPmc" => "PMCs",
                "Usec" => "USEC PMCs",
                "Bear" => "BEAR PMCs",
                _ => "targets"
            };
        }

        return null;
    }

    private string BuildRewardText(Reward reward)
    {
        var value = reward.Value ?? 0;
        var type = reward.Type;
        string ItemName(Item item)
        {
            return itemHelper.GetItemName(item.Template);
        }

        var first = reward.Items?.FirstOrDefault();
        switch (type)
        {
            case RewardType.Item:
                var ids = reward.Items?.Select(i => i.Id.ToString()).ToHashSet() ?? [];
                return string.Join(
                    ", ",
                    (reward.Items ?? [])
                    .Where(i => i.ParentId is null || !ids.Contains(i.ParentId))
                    .GroupBy(i => i.Template)
                    .Select(group => $"{FormatCount(group.Sum(i => i.Upd?.StackObjectsCount ?? 1))}x {ItemName(group.First())}"));

            case RewardType.Experience:
                return $"{FormatCount(value)} EXP";

            case RewardType.TraderStanding:
                return $"{(value >= 0 ? "+" : "")}{value:0.##} {GetTraderName(reward.Target)} Reputation";

            case RewardType.AssortmentUnlock:
                return $"Unlocks {(first is not null ? ItemName(first) : "item")} at {GetTraderName(reward.TraderId?.String)}" + (reward.LoyaltyLevel is {} ll ? $" (LL{ll})" : "");

            case RewardType.Skill:
                var levels = value / 100;
                return $"{(levels >= 0 ? "+" : "")}{FormatCount(levels)} {reward.Target} level{(Math.Abs(Math.Abs(levels) - 1) < 0.001 ? "" : "s")}";

            case RewardType.StashRows:
                return $"+{FormatCount(value)} Stash Row" + (Math.Abs(value - 1) < 0.001 ? "" : "s");

            case RewardType.ProductionScheme:
                return $"Unlocks crafting: {(first is not null ? ItemName(first) : "item")}";

            case RewardType.LocationUnlock:
                return "Unlocks a location";

            case RewardType.TraderDialogueUnlock:
                return $"Unlocks a conversation with {GetTraderName(reward.Target)}";

            case RewardType.GlobalVariable:
                return "Advances quest progression";

            case RewardType.TraderUnlock:
                return $"Unlocks {GetTraderName(reward.Target)}";

            default:
                return type?.ToString() ?? "";
        }
    }

    private static string FormatCount(double value)
    {
        return Math.Abs(value - Math.Floor(value)) < 0.001 ? ((long)value).ToString("N0") : value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void UpdateRequiredHideoutItemsForProfile(ProgressionSnapshot data, string profileId, PmcData pmc)
    {
        var progress = new ProfileHideoutProgress();
        data.ProfileHideoutProgressData[profileId] = progress;
        var areas = pmc.Hideout?.Areas;
        if (areas is null)
        {
            return;
        }

        var levels = areas.GroupBy(area => area.Type).ToDictionary(group => group.Key, group => group.Max(area => area.Level) ?? 0);
        foreach (var area in areas)
        {
            var databaseArea = hideoutTable.Areas.FirstOrDefault(a => a.Type == area.Type);
            if (databaseArea?.Stages is not {} stages || !stages.TryGetValue(((area.Level ?? 0) + 1).ToString(), out var stage))
            {
                continue;
            }

            progress.CurrentLevels[area.Type] = area.Level ?? 0;
            progress.TargetLevels[area.Type] = (area.Level ?? 0) + 1;

            var items = new List<HideoutItemRequirement>();
            progress.ItemsNeededByArea[area.Type] = items;

            foreach (var requirement in stage.Requirements)
            {
                switch (requirement.Type)
                {
                    case "Item":
                        var fir = requirement.IsSpawnedInSession == true;
                        var existing = items.FirstOrDefault(i => i.TemplateId == requirement.TemplateId && i.RequiresFoundInRaid == fir);
                        if (existing is not null)
                        {
                            existing.CountNeeded = (existing.CountNeeded ?? 0) + (requirement.Count ?? 0);
                        }
                        else
                        {
                            items.Add(new HideoutItemRequirement
                            {
                                TemplateId = requirement.TemplateId,
                                ItemName = _cachedHideoutItemNameMap.TryGetValue(requirement.TemplateId, out var name)
                                    ? name
                                    : itemHelper.GetItemName(requirement.TemplateId),
                                RequiresFoundInRaid = fir,
                                CountNeeded = requirement.Count ?? 0
                            });
                        }
                        break;

                    case "TraderLoyalty":
                        if (!progress.TraderLoyaltyNeededByArea.TryGetValue(area.Type, out var traders))
                        {
                            progress.TraderLoyaltyNeededByArea[area.Type] = traders = new Dictionary<string, int?>();
                        }
                        traders[requirement.TraderId] = requirement.LoyaltyLevel;
                        break;

                    case "Area" when requirement.AreaType is {} type && Enum.IsDefined(typeof(HideoutAreas), type):
                        var required = (HideoutAreas)type;
                        if (required == area.Type)
                        {
                            break;
                        }

                        if (!progress.AreasNeededByArea.TryGetValue(area.Type, out var requiredAreas))
                        {
                            progress.AreasNeededByArea[area.Type] = requiredAreas = new Dictionary<HideoutAreas, (int currentLevel, int requiredLevel)>();
                        }
                        requiredAreas[required] = (levels.GetValueOrDefault(required), requirement.RequiredLevel ?? 0);
                        break;

                    case "Skill":
                        if (!progress.SkillsNeededByArea.TryGetValue(area.Type, out var skills))
                        {
                            progress.SkillsNeededByArea[area.Type] = skills = new List<HideoutSkillRequirement>();
                        }
                        var skill = pmc.Skills?.Common?.FirstOrDefault(s => string.Equals(s.Id.ToString(), requirement.SkillName, StringComparison.OrdinalIgnoreCase));
                        skills.Add(new HideoutSkillRequirement
                        {
                            Name = requirement.SkillName ?? "Skill", CurrentLevel = Math.Floor((skill?.Progress ?? 0) / 100), RequiredLevel = requirement.SkillLevel ?? 0
                        });
                        break;
                }
            }

            if (area.Constructing != true)
            {
                continue;
            }

            var complete = area.CompleteTime is {} time
                ? DateTimeOffset.FromUnixTimeSeconds(time).UtcDateTime
                : DateTime.UtcNow;

            progress.AreasInConstruction[area.Type] = new AreaConstructionProgress
            {
                Completed = area.CompleteTime.HasValue && complete <= DateTime.UtcNow, CompleteTime = complete, TotalConstructionTime = stage.ConstructionTime
            };
        }
    }

    private void UpdateInventoryData(
        ProgressionSnapshot data,
        string profileId,
        PmcData pmc,
        QuestObjectiveEvaluator evaluator)
    {
        var owned = new Dictionary<string, (int total, int fir)>();
        foreach (var item in pmc.Inventory?.Items ?? [])
        {
            var tpl = item.Template.ToString();
            var count = (int)Math.Clamp(item.Upd?.StackObjectsCount ?? 1, 0, int.MaxValue);
            var current = owned.GetValueOrDefault(tpl);
            current.total = (int)Math.Min(int.MaxValue, (long)current.total + count);

            if (item.Upd?.SpawnedInSession == true)
            {
                current.fir = (int)Math.Min(int.MaxValue, (long)current.fir + count);
            }

            owned[tpl] = current;
        }

        var collected = RequiredCollectorItems.Keys.ToDictionary(id => id, _ => false);
        var completed = RequiredCollectorItems.Keys.ToDictionary(id => id, _ => false);

        var seen = new HashSet<string>();
        data.ProfileCollectorItemsCollected[profileId] = collected;
        data.ProfileCollectorItemsCompleted[profileId] = completed;

        if (templateTable.Quests.TryGetValue(CollectorId, out var collector))
        {
            var status = pmc.Quests?.FirstOrDefault(q => q.QId.ToString() == CollectorId);
            foreach (var condition in collector.Conditions.AvailableForFinish)
            {
                if (condition.ConditionType != "HandoverItem")
                {
                    continue;
                }

                var targets = Targets(condition.Target).ToList();
                var handedIn = evaluator.IsComplete(status, condition);
                var available = targets.Sum(id => (long)(condition.OnlyFoundInRaid == false
                    ? owned.GetValueOrDefault(id).total
                    : owned.GetValueOrDefault(id).fir));

                var delivered = evaluator.Current(status, condition) ?? 0;
                foreach (var id in targets.Where(collected.ContainsKey))
                {
                    var done = handedIn || delivered >= (condition.Value ?? 1);
                    var obtained = done || available + delivered >= (condition.Value ?? 1);

                    if (seen.Add(id))
                    {
                        collected[id] = obtained;
                        completed[id] = done;
                    }
                    else
                    {
                        collected[id] &= obtained;
                        completed[id] &= done;
                    }
                }
            }
        }

        foreach (var requirements in data.ProfileHideoutProgressData[profileId].ItemsNeededByArea.Values)
        {
            foreach (var req in requirements)
            {
                var counts = owned.GetValueOrDefault(req.TemplateId);
                req.TotalCountOwned = counts.total;
                req.FoundInRaidCountOwned = counts.fir;
                req.CountOwned = req.RequiresFoundInRaid ? counts.fir : counts.total;
            }
        }
    }
}
