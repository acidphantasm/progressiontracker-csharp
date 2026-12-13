namespace ProgressionTracker.Patches;

using System.Reflection;
using HarmonyLib;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;

public class AcceptQuestPatch : AbstractPatch
{
    private static ProgressionTrackerOnLoad _progressionTracker = null!;

    public AcceptQuestPatch(ProgressionTrackerOnLoad progressionTracker)
    {
        _progressionTracker = progressionTracker;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(QuestController), nameof(QuestController.AcceptQuest));
    }

    [PatchPostfix]
    public static void Postfix()
    {
        _progressionTracker.RefreshProfileData();
    }
}
