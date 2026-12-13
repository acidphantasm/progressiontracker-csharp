namespace ProgressionTracker.Models;

using SPTarkov.Server.Core.Models.Enums.Hideout;

public static class HideoutItemSummary
{
    public static Dictionary<(string TemplateId, bool FoundInRaid), HideoutItemRequirement> Build(ProfileHideoutProgress progress)
    {
        var result = new Dictionary<(string, bool), HideoutItemRequirement>();
        var needed = progress.ItemsNeededByArea
            .Where(area => area.Key != HideoutAreas.WeaponStandSecondary && !progress.AreasInConstruction.ContainsKey(area.Key))
            .SelectMany(area => area.Value);
        foreach (var group in needed.GroupBy(i => i.TemplateId))
        {
            var total = group.Max(i => i.TotalCountOwned);
            var fir = group.Max(i => i.FoundInRaidCountOwned);
            var firNeeded = group.Where(i => i.RequiresFoundInRaid).Sum(i => i.CountNeeded ?? 0);

            foreach (var bucket in group.GroupBy(i => i.RequiresFoundInRaid))
            {
                var requirement = new HideoutItemRequirement
                {
                    TemplateId = group.Key,
                    ItemName = bucket.First().ItemName,
                    RequiresFoundInRaid = bucket.Key,
                    CountNeeded = bucket.Sum(i => i.CountNeeded ?? 0),
                    CountOwned = bucket.Key
                        ? group.Any(i => !i.RequiresFoundInRaid) ? Math.Min(fir, firNeeded) : fir
                        : Math.Max(0, total - Math.Min(fir, firNeeded)),
                    TotalCountOwned = total,
                    FoundInRaidCountOwned = fir
                };
                result[(group.Key, bucket.Key)] = requirement;
            }
        }

        return result;
    }
}
