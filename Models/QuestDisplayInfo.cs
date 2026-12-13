namespace ProgressionTracker.Models;

public class QuestConditionDisplay
{
    public string ConditionId { get; set; } = "";
    public double? Current { get; set; }
    public double Required { get; set; } = 1;
    public string Text { get; set; } = "";
    public bool Completed { get; set; }
    public bool IsOptional { get; set; }
}

public sealed record QuestObjectiveSummary(int Completed, int Total, double Progress)
{
    public double Percent
    {
        get
        {
            return Total > 0 ? 100 * Progress / Total : 0;
        }
    }

    public string Text
    {
        get
        {
            return $"{Completed} / {Total} objectives";
        }
    }

    public static QuestObjectiveSummary From(IEnumerable<QuestConditionDisplay> conditions)
    {
        var required = conditions.Where(condition => !condition.IsOptional).ToList();

        return new QuestObjectiveSummary(
            required.Count(condition => condition.Completed),
            required.Count,
            required.Sum(condition =>
                condition.Completed
                    ? 1
                    : condition.Current.HasValue && condition.Required > 0
                        ? Math.Clamp(condition.Current.Value / condition.Required, 0, 1)
                        : 0));
    }
}

public class QuestDisplayInfo
{
    public string QuestId { get; set; } = "";

    public string QuestName { get; set; } = "";

    public List<QuestConditionDisplay> Conditions { get; set; } = new();
}
