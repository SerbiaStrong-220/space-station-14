// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Robust.Shared.Network;

namespace Content.Server.Players.PlayTimeTracking;

public sealed partial class PlayTimeTrackingManager
{
    private readonly Dictionary<NetUserId, Task> _pendingTrackerWrites = new();

    // Keep the bulk write for players without a pending save. Only overlapping writes need to wait.
    private Task SaveTrackerUpdatesAsync(List<PlayTimeUpdate> updates)
    {
        if (updates.Count == 0)
            return Task.CompletedTask;

        if (_pendingTrackerWrites.Count == 0)
            return WriteTrackerBatchAsync(Task.CompletedTask, updates);

        return Task.WhenAll(updates
            .GroupBy(update => _pendingTrackerWrites.GetValueOrDefault(update.User, Task.CompletedTask))
            .Select(batch => WriteTrackerBatchAsync(batch.Key, batch.ToArray())));
    }

    private async Task WriteTrackerBatchAsync(Task previous, IReadOnlyCollection<PlayTimeUpdate> batch)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach (var update in batch)
            _pendingTrackerWrites[update.User] = completion.Task;

        try
        {
            await previous;
            await _db.UpdatePlayTimes(batch);
        }
        finally
        {
            foreach (var update in batch)
            {
                if (_pendingTrackerWrites.TryGetValue(update.User, out var pending) && pending == completion.Task)
                    _pendingTrackerWrites.Remove(update.User);
            }

            completion.SetResult();
        }
    }
}
