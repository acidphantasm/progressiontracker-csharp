using Microsoft.AspNetCore.Components;
using ProgressionTracker.Models;
using ProgressionTracker.Web.Shared;

namespace ProgressionTracker.Web.Core;

public abstract class TrackerPageBase : ComponentBase
{
    [CascadingParameter]
    public MainLayout Layout { get; set; } = null!;

    [Inject]
    protected ProgressionTrackerOnLoad Tracker { get; set; } = null!;

    protected ProgressionSnapshot Data
    {
        get
        {
            return Layout.Data;
        }
    }

    protected string ProfileId
    {
        get
        {
            return Layout.SelectedProfileId;
        }
    }

    protected string ProfileName
    {
        get
        {
            return Layout.SelectedProfileName;
        }
    }

    protected bool HasProfile
    {
        get
        {
            return Data.ProfilesIdToName.ContainsKey(ProfileId);
        }
    }

    protected Dictionary<string, QuestMapStatus> QuestStatuses
    {
        get
        {
            return Data.ProfileQuestMapStatus.GetValueOrDefault(ProfileId) ?? new();
        }
    }

    protected Dictionary<string, int> Loyalty
    {
        get
        {
            return Data.ProfileTraderLoyaltyStatus.GetValueOrDefault(ProfileId) ?? new();
        }
    }

    protected ProfileHideoutProgress HideoutProgress
    {
        get
        {
            return Data.ProfileHideoutProgressData.GetValueOrDefault(ProfileId) ?? new();
        }
    }

    protected QuestMapStatus Status(string id)
    {
        return QuestStatuses.GetValueOrDefault(id, QuestMapStatus.Locked);
    }

    protected List<QuestConditionDisplay> Conditions(string id)
    {
        return Data.ProfileQuestObjectives.GetValueOrDefault(ProfileId)?.GetValueOrDefault(id) ?? [];
    }

    protected QuestObjectiveSummary ObjectiveProgress(string id)
    {
        return QuestObjectiveSummary.From(Conditions(id));
    }
}
