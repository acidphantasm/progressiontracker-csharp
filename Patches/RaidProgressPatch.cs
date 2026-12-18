// ReSharper disable InconsistentNaming
namespace ProgressionTracker.Patches;

using System.Reflection;
using HarmonyLib;
using Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;

[Injectable(InjectionType.Singleton)]
public class RaidProgressPatch : AbstractPatch
{
    private static ProgressionTrackerOnLoad _tracker = null!;

    public RaidProgressPatch(ProgressionTrackerOnLoad tracker)
    {
        _tracker = tracker;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(MatchController), nameof(MatchController.EndLocalRaidAsync));
    }

    [PatchPrefix]
    public static void Prefix()
    {
        ProgressionReadScope.Begin();
    }

    [PatchFinalizer]
    public static Exception? Finalizer(Exception? __exception)
    {
        ProgressionReadScope.End();
        return __exception;
    }

    [PatchPostfix]
    public static void Postfix(ref Task __result)
    {
        __result = RefreshAfterRaidAsync(__result);
    }

    private static async Task RefreshAfterRaidAsync(Task save)
    {
        try
        {
            await save.ConfigureAwait(false);
        }
        catch
        {
            ProgressionReadScope.End();
            throw;
        }
        if (ProgressionReadScope.End())
        {
            _tracker.RefreshProfileData();
        }
    }
}
