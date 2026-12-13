// ReSharper disable InconsistentNaming
namespace ProgressionTracker.Patches;

using System.Reflection;
using HarmonyLib;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;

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

    [PatchPostfix]
    public static void Postfix(ref Task __result)
    {
        __result = RefreshAfterRaidAsync(__result);
    }

    private static async Task RefreshAfterRaidAsync(Task save)
    {
        await save.ConfigureAwait(false);
        _tracker.RefreshProfileData();
    }
}
