using Microsoft.Extensions.DependencyInjection;
using Jellyfin.Plugin.MessCleanup.Services;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;

namespace Jellyfin.Plugin.MessCleanup;

/// <summary>Registers plugin services with the host DI container.</summary>
public class PluginServiceRegistration : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<DuplicateScanner>();
        serviceCollection.AddSingleton<PathChangeScanner>();
        serviceCollection.AddSingleton<OrphanedMetadataScanner>();
        serviceCollection.AddSingleton<CleanupService>();
    }
}
