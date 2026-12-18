namespace ProgressionTracker.Patches;

using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Controllers;

[Injectable(InjectionType.Singleton)]
public class HandoverQuestPatch(ProgressionTrackerOnLoad tracker) : ObservedProgressPatch(tracker, nameof(HandoverQuestPatch))
{
    protected override MethodBase GetTargetMethod()
    {
        return Target(typeof(QuestController), nameof(QuestController.HandoverQuest));
    }

    [PatchPrefix]
    public static void Prefix()
    {
        BeginOperation();
    }

    [PatchFinalizer]
    public static Exception? Finalizer(Exception? __exception)
    {
        return FinishOperation(__exception);
    }
}
