using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.MessCleanup.Models;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.MessCleanup.Services;

/// <summary>
/// Finds ghost items: library rows whose on-disk path no longer exists (the classic
/// result of renaming or moving files around). For each ghost, looks for a live
/// candidate that is likely the renamed/moved replacement.
/// </summary>
public class PathChangeScanner
{
    private readonly ILibraryManager _libraryManager;

    /// <summary>Initializes a new instance of the <see cref="PathChangeScanner"/> class.</summary>
    public PathChangeScanner(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <summary>Runs the ghost scan.</summary>
    public List<GhostDto> GetGhosts()
    {
        var items = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = Plugin.Instance?.Configuration.ScanKinds.ToArray() ?? new[] { Jellyfin.Data.Enums.BaseItemKind.Movie },
            Recursive = true
        });

        var ghosts = items.Where(i => !string.IsNullOrEmpty(i.Path) && !System.IO.File.Exists(i.Path) && !IsVirtual(i)).ToList();
        var live = items.Where(i => i.Path is not null && System.IO.File.Exists(i.Path)).ToList();

        var result = new List<GhostDto>();
        foreach (var ghost in ghosts)
        {
            var candidate = FindCandidate(ghost, live);
            result.Add(new GhostDto(
                ToDto(ghost),
                ghost.Path!,
                GetLibraryName(ghost),
                candidate is null ? null : ToDto(candidate),
                candidate?.Path,
                candidate is null
                    ? "No live candidate found yet. Rename files, run a library scan, then scan again."
                    : "Likely replacement found — verify it plays, then forget the ghost."));
        }

        return result;
    }

    private static bool IsVirtual(BaseItem item)
    {
        return item.LocationType == MediaBrowser.Model.Entities.LocationType.Virtual;
    }

    private static BaseItem? FindCandidate(BaseItem ghost, IReadOnlyList<BaseItem> liveItems)
    {
        // 1) Same provider ids → almost certainly the same content after re-resolution.
        var byProvider = liveItems.FirstOrDefault(live => live.ProviderIds.Any(
            p => ghost.ProviderIds.TryGetValue(p.Key, out var v) &&
                 string.Equals(v, p.Value, StringComparison.OrdinalIgnoreCase)));
        if (byProvider is not null)
        {
            return byProvider;
        }

        // 2) Same file name in another folder (pretty-renamed / moved file).
        var oldFileName = System.IO.Path.GetFileName(ghost.Path ?? string.Empty);
        if (!string.IsNullOrEmpty(oldFileName))
        {
            var byFileName = liveItems.FirstOrDefault(live =>
                string.Equals(System.IO.Path.GetFileName(live.Path ?? string.Empty), oldFileName, StringComparison.OrdinalIgnoreCase));
            if (byFileName is not null)
            {
                return byFileName;
            }
        }

        // 3) Same name + year.
        return liveItems.FirstOrDefault(live =>
            string.Equals(live.Name, ghost.Name, StringComparison.OrdinalIgnoreCase) &&
            live.ProductionYear == ghost.ProductionYear);
    }

    private static string GetLibraryName(BaseItem item)
    {
        // Walk up to the collection folder that owns this item.
        var parent = item.GetParent();
        while (parent is not null && parent is not MediaBrowser.Controller.Entities.CollectionFolder)
        {
            parent = parent.GetParent();
        }

        return parent?.Name ?? "(unknown library)";
    }

    private static CleanupItemDto ToDto(BaseItem item)
    {
        return new CleanupItemDto(
            item.Id,
            item.Name,
            item.ProductionYear,
            item.GetType().Name,
            item.Path,
            !string.IsNullOrEmpty(item.Path) && System.IO.File.Exists(item.Path),
            false,
            new Dictionary<string, string>(item.ProviderIds));
    }
}
