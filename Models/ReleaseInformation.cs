namespace ProgressionTracker.Models;

using System.Text.Json.Serialization;
using SemanticVersioning;

public class ReleaseInformation
{
    [JsonPropertyName("tag_name")]
    public required string Version { get; init; }

    [JsonPropertyName("html_url")]
    public required string DownloadUrl { get; init; }

    [JsonPropertyName("published_at")]
    public required DateTime ReleaseDate { get; init; }

    public bool IsNewerThan(Version current)
    {
        return new Version(Version.TrimStart('v', 'V')) > current;
    }

    public string GetDownloadUrl()
    {
        return Uri.TryCreate(DownloadUrl, UriKind.Absolute, out var url) && url.Scheme == "https" && url.Host == "github.com"
            ? url.AbsoluteUri
            : "https://github.com/acidphantasm/progressiontracker-csharp/releases";
    }
}
