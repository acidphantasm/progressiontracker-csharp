using System.Reflection;
using ProgressionTracker.Models;
using ProgressionTracker.Models.Enums;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace ProgressionTracker.Globals;

using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Server;

[Injectable(TypePriority = OnLoadOrder.Preload)]
public class ModConfig : IOnLoad
{
    public ModConfig(
        ModHelper modHelper,
        JsonUtil jsonUtil,
        FileUtil fileUtil,
        ISptLogger<ModConfig> logger)
    {
        _modHelper = modHelper;
        _jsonUtil = jsonUtil;
        _fileUtil = fileUtil;
        _logger = logger;
        ModPath = _modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
    }
    
    private static ModHelper _modHelper = null!;
    private static JsonUtil _jsonUtil = null!;
    private static FileUtil _fileUtil = null!;
    private static ISptLogger<ModConfig> _logger = null!;
    
    public static ServerConfig Config {get; private set;} = null!;
    public static ServerConfig OriginalConfig {get; private set;} = null!;
    private static int _isActivelyProcessingFlag = 0;
    public static string ModPath = string.Empty;
    
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        Config = await _jsonUtil.DeserializeFromFileAsync<ServerConfig>(ModPath + "/config.json", cancellationToken) ?? throw new ArgumentNullException();
        
        if (Config.ConfigAppSettings.UpdateTimer is < 300 or > 3600)
        {
            _logger.Warning($"[ProgressionTracker] Update timer is out of range. Defaulting to 600. Valid values 300 - 3600.");
            Config.ConfigAppSettings.UpdateTimer = 600;
        }
        
        OriginalConfig = DeepClone(Config);
    }
    
    public static async Task<ConfigOperationResult> ReloadConfig(CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
            return ConfigOperationResult.ActiveProcess;

        try
        {
            var configPath = Path.Combine(ModPath, "config.json");

            var configTask = _jsonUtil.DeserializeFromFileAsync<ServerConfig>(configPath, cancellationToken);
            await Task.WhenAll(configTask);

            Config = configTask.Result ?? throw new ArgumentNullException(nameof(Config));
            OriginalConfig = DeepClone(Config);
            return ConfigOperationResult.Success;
        }
        catch (Exception ex)
        {
            return ConfigOperationResult.Failure;
        }
        finally
        {
            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }
    
    public static async Task<ConfigOperationResult> SaveConfig(CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isActivelyProcessingFlag, 1, 0) != 0)
            return ConfigOperationResult.ActiveProcess;

        try
        {
            var pathToMod = _modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
            var configPath = Path.Combine(pathToMod, "config.json");

            var serializedConfigTask = Task.Run(() => _jsonUtil.Serialize(Config, true));
            await Task.WhenAll(serializedConfigTask);

            var writeConfigTask = _fileUtil.WriteFileAsync(configPath, serializedConfigTask.Result!, cancellationToken);
            await Task.WhenAll(writeConfigTask);
            
            OriginalConfig = DeepClone(Config);
            
            return ConfigOperationResult.Success;
        }
        catch (Exception ex)
        {
            return ConfigOperationResult.Failure;
        }
        finally
        {
            Interlocked.Exchange(ref _isActivelyProcessingFlag, 0);
        }
    }
    
    private static T DeepClone<T>(T source)
    {
        var json = _jsonUtil.Serialize(source);
        return _jsonUtil.Deserialize<T>(json)!;
    }
}