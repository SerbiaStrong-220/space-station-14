// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Instruments;
using Content.Shared.SS220.ExplosionAftermath;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client.SS220.ExplosionAftermath;

/// <summary>Mutes game audio locally without changing audio parameters or the user's volume settings.</summary>
public sealed partial class BlastHearingLossSystem : EntitySystem
{
    private const float RingVolume = -8f;
    private const float RingFadeOutDuration = 0.5f;
    private const float MinimumRingGain = 0.001f;
    private static readonly SoundSpecifier RingSound = new SoundPathSpecifier("/Audio/SS220/Effects/Explosion/tinnitus.ogg");

    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private InstrumentSystem _instruments = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;

    private EntityUid? _ringing;
    private bool _wasMuted;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(AudioSystem));
        UpdatesAfter.Add(typeof(InstrumentSystem));

        InitializeAudioFilter();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_players.LocalEntity is not { } listener
            || !_status.TryGetStatusEffect(listener, BlastHearingLossComponent.EffectPrototype, out var effect)
            || !TryComp(effect, out StatusEffectComponent? status))
        {
            ResetEffects();
            return;
        }

        var remaining = status.EndEffectTime is { } end
            ? (float) (end - _timing.CurTime).TotalSeconds
            : RingFadeOutDuration;
        UpdateRinging(remaining);
        SetAudioFilter(true);

        // AudioSystem can skip frames between mixer updates. Mute new bursts (e.g. turret fire)
        // immediately so individual shots cannot leak through before ProcessMutedStream runs.
        var audio = EntityQueryEnumerator<AudioComponent>();
        while (audio.MoveNext(out var uid, out var sound))
        {
            if (uid != _ringing && !_blastSounds.HasComp(uid))
                sound.Gain = 0f;
        }

        MuteInstruments();
        _wasMuted = true;
    }

    public override void Shutdown()
    {
        ResetEffects();
        base.Shutdown();
    }

    private void ResetEffects()
    {
        StopRinging();
        SetAudioFilter(false);

        if (_wasMuted)
            RestoreInstruments();

        _wasMuted = false;
    }

    private void UpdateRinging(float remaining)
    {
        if (remaining <= 0f)
        {
            StopRinging();
            return;
        }

        if (!TryComp(_ringing, out AudioComponent? audio))
        {
            var playing = _audio.PlayGlobal(RingSound, Filter.Local(), false,
                AudioParams.Default.WithLoop(true).WithVolume(RingVolume));
            if (playing is not { } sound)
                return;

            _ringing = sound.Entity;
            audio = sound.Component;
        }

        var gain = Math.Clamp(remaining / RingFadeOutDuration, MinimumRingGain, 1f);
        _ringingVolume = RingVolume + 20f * MathF.Log10(gain);
        audio.Volume = _ringingVolume;
    }

    private void StopRinging()
    {
        if (TryComp(_ringing, out AudioComponent? audio))
        {
            // Stop immediately: Stop() only queues deletion, so the next audio pass could restart the loop.
            audio.Gain = 0f;
            audio.Started = true;
            _audio.SetState(_ringing, AudioState.Stopped, force: true, component: audio);
            _audio.Stop(_ringing);
        }

        _ringing = null;
    }

    private void MuteInstruments()
    {
        var query = EntityQueryEnumerator<InstrumentComponent>();
        while (query.MoveNext(out _, out var instrument))
        {
            if (instrument.Renderer is not { Disposed: false } renderer)
                continue;

            // Stop sustained notes once when this renderer is muted; reject new notes until recovery.
            var stopNotes = false;
            for (var channel = 0; channel < renderer.FilteredChannels.Length; channel++)
            {
                if (!renderer.FilteredChannels[channel])
                {
                    stopNotes = true;
                    break;
                }
            }

            renderer.FilteredChannels.SetAll(true);
            if (stopNotes)
                renderer.StopAllNotes();
        }
    }

    private void RestoreInstruments()
    {
        var query = EntityQueryEnumerator<InstrumentComponent>();
        while (query.MoveNext(out var uid, out var instrument))
        {
            if (instrument.Renderer is { Disposed: false })
                _instruments.UpdateRenderer(uid, instrument);
        }
    }
}
