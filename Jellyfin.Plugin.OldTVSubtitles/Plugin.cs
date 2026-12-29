using System;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.OldTVSubtitles;

/// <summary>
/// Entry point of the plugin. Jellyfin discovers plugin assemblies through this class; what the
/// plugin adds to the server is listed in <see cref="ServiceRegistrator"/>.
/// </summary>
/// <remarks>
/// There is nothing to configure, so Jellyfin's empty <see cref="BasePluginConfiguration"/> is
/// used as it is. The non-generic <see cref="BasePlugin"/> would be the obvious base class for
/// that, but only the generic one fills in the version and the assembly path (v12.4,
/// <c>BasePluginOfT.cs</c>, line 57).
/// </remarks>
public class Plugin : BasePlugin<BasePluginConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
    }

    /// <inheritdoc />
    public override string Name => "Old TV Subtitles";

    /// <inheritdoc />
    public override string Description =>
        "Styled subtitles (ASS/SSA) for TVs whose browser is too old to draw them: the server draws them " +
        "for LG TVs and sends plain text to the others. Nothing changes for any other device.";

    /// <inheritdoc />
    /// <remarks>
    /// Fixed for the life of the plugin: Jellyfin recognizes an installed plugin by it.
    /// </remarks>
    public override Guid Id => Guid.Parse("96d070be-7da2-413c-b153-e74ac1e69b7b");
}
