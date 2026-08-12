using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Quests;

namespace ProgressionTracker.Patches;

using HarmonyLib;

public class AcceptQuestPatch : AbstractPatch
{
    private static ProgressionTrackerOnLoad _progressionTracker = null!;
    
    public AcceptQuestPatch(ProgressionTrackerOnLoad progressionTracker)
    {
        _progressionTracker = progressionTracker;
    }
    
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(QuestController), (nameof(QuestController.AcceptQuest)));
    }
    
    [PatchPostfix]
    public static void Postfix(PmcData pmcData, AcceptQuestRequestData acceptedQuest, MongoId sessionID)
    {
        var profileId = sessionID;
        var questId = acceptedQuest.QuestId;

        if (_progressionTracker.RequiredCollectorQuests.ContainsKey(questId))
        {
            _progressionTracker.UpdateQuestStatus(profileId, questId, true, false);
        }
    }
}