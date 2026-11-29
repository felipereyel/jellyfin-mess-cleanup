using System;
using System.Collections.Generic;
using System.Globalization;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.MessCleanup;

/// <summary>
/// Plugin entry point. Exposes the configuration page and the main "Cleanup" admin page.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>Initializes a new instance of the <see cref="Plugin"/> class.</summary>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>Gets the plugin singleton.</summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Mess Cleanup";

    /// <inheritdoc />
    public override string Description =>
        "Find duplicate/ghost library entries and orphaned metadata caused by renaming or moving media, forget them safely, and force a library rescan.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("52eeffad-be80-41c7-a4c1-e5648c3555af");

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = "MessCleanup",
                DisplayName = "Mess Cleanup",
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Web.messcleanup.html", GetType().Namespace)
            },
            new PluginPageInfo
            {
                Name = Name,
                DisplayName = "Mess Cleanup Options",
                EmbeddedResourcePath = string.Format(CultureInfo.InvariantCulture, "{0}.Configuration.configPage.html", GetType().Namespace)
            }
        };
    }
}
