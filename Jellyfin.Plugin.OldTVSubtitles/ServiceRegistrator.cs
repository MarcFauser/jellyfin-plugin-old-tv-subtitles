using Jellyfin.Plugin.OldTVSubtitles.Pictures;
using Jellyfin.Plugin.OldTVSubtitles.Playback;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.OldTVSubtitles;

/// <summary>
/// Puts the plugin's parts into the server.
/// </summary>
public sealed class ServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<PictureStore>();
        serviceCollection.AddSingleton<PictureDrawer>();
        serviceCollection.AddSingleton<PictureService>();
        serviceCollection.Configure<MvcOptions>(static options => options.Filters.Add<PlaybackInfoFilter>());
    }
}
