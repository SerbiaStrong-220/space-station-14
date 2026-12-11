// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.ExplosionAftermath;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Map;

namespace Content.Client.SS220.ExplosionAftermath;

public sealed partial class BlastHearingLossSystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    private EntityQuery<ExplosionSoundComponent> _blastSounds;
    private bool _audioFilterEnabled;
    private float _ringingVolume = RingVolume;

    private void InitializeAudioFilter()
    {
        _blastSounds = GetEntityQuery<ExplosionSoundComponent>();
    }

    private void SetAudioFilter(bool enabled)
    {
        if (_audioFilterEnabled == enabled)
            return;

        if (enabled)
            _audio.ProcessStreamOverride += ProcessMutedStream;
        else
            _audio.ProcessStreamOverride -= ProcessMutedStream;

        _audioFilterEnabled = enabled;
    }

    private void ProcessMutedStream(EntityUid uid, AudioComponent audio, TransformComponent xform, MapCoordinates listener)
    {
        if (uid != _ringing && !_blastSounds.HasComp(uid))
        {
            // Do not let the engine restore normal gain even briefly between audio buffers.
            audio.Gain = 0f;
            if (!audio.Started)
            {
                audio.Started = true;
                audio.StartPlaying();
            }
            return;
        }

        // Only ringing and static blast sounds remain audible during hearing loss.
        if (!audio.Started)
        {
            audio.Started = true;
            audio.StartPlaying();
        }

        if (audio.Global)
        {
            if (xform.MapID != MapId.Nullspace && xform.MapID != listener.MapId)
                audio.Gain = 0f;
            else
                audio.Volume = uid == _ringing ? _ringingVolume : audio.Params.Volume;

            return;
        }

        var position = _transform.GetWorldPosition(xform);
        var delta = position - listener.Position;
        var distance = delta.Length();
        if (xform.MapID != listener.MapId || _audio.GetAudioDistance(distance) > audio.MaxDistance)
        {
            audio.Gain = 0f;
            return;
        }

        audio.Position = position;
        audio.Occlusion = (audio.Flags & AudioFlags.NoOcclusion) != 0
            ? 0f
            : _audio.GetOcclusion(listener, delta, distance, xform.ParentUid);
        audio.Volume = audio.Params.Volume;
    }
}
