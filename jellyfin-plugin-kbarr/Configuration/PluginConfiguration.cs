using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Kbarr.Configuration;

/// <summary>
/// Plugin configuration for the Kbarr Jellyfin plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PluginConfiguration"/> class.
    /// </summary>
    public PluginConfiguration()
    {
        // set default options here
        KbarrUrl = "http://localhost:8080";
        KbarrUsername = "admin";
        KbarrApiKey = string.Empty;
        IsEnabled = true;
    }

    /// <summary>
    /// Gets or sets the kbarr server URL.
    /// </summary>
    public string KbarrUrl { get; set; }

    /// <summary>
    /// Gets or sets the kbarr username.
    /// </summary>
    public string KbarrUsername { get; set; }

    /// <summary>
    /// Gets or sets the kbarr API key / password.
    /// </summary>
    public string KbarrApiKey { get; set; }

    /// <summary>
    /// Gets or sets whether the plugin is enabled.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the cached bearer token for kbarr authentication.
    /// </summary>
    public string? KbarrToken { get; set; }

    /// <summary>
    /// Gets or sets the token expiration time.
    /// </summary>
    public DateTime KbarrTokenExpiry { get; set; }
}
