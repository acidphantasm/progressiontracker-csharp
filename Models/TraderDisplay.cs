namespace ProgressionTracker.Models;

public static class TraderDisplay
{
    public static string Name(
        string id,
        string? nickname,
        string? name,
        IReadOnlyDictionary<string, string>? locale = null,
        string? cachedName = null)
    {
        return id switch
        {
            "638f541a29ffd1183d187f57" => "LightKeeper",
            "656f0f98d80a697f855d34b1" => "BTR",
            "6617beeaa9cfa777ca915b7c" => "Ref",
            _ => Localized($"{id} Nickname", locale)
                 ?? Label(nickname, locale)
                 ?? Label(name, locale)
                 ?? Localized($"{id} FullName", locale)
                 ?? Localized($"{id} Name", locale) ?? Label(cachedName, locale) ?? $"Trader {id}"
        };
    }

    private static string? Localized(string key, IReadOnlyDictionary<string, string>? locale)
    {
        return locale?.TryGetValue(key, out var value) == true && value != key
            ? Label(value, null)
            : null;
    }

    private static string? Label(string? value, IReadOnlyDictionary<string, string>? locale)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var label = value.Trim();
        if (label.Equals("Unknown trader", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Localized(label, locale) ?? label;
    }
}
