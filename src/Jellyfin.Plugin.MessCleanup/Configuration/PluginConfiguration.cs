using System.Collections.Generic;
using Jellyfin.Data.Enums;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.MessCleanup;

/// <summary>Plugin options, edited from Dashboard → Plugins → Mess Cleanup Options.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Item kinds to include in the duplicate/ghost scan.</summary>
    public List<BaseItemKind> ScanKinds { get; set; } = new()
    {
        BaseItemKind.Movie,
        BaseItemKind.Series,
        BaseItemKind.Episode
    };

    /// <summary>Report duplicate groups where every member has a valid file (ambiguous cases).</summary>
    public bool ReportAllExistingDuplicates { get; set; } = false;

    /// <summary>Treat "merged versions" movie groups as intentional (label only, never suggest deletion).</summary>
    public bool IgnoreMergedVersions { get; set; } = true;

    /// <summary>When forgetting items, never touch files on disk. Hard safety flag for v1.</summary>
    public bool DeleteFileLocation { get; set; } = false;
}
