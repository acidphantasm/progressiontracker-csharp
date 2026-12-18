namespace ProgressionTracker.Patches;

using System.Reflection;
using HarmonyLib;
using Services;
using SPTarkov.Reflection.Patching;

public abstract class ObservedProgressPatch : AbstractPatch
{
    private static ProgressionTrackerOnLoad _tracker = null!;

    protected ObservedProgressPatch(ProgressionTrackerOnLoad tracker, string name)
        : base($"com.acidphantasm.progressiontracker.{name}")
    {
        _tracker = tracker;
    }

    protected static MethodBase Target(Type type, string name)
    {
        return AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name);
    }

    protected static void BeginOperation()
    {
        ProgressionReadScope.Begin();
    }

    protected static Exception? FinishOperation(Exception? exception)
    {
        if (ProgressionReadScope.End() && exception is null)
        {
            _tracker.RefreshProfileData();
        }
        return exception;
    }
}
