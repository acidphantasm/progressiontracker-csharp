namespace ProgressionTracker;

using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Web;

public record ModMetadata : IModMetadata, IModBlazorMetadata
{
    public string ModGuid { get; init; } = "com.acidphantasm.progressiontracker";
    public string Name { get; init; } = "Progression Tracker";
    public string Author { get; init; } = "acidphantasm";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.1.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
    public string? WWWRootUrl { get; init; }
    public string? HomePage { get; init; } = "/progressiontracker";
    public string? HomePageDescription { get; init; } = "View Progression Tracker";
}