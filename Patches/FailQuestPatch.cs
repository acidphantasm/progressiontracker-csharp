namespace ProgressionTracker.Patches;

using System.Reflection;
using HarmonyLib;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;

public class FailQuestPatch : AbstractPatch
{
    private static ProgressionTrackerOnLoad _tracker = null!;

    public FailQuestPatch(ProgressionTrackerOnLoad tracker)
    {
        _tracker = tracker;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(QuestController), nameof(QuestController.FailQuest));
    }

    [PatchPostfix]
    public static void Postfix()
    {
        _tracker.RefreshProfileData();
    }
}
