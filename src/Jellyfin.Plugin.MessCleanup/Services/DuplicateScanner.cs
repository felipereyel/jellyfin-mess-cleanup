using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.MessCleanup.Models;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.MessCleanup.Services;

/// <summary>
/// Finds library entries that look like the same content: same provider IDs, same
/// name+year, or same episode slot. Grouping logic is pure so it is unit-testable.
/// </summary>
public class DuplicateScanner
{
    private readonly ILibraryManager _libraryManager;

    /// <summary>Initializes a new instance of the <see cref="DuplicateScanner"/> class.</summary>
    public DuplicateScanner(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <summary>Runs the duplicate scan and classifies every group.</summary>
    public List<DuplicateGroupDto> GetDuplicateGroups(bool reportAmbiguous, bool ignoreMergedVersions)
    {
        var items = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = Plugin.Instance?.Configuration.ScanKinds.ToArray() ?? new[] { Jellyfin.Data.Enums.BaseItemKind.Movie },
            Recursive = true
        });

        var groups = BuildGroups(items);

        var result = new List<DuplicateGroupDto>();
        foreach (var (key, members) in groups)
        {
            var classified = Classify(members, key.Reason);
            if (classified.Class == DuplicateGroupClass.MergedVersions && ignoreMergedVersions)
            {
                continue;
            }

            if (classified.Class == DuplicateGroupClass.Ambiguous && !reportAmbiguous)
            {
                continue;
            }

            result.Add(classified);
        }

        // Ghost suspects first, then ambiguous, then merged.
        return result.OrderBy(g => g.Class).ThenBy(g => g.GroupKey).ToList();
    }

    private static Dictionary<(string Reason, string Key), List<BaseItem>> BuildGroups(IReadOnlyList<BaseItem> items)
    {
        var groups = new Dictionary<(string, string), List<BaseItem>>();

        void Add(string reason, string key, BaseItem item)
        {
            var k = (reason, key);
            if (!groups.TryGetValue(k, out var list))
            {
                list = new List<BaseItem>();
                groups.Add(k, list);
            }

            if (!list.Contains(item))
            {
                list.Add(item);
            }
        }

        foreach (var item in items)
        {
            // Strongest signal: shared provider ids (tmdb/imdb/tvdb). Only match on the
            // canonical provider so e.g. two different IMDb ids on one TMDB id still group.
            foreach (var provider in new[] { "tmdb", "tvdb", "imdb" })
            {
                if (item.ProviderIds.TryGetValue(provider, out var value) && !string.IsNullOrEmpty(value))
                {
                    Add("provider-id", provider + ":" + value + ":" + GetItemKindSlot(item), item);
                }
            }

            // Fallback signal: same name + year (and same kind slot).
            if (!string.IsNullOrEmpty(item.Name))
            {
                Add("name-year", item.Name.Trim().ToUpperInvariant() + "|" + item.ProductionYear + "|" + GetItemKindSlot(item), item);
            }
        }

        return groups.Where(kv => kv.Value.Count > 1)
                     .ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    private static string GetItemKindSlot(BaseItem item)
    {
        // Episodes must match on series/season/episode, not on the shared "Episode" name.
        if (item is MediaBrowser.Controller.Entities.TV.Episode episode)
        {
            return "episode:" + episode.SeriesId + ":" + episode.ParentIndexNumber + ":" + episode.IndexNumber;
        }

        return item.GetType().Name;
    }

    /// <summary>Classifies a single group of duplicate members.</summary>
    public static DuplicateGroupDto Classify(IReadOnlyList<BaseItem> members, string reason)
    {
        var live = members.Where(PathExists).ToList();
        var dead = members.Where(m => !PathExists(m)).ToList();

        var isMerged = members.All(IsMergedVersionMember);
        var dtoItems = members.Select(ToDto).ToList();

        DuplicateGroupClass @class;
        if (isMerged)
        {
            @class = DuplicateGroupClass.MergedVersions;
        }
        else if (dead.Count > 0 && live.Count > 0)
        {
            @class = DuplicateGroupClass.GhostSuspect;
        }
        else
        {
            @class = DuplicateGroupClass.Ambiguous;
        }

        return new DuplicateGroupDto(@class, reason, reason + "|" + dtoItems[0].Name, dtoItems);
    }

    private static bool IsMergedVersionMember(BaseItem item)
    {
        // Merge Versions merges alternate movie versions under a primary item;
        // members point at the primary via PrimaryVersionId.
        var prop = item.GetType().GetProperty("PrimaryVersionId");
        return prop?.GetValue(item) is string id && !string.IsNullOrEmpty(id);
    }

    /// <summary>True when the item has a physical file that exists on disk.</summary>
    public static bool PathExists(BaseItem item)
    {
        if (string.IsNullOrEmpty(item.Path))
        {
            return true; // virtual items (no file) are not path problems
        }

        return System.IO.File.Exists(item.Path);
    }

    private static CleanupItemDto ToDto(BaseItem item)
    {
        return new CleanupItemDto(
            item.Id,
            item.Name,
            item.ProductionYear,
            item.GetType().Name,
            item.Path,
            PathExists(item),
            IsMergedVersionMember(item),
            new Dictionary<string, string>(item.ProviderIds));
    }
}
