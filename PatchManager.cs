namespace ProgressionTracker;

using System.Runtime.CompilerServices;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.Preload + 1)]
public class PatchManager(IEnumerable<IRuntimePatch> patches) : IOnLoad, IDisposable
{
    private readonly List<IRuntimePatch> _enabled = [];

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task OnLoadAsync(CancellationToken token)
    {
        foreach (var patch in patches)
        {
            if (patch.GetType().Assembly == typeof(PatchManager).Assembly)
            {
                patch.Enable();
                if (!_enabled.Contains(patch))
                {
                    _enabled.Add(patch);
                }
            }
        }

        return Task.CompletedTask;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Dispose()
    {
        foreach (var patch in _enabled)
        {
            patch.Disable();
        }
        _enabled.Clear();
    }
}
