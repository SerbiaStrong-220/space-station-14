// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Gameplay;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Traits.Assorted;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Shared.Audio;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.SS220.Audio;

/// <summary>
/// A private, non-looping heartbeat for the local player's lowest health stage and critical state.
/// Cadence follows current damage relative to that body's critical and death thresholds.
/// </summary>
public sealed partial class CriticalHeartbeatSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private IResourceCache _resources = default!;

    // HumanHealth severity 4 uses MathF.Round(4 * damage / critThreshold).
    private const float StartHealthFraction = 0.875f;
    private const float SlowBeatSeconds = 1.0f;
    private const float FastBeatSeconds = 0.45f;
    private static readonly TimeSpan EvaluationInterval = TimeSpan.FromSeconds(0.1);
    private static readonly ResPath BeatPath = new("/Audio/SS220/Effects/Heartbeat/heartbeat.ogg");

    private EntityUid? _subject;
    private EntityUid? _stream;
    private TimeSpan _nextEvaluation;
    private TimeSpan _nextBeat;
    private float _urgency;
    private bool _active;
    private bool _roundEnded;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RoundEndMessageEvent>(OnRoundEnd);
        SubscribeNetworkEvent<TickerJoinGameEvent>(OnJoinGame);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundEnd(RoundEndMessageEvent args) => _roundEnded = true;

    private void OnRoundRestart(RoundRestartCleanupEvent args) => _roundEnded = true;

    private void OnJoinGame(TickerJoinGameEvent args) => _roundEnded = args.RoundEnded;

    public override void Shutdown()
    {
        ResetPlayback();
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        // Audio scheduling outside prediction avoids replaying sounds during rollback.
        if (_roundEnded || _timing.Paused || _state.CurrentState is not GameplayState)
        {
            ResetPlayback();
            return;
        }

        if (_player.LocalEntity is not { } uid || TerminatingOrDeleted(uid) || MetaData(uid).EntityPaused)
        {
            ResetPlayback();
            return;
        }

        if (!TryComp<MobStateComponent>(uid, out var mob) ||
            mob.CurrentState is not (MobState.Alive or MobState.Critical))
        {
            ResetPlayback();
            return;
        }

        if (_subject != uid)
        {
            ResetPlayback();
            _subject = uid;
        }

        var now = _timing.RealTime;
        if (now >= _nextEvaluation)
        {
            _nextEvaluation = now + EvaluationInterval;
            UpdateUrgency(uid, mob.CurrentState, now);
        }

        if (!_active || now < _nextBeat)
            return;

        // The clip is shorter than even the fastest interval; the stop also
        // protects against overlap on pause, delayed playback or timing changes.
        _stream = _audio.Stop(_stream);
        var volume = MathHelper.Lerp(-2f, 0f, _urgency);
        // The AudioStream overload is local-only without a recorded global-audio replay event.
        if (_resources.TryGetResource<AudioResource>(BeatPath, out var beat))
            _stream = _audio.PlayGlobal(beat.AudioStream, null, AudioParams.Default.WithVolume(volume))?.Entity;
        _nextBeat = now + TimeSpan.FromSeconds(MathHelper.Lerp(SlowBeatSeconds, FastBeatSeconds, _urgency));
    }

    private void UpdateUrgency(EntityUid uid, MobState state, TimeSpan now)
    {
        if (!TryComp<DamageableComponent>(uid, out var damageable) ||
            !TryComp<MobThresholdsComponent>(uid, out var thresholds) ||
            !thresholds.ShowOverlays)
        {
            StopBeat();
            return;
        }

        if (state == MobState.Alive && _statusEffects.TryEffectsWithComp<PainNumbnessStatusEffectComponent>(uid, out _))
        {
            StopBeat();
            return;
        }

        if (!_thresholds.TryGetThresholdForState(uid, MobState.Critical, out var crit, thresholds) ||
            !_thresholds.TryGetDeadThreshold(uid, out var dead, thresholds))
        {
            StopBeat();
            return;
        }

        var critDamage = crit.Value.Float();
        var deadDamage = dead.Value.Float();
        var startDamage = critDamage * StartHealthFraction;
        var damage = _damageable.GetTotalDamage((uid, damageable)).Float();
        if (critDamage <= 0f || deadDamage <= critDamage ||
            state == MobState.Alive && damage < startDamage)
        {
            StopBeat();
            return;
        }

        _urgency = Math.Clamp((damage - startDamage) / (deadDamage - startDamage), 0f, 1f);
        if (!_active)
        {
            _active = true;
            _nextBeat = now;
        }
    }

    private void StopBeat()
    {
        _active = false;
        _stream = _audio.Stop(_stream);
    }

    private void ResetPlayback()
    {
        StopBeat();
        _subject = null;
        _nextEvaluation = TimeSpan.Zero;
        _nextBeat = TimeSpan.Zero;
    }
}
