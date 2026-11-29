using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.MessCleanup.Models;

/// <summary>How a duplicate group was classified.</summary>
public enum DuplicateGroupClass
{
    /// <summary>Some members are offline/missing — the stale ones can be forgotten.</summary>
    GhostSuspect = 0,

    /// <summary>Members are merged alternate versions (usually intentional).</summary>
    MergedVersions = 1,

    /// <summary>All members have live files; the reason for the duplicate needs human eyes.</summary>
    Ambiguous = 2
}

/// <summary>One library item inside a duplicate group or ghost list.</summary>
public record CleanupItemDto(
    Guid Id,
    string Name,
    int? Year,
    string Type,
    string? Path,
    bool PathExists,
    bool IsMergedParent,
    IReadOnlyDictionary<string, string> ProviderIds);

/// <summary>A group of library entries that look like the same content.</summary>
public record DuplicateGroupDto(
    DuplicateGroupClass Class,
    string MatchReason,
    string GroupKey,
    IReadOnlyList<CleanupItemDto> Items);

/// <summary>A ghost (path missing) and its likely re-link candidate.</summary>
public record GhostDto(
    CleanupItemDto Ghost,
    string OldPath,
    string LibraryName,
    CleanupItemDto? Candidate,
    string? CandidatePath,
    string Note);

/// <summary>An orphaned metadata directory under the internal metadata path.</summary>
public record OrphanDto(string Path, string ItemIdFolderName, long SizeBytes);

/// <summary>Combined scan result shown by the admin page.</summary>
public record ScanReport(
    IReadOnlyList<DuplicateGroupDto> DuplicateGroups,
    IReadOnlyList<GhostDto> Ghosts,
    IReadOnlyList<OrphanDto> OrphanedMetadata,
    DateTimeOffset GeneratedAt);

/// <summary>Request body for the "forget items" action.</summary>
public record ForgetItemsRequest(IReadOnlyList<Guid> Ids);

/// <summary>Request body for the "delete orphaned metadata" action.</summary>
public record DeleteOrphansRequest(IReadOnlyList<string> Paths);

/// <summary>Result row of an action.</summary>
public record ActionResultRow(string Subject, bool Success, string Message);

/// <summary>Result of an action call.</summary>
public record CleanupActionReport(string Action, IReadOnlyList<ActionResultRow> Rows);
