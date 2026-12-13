namespace ProgressionTracker.Globals;

using System.Reflection;
using Models;
using Models.Enums;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Utils;

[Injectable(TypePriority = OnLoadOrder.Preload)]
public class ModConfig : IOnLoad
{
    private static JsonUtil _jsonUtil = null!;
    private static ISptLogger<ModConfig> _logger = null!;
    private static ServerConfig _config = new()
    {
        ConfigAppSettings = new ConfigAppSettings()
    };
    private static int _isActivelyProcessingFlag;
    public static string ModPath = string.Empty;

    public ModConfig(ModHelper modHelper, JsonUtil jsonUtil, FileUtil fileUtil, ISptLogger<ModConfig> logger)
    {
        _jsonUtil = jsonUtil;
        _logger = logger;
        ModPath = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
    }

    public static ServerConfig Config
    {
        get
        {
            return Copy(Volatile.Read(ref _config));
        }
    }

    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var config = await ReadConfig(cancellationToken);
        Volatile.Write(ref _config, config);
    }

    private static async Task<ServerConfig> ReadConfig(CancellationToken token)
    {
        var candidate = await _jsonUtil.DeserializeFromFileAsync<ServerConfig>(Path.Combine(ModPath, "config.json"), token);
        return Validate(candidate);
    }

    private static ServerConfig Validate(ServerConfig? candidate)
    {
        if (candidate?.ConfigAppSettings is null)
        {
            throw new InvalidDataException("configAppSettings must be an object.");
        }

        var validated = Copy(candidate);
        if (validated.ConfigAppSettings.UpdateTimer is < 300 or > 3600)
        {
            _logger.Warning("[ProgressionTracker] Update timer is out of range. Defaulting to 600. Valid values 300 - 3600.");
            validated.ConfigAppSettings.UpdateTimer = 600;
        }

        return validated;
    }

    public static ServerConfig Copy(ServerConfig source)
    {
        return new ServerConfig
        {
            ConfigAppSettings = new ConfigAppSettings
            {
                DisableAnimations = source.ConfigAppSettings.DisableAnimations, AllowUpdateChecks = source.ConfigAppSettings.AllowUpdateChecks, UpdateTimer = source.ConfigAppSettings.UpdateTimer, LogUpdatesInConsole = source.ConfigAppSettings.LogUpdatesInConsole
            }
        };
    }

    public static async Task<ConfigOperationResult> ReloadConfig(CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
        {
            return ConfigOperationResult.ActiveProcess;
        }

        try
        {
            var candidate = await ReadConfig(cancellationToken);
            Volatile.Write(ref _config, candidate);
            return ConfigOperationResult.Success;
        }
        catch (Exception ex)
        {
            _logger.Error($"[ProgressionTracker] Config reload failed: {ex.Message}");
            return ConfigOperationResult.Failure;
        }
        finally
        {
            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }

    public static async Task<ConfigOperationResult> SaveConfig(ServerConfig draft, CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
        {
            return ConfigOperationResult.ActiveProcess;
        }

        string? temporaryPath = null;
        try
        {
            var saved = Validate(draft);
            var path = Path.Combine(ModPath, "config.json");
            temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

            await File.WriteAllTextAsync(temporaryPath, _jsonUtil.Serialize(saved, true), cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path, true);
            Volatile.Write(ref _config, saved);

            return ConfigOperationResult.Success;
        }
        catch (Exception ex)
        {
            _logger.Error($"[ProgressionTracker] Config save failed: {ex.Message}");
            return ConfigOperationResult.Failure;
        }
        finally
        {
            if (temporaryPath is not null)
            {
                try
                {
                    if (File.Exists(temporaryPath))
                    {
                        File.Delete(temporaryPath);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warning($"[ProgressionTracker] Temporary config cleanup failed: {ex.Message}");
                }
            }

            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }
}
