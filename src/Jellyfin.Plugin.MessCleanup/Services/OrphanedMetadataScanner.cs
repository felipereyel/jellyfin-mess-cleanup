using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.MessCleanup.Models;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.MessCleanup.Services;

/// <summary>
/// Scans the internal metadata folder (<c>&lt;data&gt;/metadata/library/xx/&lt;item-id&gt;/</c>)
/// for directories whose item no longer exists in the library database.
/// </summary>
public class OrphanedMetadataScanner
{
    private readonly ILibraryManager _libraryManager;
    private readonly IApplicationPaths _applicationPaths;

    /// <summary>Initializes a new instance of the <see cref="OrphanedMetadataScanner"/> class.</summary>
    public OrphanedMetadataScanner(ILibraryManager libraryManager, IApplicationPaths applicationPaths)
    {
        _libraryManager = libraryManager;
        _applicationPaths = applicationPaths;
    }

    /// <summary>Finds orphaned metadata directories.</summary>
    public List<OrphanDto> GetOrphans()
    {
        var libraryMetadataDir = Path.Combine(_applicationPaths.DataPath, "metadata", "library");
        if (!Directory.Exists(libraryMetadataDir))
        {
            return new List<OrphanDto>();
        }

        var orphans = new List<OrphanDto>();
        foreach (var shardDir in Directory.EnumerateDirectories(libraryMetadataDir))
        {
            foreach (var itemDir in Directory.EnumerateDirectories(shardDir))
            {
                var folderName = Path.GetFileName(itemDir);

                // Provider cache dirs (tmdb-1234, tvdb-…) are shared caches, not per-item.
                if (!Guid.TryParse(folderName, out var itemId))
                {
                    continue;
                }

                if (_libraryManager.GetItemById(itemId) is null)
                {
                    orphans.Add(new OrphanDto(itemDir, folderName, GetDirSize(itemDir)));
                }
            }
        }

        return orphans.OrderByDescending(o => o.SizeBytes).ToList();
    }

    /// <summary>Deletes an orphaned metadata directory, re-checking that the item is still gone.</summary>
    public bool TryDeleteOrphan(string path, out string message)
    {
        var folderName = Path.GetFileName(path);
        if (!Guid.TryParse(folderName, out var itemId))
        {
            message = "Not an item-id metadata directory, refusing to delete.";
            return false;
        }

        // Safety: re-check the DB right before deleting.
        if (_libraryManager.GetItemById(itemId) is not null)
        {
            message = $"Item {itemId} exists again; skipping.";
            return false;
        }

        if (!Directory.Exists(path))
        {
            message = "Already gone.";
            return true;
        }

        Directory.Delete(path, recursive: true);
        message = "Deleted.";
        return true;
    }

    private static long GetDirSize(string dir)
    {
        try
        {
            return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }
        catch (IOException)
        {
            return 0;
        }
    }
}
