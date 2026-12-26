// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos.Components;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emoting;
using Content.Shared.FixedPoint;
using Content.Shared.Medical;
using Content.Shared.Speech;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.SS220.VoiceOfGod;

public sealed partial class VoiceOfGodSystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private SleepingSystem _sleep = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private VomitSystem _vomit = default!;

    private static readonly EntProtoId SilenceEffect = "StatusEffectVoiceOfGodSilence";
    private static readonly EntProtoId SleepEffect = "StatusEffectVoiceOfGodSleep";

    private void InitializeEffects()
    {
        SubscribeLocalEvent<StatusEffectContainerComponent, SpeakAttemptEvent>(OnSpeakAttempt);
        SubscribeLocalEvent<StatusEffectContainerComponent, EmoteAttemptEvent>(OnEmoteAttempt);
        SubscribeLocalEvent<StatusEffectContainerComponent, SleepStateChangedEvent>(OnSleepChanged);
        SubscribeLocalEvent<VoiceOfGodSleepStatusEffectComponent, StatusEffectAppliedEvent>(OnSleepApplied);
        SubscribeLocalEvent<VoiceOfGodSleepStatusEffectComponent, StatusEffectRemovedEvent>(OnSleepRemoved);
    }

    private void ApplyCommand(EntityUid caster, EntityUid target, VoiceOfGodCommand command)
    {
        switch (command)
        {
            case VoiceOfGodCommand.Fall:
                _stun.TryKnockdown(target, TimeSpan.FromSeconds(4));
                break;
            case VoiceOfGodCommand.Silence:
                _status.TryUpdateStatusEffectDuration(target, SilenceEffect, TimeSpan.FromSeconds(10));
                break;
            case VoiceOfGodCommand.Sleep:
                if (!HasComp<SleepingComponent>(target) || _status.HasEffectComp<VoiceOfGodSleepStatusEffectComponent>(target))
                    _status.TryUpdateStatusEffectDuration(target, SleepEffect, TimeSpan.FromSeconds(10));
                break;
            case VoiceOfGodCommand.Burn:
                if (TryComp<FlammableComponent>(target, out var flammable))
                {
                    _flammable.AdjustFireStacks(target, 1f, flammable);
                    _flammable.Ignite(target, caster, flammable, caster);
                }
                break;
            case VoiceOfGodCommand.Repulse:
                var direction = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(caster);
                if (direction != Vector2.Zero)
                {
                    _throwing.TryThrow(target, direction.Normalized() * 3f, 5f, caster,
                        pushbackRatio: 0f, recoil: false, compensateFriction: true);
                }
                break;
            case VoiceOfGodCommand.Die:
                _damage.TryChangeDamage(target, new DamageSpecifier { DamageDict = { ["Slash"] = 30 } }, origin: caster);
                break;
            case VoiceOfGodCommand.Vomit:
                _vomit.Vomit(target);
                break;
            case VoiceOfGodCommand.SayName:
                _chat.TrySendInGameICMessage(target, FormattedMessage.EscapeText(Name(caster)), InGameICChatType.Speak,
                    ChatTransmitRange.Normal, checkRadioPrefix: false);
                break;
            case VoiceOfGodCommand.Heal:
                if (TryComp<DamageableComponent>(target, out var damageable))
                    Heal(caster, (target, damageable));
                break;
        }
    }

    private void Heal(EntityUid caster, Entity<DamageableComponent> target)
    {
        var wounds = _damage.GetPositiveDamage(target, "Brute") + _damage.GetPositiveDamage(target, "Burn");
        var remaining = wounds.GetTotal();
        if (remaining <= 0)
            return;

        // Distribute a single budget, including the rounding remainder, across both groups.
        var budget = FixedPoint2.Min(remaining, FixedPoint2.New(50));
        var healing = new DamageSpecifier();
        foreach (var (type, amount) in wounds.DamageDict)
        {
            var healed = FixedPoint2.Min(amount, budget * ((double) amount.Value / remaining.Value));
            healing.DamageDict[type] = -healed;
            budget -= healed;
            remaining -= amount;
        }

        _damage.TryChangeDamage(target.AsNullable(), healing, ignoreResistances: true, origin: caster);
    }

    private void OnSpeakAttempt(Entity<StatusEffectContainerComponent> ent, ref SpeakAttemptEvent args)
    {
        if (args.Cancelled || !_status.HasEffectComp<VoiceOfGodSilenceStatusEffectComponent>(ent))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("speech-muted"), ent, ent);
    }

    private void OnEmoteAttempt(Entity<StatusEffectContainerComponent> ent, ref EmoteAttemptEvent args)
    {
        if (!args.Cancelled && _status.HasEffectComp<VoiceOfGodSilenceStatusEffectComponent>(ent))
            args.Cancel();
    }

    private void OnSleepApplied(Entity<VoiceOfGodSleepStatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        if (HasComp<SleepingComponent>(args.Target) || !_sleep.TrySleeping(args.Target))
        {
            QueueDel(ent);
            return;
        }

        ent.Comp.StartedSleeping = true;
    }

    private void OnSleepChanged(Entity<StatusEffectContainerComponent> ent, ref SleepStateChangedEvent args)
    {
        // Waking early must not make a later, unrelated sleep end with this command.
        if (!args.FellAsleep && _status.HasEffectComp<VoiceOfGodSleepStatusEffectComponent>(ent))
            _status.TryRemoveStatusEffect(ent, SleepEffect);
    }

    private void OnSleepRemoved(Entity<VoiceOfGodSleepStatusEffectComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (ent.Comp.StartedSleeping && !TerminatingOrDeleted(args.Target))
            _sleep.TryWaking(args.Target);
    }
}
