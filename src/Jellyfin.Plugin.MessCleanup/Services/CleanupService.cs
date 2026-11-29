using System;
using System.Linq;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.MessCleanup.Services;

/// <summary>
/// Forgets library rows (DB only — files stay on disk) and triggers the built-in
/// "Scan Media Library" task for the force-rescan action.
/// </summary>
public class CleanupService
{
    private readonly ILibraryManager _libraryManager;
    private readonly ITaskManager _taskManager;

    /// <summary>Initializes a new instance of the <see cref="CleanupService"/> class.</summary>
    public CleanupService(ILibraryManager libraryManager, ITaskManager taskManager)
    {
        _libraryManager = libraryManager;
        _taskManager = taskManager;
    }

    /// <summary>
    /// Removes items from the library database without touching files on disk.
    /// </summary>
    public Models.ActionResultRow ForgetItem(Guid itemId)
    {
        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return new Models.ActionResultRow(itemId.ToString(), false, "Item not found — already forgotten?");
        }

        _libraryManager.DeleteItem(item, new DeleteOptions { DeleteFileLocation = false });
        return new Models.ActionResultRow($"{item.Name} ({itemId})", true, "Forgotten from library DB; file left untouched.");
    }

    /// <summary>Starts the built-in library scan and returns its progress id.</summary>
    public string StartLibraryScan()
    {
        var worker = FindLibraryScanTask() ?? throw new InvalidOperationException("Library scan task not found.");
        _taskManager.Execute(worker, new TaskOptions());
        return worker.Id.ToString();
    }

    /// <summary>True while the built-in library scan is running.</summary>
    public bool IsLibraryScanRunning()
    {
        var worker = FindLibraryScanTask();
        return worker is not null && worker.State == MediaBrowser.Model.Tasks.TaskState.Running;
    }

    private IScheduledTaskWorker? FindLibraryScanTask()
    {
        return _taskManager.ScheduledTasks.FirstOrDefault(w =>
                   w.ScheduledTask.GetType().Name == "RefreshLibraryTask")
               ?? _taskManager.ScheduledTasks.FirstOrDefault(w =>
                   string.Equals(w.Name, "Scan media library", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(w.Name, "Scan Media Library", StringComparison.OrdinalIgnoreCase));
    }
}
