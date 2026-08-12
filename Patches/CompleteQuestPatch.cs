using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Quests;

namespace ProgressionTracker.Patches;

using HarmonyLib;

public class CompleteQuestPatch : AbstractPatch 
{
    private static ProgressionTrackerOnLoad _progressionTracker = null!;
    
    public CompleteQuestPatch(ProgressionTrackerOnLoad progressionTracker)
    {
        _progressionTracker = progressionTracker;
    }
    
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(QuestController), (nameof(QuestController.CompleteQuest)));
    }
    
    [PatchPostfix]
    public static void Postfix(PmcData pmcData, CompleteQuestRequestData request, MongoId sessionId)
    {
        var profileId = sessionId;
        var questId = request.QuestId;
        
        if (_progressionTracker.RequiredCollectorQuests.ContainsKey(questId))
        {
            _progressionTracker.UpdateQuestStatus(profileId, questId, false, true);
        }
    }
}