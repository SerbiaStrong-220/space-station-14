// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Managers;
using Content.Server.Nutrition.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition;
using Content.Shared.SS220.Mood.Components;
using Content.Shared.SS220.Mood.Events;
using Content.Shared.SS220.Mood.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Mood.Systems;

public sealed partial class MoodSystem : EntitySystem
{
    [Dependency] private SharedMoodSystem _mood = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    private static readonly EntProtoId Fed = "MoodletFed";

    private static readonly EntProtoId Hungry = "MoodletHungry";

    private static readonly EntProtoId Starving = "MoodletStarving";

    private static readonly EntProtoId GoodFood = "MoodletGoodFood";

    private static readonly EntProtoId BadFood = "MoodletBadFood";

    private static readonly EntProtoId Hug = "MoodletHug";

    private static readonly EntProtoId Pet = "MoodletPet";

    public override void Initialize()
    {
        SubscribeLocalEvent<MoodComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MoodComponent, HungerThresholdChangedEvent>(OnHungerChanged);
        SubscribeLocalEvent<MoodComponent, DamageChangedEvent>(OnDamage);
        SubscribeLocalEvent<MoodComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<MoodComponent, IngestingEvent>(OnIngesting);
        SubscribeLocalEvent<MoodComponent, MoodAlertEvent>(OnAlert);
        SubscribeLocalEvent<InteractionPopupComponent, InteractionSuccessEvent>(OnSocialInteraction);
        InitializeEpisodes();
        InitializeWork();
        InitializeEnvironment();
    }

    private void OnStartup(Entity<MoodComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<MoodVisualMemoryComponent>(ent);
        ent.Comp.NextEnvironmentUpdate = _timing.CurTime + EnvironmentInterval;
        var episode = EnsureComp<MoodEpisodeComponent>(ent);
        episode.NextUpdate = _timing.CurTime + EpisodeUpdateInterval;
        episode.NextCheck = _timing.CurTime + episode.CheckInterval;
        if (TryComp<HungerComponent>(ent, out var hunger))
            UpdateHunger(ent, hunger.CurrentThreshold);
        if (TryComp<DamageableComponent>(ent, out var damage))
            UpdateInjuries(ent, damage);
        _movement.RefreshMovementSpeedModifiers(ent);
        _hunger.RefreshMoodDecayRate(ent.Owner);
    }

    private void OnHungerChanged(Entity<MoodComponent> ent, ref HungerThresholdChangedEvent args)
    {
        UpdateHunger(ent, args.Threshold);
    }

    private void UpdateHunger(Entity<MoodComponent> ent, HungerThreshold threshold)
    {
        var prototype = threshold switch
        {
            HungerThreshold.Overfed or HungerThreshold.Okay => Fed,
            HungerThreshold.Peckish => Hungry,
            _ => Starving,
        };
        _mood.TryAddMoodlet((ent.Owner, ent.Comp), prototype);
    }

    private void OnDamage(Entity<MoodComponent> ent, ref DamageChangedEvent args)
    {
        UpdateInjuries(ent, args.Damageable);
    }

    private void UpdateInjuries(Entity<MoodComponent> ent, DamageableComponent damage)
    {
        var wounds = FixedPoint2.Zero;
        foreach (var (type, amount) in _damage.GetPositiveDamage((ent.Owner, damage)).DamageDict)
        {
            if (ent.Comp.InjuryDamageTypes.Contains(type))
                wounds += amount;
        }
        if (wounds <= 0)
        {
            _mood.TryRemoveMoodlet((ent.Owner, ent.Comp), "injury");
            return;
        }

        EntProtoId effect = wounds.Float() switch
        {
            >= 60f => "MoodletSevereInjury",
            >= 30f => "MoodletInjury",
            _ => "MoodletMinorInjury",
        };
        _mood.TryAddMoodlet((ent.Owner, ent.Comp), effect);
    }

    private void OnMobState(Entity<MoodComponent> ent, ref MobStateChangedEvent args)
    {
        ent.Comp.Active = args.NewMobState != MobState.Dead;
        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.UpdateInterval;
        ent.Comp.EnvironmentDirty = true;
        ent.Comp.NextEnvironmentUpdate = _timing.CurTime + EnvironmentInterval;
        if (TryComp<MoodEpisodeComponent>(ent, out var episode))
        {
            episode.NextUpdate = _timing.CurTime + EpisodeUpdateInterval;
            episode.NextCheck = _timing.CurTime + episode.CheckInterval;
            episode.RecoveryProgress = TimeSpan.Zero;
        }
        if (ent.Comp.Active)
        {
            if (TryComp<HungerComponent>(ent, out var hunger))
                UpdateHunger(ent, hunger.CurrentThreshold);
            if (TryComp<DamageableComponent>(ent, out var damage))
                UpdateInjuries(ent, damage);
        }
        Dirty(ent);
        _movement.RefreshMovementSpeedModifiers(ent);
        _hunger.RefreshMoodDecayRate(ent.Owner);
    }

    private void OnIngesting(Entity<MoodComponent> ent, ref IngestingEvent args)
    {
        if (!TryComp<EdibleComponent>(args.Food, out var edible) || edible.Edible != IngestionSystem.Food)
            return;

        _mood.TryAddMoodlet((ent.Owner, ent.Comp), HasComp<BadFoodComponent>(args.Food) ? BadFood : GoodFood);
    }

    private void OnSocialInteraction(Entity<InteractionPopupComponent> ent, ref InteractionSuccessEvent args)
    {
        if (HasComp<HumanoidProfileComponent>(ent))
        {
            _mood.TryAddMoodlet(args.User, Hug);
            if (ent.Owner != args.User)
                _mood.TryAddMoodlet(ent.Owner, Hug);
        }
        else
        {
            _mood.TryAddMoodlet(args.User, Pet);
        }
    }

}
