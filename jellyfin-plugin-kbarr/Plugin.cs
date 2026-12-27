using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Kbarr.Configuration;
using Jellyfin.Plugin.Kbarr.Search;
using Jellyfin.Plugin.Kbarr.Services;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Search;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Kbarr;

/// <summary>
/// The main plugin class for the Kbarr Jellyfin plugin.
/// Allows users to request anime from Jellyfin directly to kbarr.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages, IPluginServiceRegistrator
{
    private readonly KbarrApiService _kbarrApiService;

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        _kbarrApiService = new KbarrApiService();
    }

    /// <inheritdoc />
    public override string Name => "Kbarr";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("a1b2c3d4-e5f6-7890-abcd-ef1234567890");

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <summary>
    /// Gets the kbarr API service instance.
    /// </summary>
    public KbarrApiService KbarrApiService => _kbarrApiService;

    /// <inheritdoc />
    public void Register(IServiceCollection services, IPluginConfiguration pluginConfiguration)
    {
        // Configure the API service from plugin configuration
        if (pluginConfiguration is PluginConfiguration config)
        {
            _kbarrApiService.IsEnabled = config.IsEnabled;
            _kbarrApiService.BaseUrl = config.KbarrUrl ?? string.Empty;
            _kbarrApiService.Username = config.KbarrUsername ?? string.Empty;
            _kbarrApiService.Password = config.KbarrApiKey ?? string.Empty;
        }

        // Register the search provider so Jellyfin discovers it automatically
        services.AddSingleton<ILocalSearchProvider>(_ => new KbarrSearchProvider(_kbarrApiService));

        // Register the API service for potential use by controllers
        services.AddSingleton(_kbarrApiService);
    }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace)
            }
        ];
    }
}
