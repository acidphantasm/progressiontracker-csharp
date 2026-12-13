namespace ProgressionTracker.Patches;

using System.Reflection;
using HarmonyLib;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;

public class HandoverQuestPatch : AbstractPatch
{
    private static ProgressionTrackerOnLoad _tracker = null!;

    public HandoverQuestPatch(ProgressionTrackerOnLoad progressionTracker)
    {
        _tracker = progressionTracker;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(QuestController), nameof(QuestController.HandoverQuest));
    }

    [PatchPostfix]
    public static void Postfix()
    {
        _tracker.RefreshProfileData();
    }
}
