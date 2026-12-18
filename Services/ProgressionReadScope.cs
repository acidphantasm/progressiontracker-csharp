namespace ProgressionTracker.Services;

public static class ProgressionReadScope
{
    private static readonly AsyncLocal<int> Depth = new();

    public static bool IsProcessing
    {
        get
        {
            return Depth.Value > 0;
        }
    }

    public static void Begin()
    {
        Depth.Value++;
    }

    public static bool End()
    {
        Depth.Value = Math.Max(0, Depth.Value - 1);
        return Depth.Value == 0;
    }
}
