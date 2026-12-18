namespace ProgressionTracker.Patches;

using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Quest;

[Injectable(InjectionType.Singleton)]
public class ClientQuestProgressPatch(ProgressionTrackerOnLoad tracker) : ObservedProgressPatch(tracker, nameof(ClientQuestProgressPatch))
{
    protected override MethodBase GetTargetMethod()
    {
        return Target(typeof(QuestHelper), nameof(QuestHelper.GetClientQuests));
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
