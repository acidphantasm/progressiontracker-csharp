namespace ProgressionTracker.Models;

using System.Text.Json.Serialization;

public class ServerConfig
{
    [JsonPropertyName("configAppSettings")]
    public required ConfigAppSettings ConfigAppSettings { get; set; } = new();
}

public class ConfigAppSettings
{
    [JsonPropertyName("disableAnimations")]
    public bool DisableAnimations { get; set; } = false;

    [JsonPropertyName("allowUpdateChecks")]
    public bool AllowUpdateChecks { get; set; } = false;

    [JsonPropertyName("updateTimer")]
    public int UpdateTimer { get; set; } = 1800;

    [JsonPropertyName("logUpdatesInConsole")]
    public bool LogUpdatesInConsole { get; set; } = true;
}
