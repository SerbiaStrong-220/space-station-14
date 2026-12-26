// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Threading.Tasks;
using Content.Shared.Preferences;
using Robust.Shared.Asynchronous;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    [Dependency] private ITaskManager _taskManager = default!;

    // Accessed on the game thread. A write can outlive the session that submitted it.
    private readonly Dictionary<NetUserId, Task> _pendingCharacterWrites = new();

    public void Shutdown()
    {
        _taskManager.BlockWaitOnTask(Task.WhenAll(_pendingCharacterWrites.Values));
    }

    private async Task QueueCharacterWrite(NetUserId userId, Func<Task> write)
    {
        var previous = _pendingCharacterWrites.GetValueOrDefault(userId, Task.CompletedTask);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingCharacterWrites[userId] = completion.Task;

        try
        {
            await previous;
            await write();
        }
        finally
        {
            // Report errors to the caller, but let later writes proceed.
            if (_pendingCharacterWrites[userId] == completion.Task)
                _pendingCharacterWrites.Remove(userId);

            completion.SetResult();
        }
    }

    // Profile.Clone copies the dictionary, but validation mutates the role loadouts themselves.
    private static HumanoidCharacterProfile CopyForStorage(HumanoidCharacterProfile profile)
    {
        var copy = profile.Clone();
        foreach (var role in profile.Loadouts.Values)
        {
            copy.SetLoadout(role.Clone());
        }

        return copy;
    }

    // Only the database may retain unverified selections. The client and spawning use the validated profile.
    private static HumanoidCharacterProfile PreserveUnavailableSelections(
        HumanoidCharacterProfile saved,
        HumanoidCharacterProfile previous,
        HumanoidCharacterProfile current)
    {
        var result = CopyForStorage(current);
        foreach (var (provider, voice) in saved.VoicePreferences)
        {
            if (previous.VoicePreferences.TryGetValue(provider, out var before) &&
                current.VoicePreferences.TryGetValue(provider, out var after) && before == after)
                result.VoicePreferences[provider] = voice;
        }

        foreach (var (role, savedRole) in saved.Loadouts)
        {
            if (!previous.Loadouts.TryGetValue(role, out var previousRole) ||
                !result.Loadouts.TryGetValue(role, out var currentRole))
                continue;

            foreach (var (group, selection) in savedRole.SelectedLoadouts)
            {
                if (previousRole.SelectedLoadouts.TryGetValue(group, out var before) &&
                    currentRole.SelectedLoadouts.TryGetValue(group, out var after) && before.SequenceEqual(after))
                    currentRole.SelectedLoadouts[group] = selection;
            }
        }

        return result;
    }
}
