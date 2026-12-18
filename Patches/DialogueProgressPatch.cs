namespace ProgressionTracker.Patches;

using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Controllers;

[Injectable(InjectionType.Singleton)]
public class DialogueProgressPatch(ProgressionTrackerOnLoad tracker) : ObservedProgressPatch(tracker, nameof(DialogueProgressPatch))
{
    protected override MethodBase GetTargetMethod()
    {
        return Target(typeof(InventoryController), nameof(InventoryController.SetDialogueProgress));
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
