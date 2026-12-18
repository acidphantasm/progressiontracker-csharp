namespace ProgressionTracker.Services;

using System.Collections;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

public static class QuestTextResolver
{
    public static IReadOnlyDictionary<string, string> Locale(Quest quest, IReadOnlyDictionary<string, string> global, string language)
    {
        return new LocaleView(global, quest.Localization?.GetValueOrDefault(language), quest.Localization?.GetValueOrDefault("en"));
    }

    public static string Name(Quest quest, IReadOnlyDictionary<string, string> locale)
    {
        var key = $"{quest.Id} name";
        if (Text(key) is {} localized)
        {
            return localized;
        }
        if (!string.IsNullOrWhiteSpace(quest.Name) && quest.Name != key)
        {
            return Text(quest.Name) ?? quest.Name;
        }
        foreach (var condition in quest.Conditions.AvailableForFinish ?? [])
        {
            if (Text(condition.Id.ToString()) is {} objective)
            {
                return objective;
            }
        }
        return quest.IsStoryQuest == true ? "Story task" : "Quest";

        string? Text(string lookup)
        {
            return locale.TryGetValue(lookup, out var value) && !string.IsNullOrWhiteSpace(value) && value != lookup ? value : null;
        }
    }

    private sealed class LocaleView(
        IReadOnlyDictionary<string, string> global,
        IReadOnlyDictionary<string, string>? embedded,
        IReadOnlyDictionary<string, string>? english) : IReadOnlyDictionary<string, string>
    {
        public string this[string key]
        {
            get
            {
                return TryGetValue(key, out var value) ? value : throw new KeyNotFoundException(key);
            }
        }
        public IEnumerable<string> Keys
        {
            get
            {
                return global.Keys.Concat(embedded?.Keys ?? []).Concat(english?.Keys ?? []).Distinct().Where(ContainsKey);
            }
        }
        public IEnumerable<string> Values
        {
            get
            {
                return Keys.Select(key => this[key]);
            }
        }
        public int Count
        {
            get
            {
                return Keys.Count();
            }
        }

        public bool ContainsKey(string key)
        {
            return TryGetValue(key, out _);
        }

        public bool TryGetValue(string key, out string value)
        {
            foreach (var source in new[]
            {
                embedded,
                english,
                global
            })
            {
                if (source?.TryGetValue(key, out var candidate) == true && !string.IsNullOrWhiteSpace(candidate) && candidate != key)
                {
                    value = candidate;
                    return true;
                }
            }
            value = "";
            return false;
        }

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
        {
            return Keys.Where(ContainsKey).Select(key => new KeyValuePair<string, string>(key, this[key])).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}
