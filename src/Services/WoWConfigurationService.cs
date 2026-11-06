using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using WowFontManager.Models;

namespace WowFontManager.Services;

/// <summary>
/// Service for managing WoW configuration and installation path
/// </summary>
public class WoWConfigurationService
{
    // Default WoW installation path
    private const string DefaultWoWInstallPath = @"d:\Games\World of Warcraft\_retail_\";
    private const string DefaultLocale = "enUS";
    
    private readonly IWoWClientService _woWClientService;
    private string _currentInstallPath;

    public WoWConfigurationService(IWoWClientService woWClientService, string? initialPath = null)
    {
        _woWClientService = woWClientService;
        _currentInstallPath = initialPath ?? DefaultWoWInstallPath;
    }

    /// <summary>
    /// Gets the current WoW installation path
    /// </summary>
    public string GetWoWInstallationPath() => _currentInstallPath;

    /// <summary>
    /// Sets the WoW installation path
    /// </summary>
    /// <param name="path">The new installation path</param>
    public void SetWoWInstallationPath(string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            _currentInstallPath = path;
        }
    }

    /// <summary>
    /// Gets the Fonts folder path derived from WoW installation path
    /// </summary>
    public string GetFontsPath() => Path.Combine(_currentInstallPath, "Fonts");

    /// <summary>
    /// Gets the Config.wtf path derived from WoW installation path
    /// </summary>
    public string GetConfigPath() => Path.Combine(_currentInstallPath, "WTF", "Config.wtf");

    /// <summary>
    /// Detects the locale from Config.wtf file
    /// </summary>
    /// <returns>Detected locale or default enUS</returns>
    public async Task<LocaleDetectionResult> DetectLocaleAsync()
    {
        var configPath = GetConfigPath();
        
        if (!File.Exists(configPath))
        {
            return new LocaleDetectionResult
            {
                Locale = DefaultLocale,
                Success = false,
                Warning = $"Could not detect WoW locale, defaulting to {DefaultLocale}. Config file not found at: {configPath}"
            };
        }

        try
        {
            var lines = await File.ReadAllLinesAsync(configPath);
            
            // WoW uses "SET textLocale" in Config.wtf
            var localeLine = lines.FirstOrDefault(l => l.Contains("SET textLocale", StringComparison.OrdinalIgnoreCase));
            
            if (localeLine == null)
            {
                return new LocaleDetectionResult
                {
                    Locale = DefaultLocale,
                    Success = false,
                    Warning = $"Could not detect WoW locale, defaulting to {DefaultLocale}. Locale setting not found in Config.wtf"
                };
            }

            // Parse: SET textLocale "zhCN"
            var match = Regex.Match(localeLine, @"SET textLocale ""(\w+)""", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                var detectedLocale = match.Groups[1].Value;
                
                // Validate that this locale is supported
                if (IsSupportedLocale(detectedLocale))
                {
                    return new LocaleDetectionResult
                    {
                        Locale = detectedLocale,
                        Success = true
                    };
                }
                else
                {
                    return new LocaleDetectionResult
                    {
                        Locale = DefaultLocale,
                        Success = false,
                        Warning = $"Detected unsupported locale '{detectedLocale}', defaulting to {DefaultLocale}"
                    };
                }
            }

            return new LocaleDetectionResult
            {
                Locale = DefaultLocale,
                Success = false,
                Warning = $"Could not parse locale from Config.wtf, defaulting to {DefaultLocale}"
            };
        }
        catch (Exception ex)
        {
            return new LocaleDetectionResult
            {
                Locale = DefaultLocale,
                Success = false,
                Warning = $"Error reading Config.wtf: {ex.Message}. Defaulting to {DefaultLocale}"
            };
        }
    }

    /// <summary>
    /// Validates that the WoW installation exists
    /// </summary>
    public ValidationResult ValidateInstallation()
    {
        var result = new ValidationResult { IsValid = true };
        
        var installPath = GetWoWInstallationPath();
        if (!Directory.Exists(installPath))
        {
            result.IsValid = false;
            result.Errors.Add($"WoW installation not found at: {installPath}");
            return result;
        }

        // Note: Fonts directory is not checked here because it may not exist in a fresh WoW installation
        // The font replacement service will create it automatically when needed

        return result;
    }

    /// <summary>
    /// Creates a WoWClientConfiguration for the fixed installation
    /// </summary>
    public async Task<WoWClientConfiguration> GetClientConfigurationAsync()
    {
        // Try to use the client service to validate and get configuration first
        var config = await _woWClientService.ValidateClientPathAsync(_currentInstallPath);
        if (config != null)
        {
            return config;
        }

        // Fallback if validation fails (e.g. fonts folder missing)
        var localeResult = await DetectLocaleAsync();
        
        return new WoWClientConfiguration
        {
            ClientType = DetectClientTypeFromPath(_currentInstallPath),
            InstallationPath = GetWoWInstallationPath(),
            FontsPath = GetFontsPath(),
            Locale = localeResult.Locale,
            IsValid = ValidateInstallation().IsValid
        };
    }

    private WoWClientType DetectClientTypeFromPath(string path)
    {
        var dirName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        
        return dirName?.ToLowerInvariant() switch
        {
            "_retail_" => WoWClientType.Retail,
            "_classic_" => WoWClientType.Classic,
            "_classic_era_" => WoWClientType.ClassicEra,
            "_classic_titan_" => WoWClientType.ClassicTitan,
            "_forever_" => WoWClientType.Forever,
            "_ptr_" => WoWClientType.PTR,
            "_xptr_" => WoWClientType.XPTR,
            "_beta_" => WoWClientType.Beta,
            _ => WoWClientType.Retail // Default fallback
        };
    }

    /// <summary>
    /// Checks if a locale is supported
    /// </summary>
    private bool IsSupportedLocale(string locale)
    {
        var supportedLocales = new[] { "enUS", "zhCN", "zhTW", "koKR", "ruRU", "jaJP" };
        return supportedLocales.Contains(locale, StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Result of locale detection
/// </summary>
public class LocaleDetectionResult
{
    public required string Locale { get; set; }
    public bool Success { get; set; }
    public string? Warning { get; set; }
}
