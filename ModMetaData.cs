namespace ProgressionTracker;

using SemanticVersioning;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Web;

public record ModMetadata : IModMetadata, IModBlazorMetadata
{

    public string? WWWRootUrl { get; init; } = "acidphantasm-progressiontracker";
    public string? HomePage { get; init; } = "/progressiontracker";
    public string? HomePageDescription { get; init; } = "View Progression Tracker";
    public string ModGuid { get; init; } = "com.acidphantasm.progressiontracker";
    public string Name { get; init; } = "Progression Tracker";
    public string Author { get; init; } = "acidphantasm";
    public List<string>? Contributors { get; init; }
    public Version Version { get; init; } = new("2.0.0");
    public Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
}
