using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.MessCleanup.Models;
using Jellyfin.Plugin.MessCleanup.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.MessCleanup.Controllers;

/// <summary>
/// REST endpoints for the Mess Cleanup admin page. Jellyfin automatically registers
/// plugin assemblies as MVC application parts, so no manual registration is needed.
/// </summary>
[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("MessCleanup")]
public class MessCleanupController : ControllerBase
{
    private readonly DuplicateScanner _duplicateScanner;
    private readonly PathChangeScanner _pathChangeScanner;
    private readonly OrphanedMetadataScanner _orphanedMetadataScanner;
    private readonly CleanupService _cleanupService;

    /// <summary>Initializes a new instance of the <see cref="MessCleanupController"/> class.</summary>
    public MessCleanupController(
        DuplicateScanner duplicateScanner,
        PathChangeScanner pathChangeScanner,
        OrphanedMetadataScanner orphanedMetadataScanner,
        CleanupService cleanupService)
    {
        _duplicateScanner = duplicateScanner;
        _pathChangeScanner = pathChangeScanner;
        _orphanedMetadataScanner = orphanedMetadataScanner;
        _cleanupService = cleanupService;
    }

    /// <summary>Runs the duplicate scan (provider-id, name+year, episode-slot groups).</summary>
    [HttpGet("Duplicates")]
    public ActionResult<IReadOnlyList<DuplicateGroupDto>> GetDuplicates()
    {
        var config = Plugin.Instance?.Configuration;
        return Ok(_duplicateScanner.GetDuplicateGroups(
            config?.ReportAllExistingDuplicates ?? false,
            config?.IgnoreMergedVersions ?? true));
    }

    /// <summary>Runs the ghost scan (missing paths + re-link candidates).</summary>
    [HttpGet("Ghosts")]
    public ActionResult<IReadOnlyList<GhostDto>> GetGhosts() => Ok(_pathChangeScanner.GetGhosts());

    /// <summary>Runs the orphaned-metadata scan.</summary>
    [HttpGet("Orphans")]
    public ActionResult<IReadOnlyList<OrphanDto>> GetOrphans() => Ok(_orphanedMetadataScanner.GetOrphans());

    /// <summary>Combined report: duplicates + ghosts + orphans in one call.</summary>
    [HttpGet("Scan")]
    public ActionResult<ScanReport> Scan()
    {
        var config = Plugin.Instance?.Configuration;
        return Ok(new ScanReport(
            _duplicateScanner.GetDuplicateGroups(
                config?.ReportAllExistingDuplicates ?? false,
                config?.IgnoreMergedVersions ?? true),
            _pathChangeScanner.GetGhosts(),
            _orphanedMetadataScanner.GetOrphans(),
            DateTimeOffset.Now));
    }

    /// <summary>Forgets the given items from the library DB (files are never deleted).</summary>
    [HttpPost("ForgetItems")]
    public ActionResult<CleanupActionReport> ForgetItems([FromBody] ForgetItemsRequest request)
    {
        var rows = request.Ids.Select(id => _cleanupService.ForgetItem(id)).ToList();
        return Ok(new CleanupActionReport("ForgetItems", rows));
    }

    /// <summary>Deletes the given orphaned metadata directories (re-checked before each delete).</summary>
    [HttpPost("DeleteOrphans")]
    public ActionResult<CleanupActionReport> DeleteOrphans([FromBody] DeleteOrphansRequest request)
    {
        var rows = request.Paths.Select(p =>
        {
            var ok = _orphanedMetadataScanner.TryDeleteOrphan(p, out var message);
            return new ActionResultRow(p, ok, message);
        }).ToList();

        return Ok(new CleanupActionReport("DeleteOrphans", rows));
    }

    /// <summary>Kicks the built-in "Scan Media Library" task.</summary>
    [HttpPost("Rescan")]
    public ActionResult<string> Rescan()
    {
        try
        {
            return Ok(_cleanupService.StartLibraryScan());
        }
        catch (InvalidOperationException ex)
        {
            return Problem(ex.Message);
        }
    }

    /// <summary>Is the library scan currently running?</summary>
    [HttpGet("ScanStatus")]
    public ActionResult<bool> ScanStatus() => Ok(_cleanupService.IsLibraryScanRunning());
}
