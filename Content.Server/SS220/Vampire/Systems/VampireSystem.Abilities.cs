// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Vampire.Components;
using Content.Shared.Actions.Components;
using Content.Shared.Emoting;
using Content.Shared.Mobs.Components;
using Content.Shared.Speech;
using Content.Shared.SS220.Vampire;
using Content.Shared.SS220.Vampire.Events;
using Content.Shared.SS220.Vampire.UI;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem
{
    [Dependency] private SharedStunSystem _stun = default!;

    private static readonly EntProtoId MesmerizedEffect = "VampireMesmerized";
    private static readonly TimeSpan HypnosisDuration = TimeSpan.FromSeconds(20);
    private const float HypnosisRange = 2f;

    private void InitializeAbilities()
    {
        SubscribeLocalEvent<StatusEffectContainerComponent, SpeakAttemptEvent>(OnSpeakWhenMesmerized);
        SubscribeLocalEvent<StatusEffectContainerComponent, EmoteAttemptEvent>(OnEmoteWhenMesmerized);
        SubscribeLocalEvent<VampireComponent, VampireUseActionEvent>(OnUse);
    }

    private void OnSpeakWhenMesmerized(Entity<StatusEffectContainerComponent> ent, ref SpeakAttemptEvent args)
    {
        if (_effects.TryGetStatusEffect(ent.Owner, MesmerizedEffect, out _))
        {
            args.Cancel();
        }
    }

    private void OnEmoteWhenMesmerized(Entity<StatusEffectContainerComponent> ent, ref EmoteAttemptEvent args)
    {
        if (_effects.TryGetStatusEffect(ent.Owner, MesmerizedEffect, out _))
        {
            args.Cancel();
        }
    }

    private void OnUse(Entity<VampireComponent> ent, ref VampireUseActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || !_mobs.IsAlive(ent))
            return;

        if (!ent.Comp.Actions.TryGetValue(args.Ability, out var granted) || granted != args.Action.Owner)
            return;

        if (!TryComp<ActionComponent>(granted, out var action) ||
            !action.Enabled || action.Cooldown?.End > _timing.CurTime)
            return;

        switch (args.Ability)
        {
            case VampireAbility.Book:
                _ui.TryToggleUi(ent.Owner, VampireBookKey.Book, ent.Owner);
                RefreshBook(ent);
                break;

            case VampireAbility.Feed:
                if (!TryBeginFeed(ent))
                    return;
                break;

            case VampireAbility.Hypnosis:
                if (ent.Comp.Blood < HypnosisCost || !TryHypnotize(ent))
                    return;

                ent.Comp.Blood -= HypnosisCost;
                break;

            default:
                return;
        }

        args.Handled = true;
        RefreshBlood(ent);
    }

    private bool TryHypnotize(Entity<VampireComponent> ent)
    {
        var affected = false;

        foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(ent).Coordinates, HypnosisRange))
        {
            if (other.Owner == ent.Owner ||
                !_mobs.IsAlive(other.Owner) ||
                HasComp<VampireComponent>(other.Owner))
            {
                continue;
            }

            if (!_interaction.InRangeUnobstructed(ent.Owner, other.Owner, HypnosisRange) ||
                !_stun.TryUpdateParalyzeDuration(other.Owner, HypnosisDuration))
            {
                continue;
            }

            _effects.TryAddStatusEffectDuration(other.Owner, MesmerizedEffect, HypnosisDuration);
            affected = true;
        }

        return affected;
    }
}
