namespace ProgressionTracker.Patches;

using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Controllers;

[Injectable(InjectionType.Singleton)]
public class AddQuestNotePatch(ProgressionTrackerOnLoad tracker) : ObservedProgressPatch(tracker, nameof(AddQuestNotePatch))
{
    protected override MethodBase GetTargetMethod()
    {
        return Target(typeof(QuestController), nameof(QuestController.AddQuestNote));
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
