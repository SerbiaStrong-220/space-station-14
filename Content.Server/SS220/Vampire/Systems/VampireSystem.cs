// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Body.Components;
using Content.Server.SS220.Vampire.Components;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.SS220.Vampire;
using Content.Shared.SS220.Vampire.Components;
using Content.Shared.SS220.Vampire.UI;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private HungerSystem _hunger = default!;

    private static readonly EntProtoId EscapeObjective = "VampireEscapeObjective";
    private static readonly EntProtoId BookAction = "ActionVampireBook";
    private static readonly EntProtoId FeedAction = "ActionVampireFeed";
    private static readonly EntProtoId HypnosisAction = "ActionVampireHypnosis";

    private static readonly ProtoId<AlertPrototype> Phylactery = "VampirePhylactery";
    private static readonly ProtoId<AlertCategoryPrototype> Breathing = "Breathing";

    private const float Capacity = 550f;
    private const float HungerThreshold = 160f;
    private const int HypnosisCost = 25;
    private const int PhylacterySeverity = 18;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VampireComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<VampireComponent, ComponentShutdown>(OnShutdown);

        InitializePhysiology();
        InitializeFeeding();
        InitializeAbilities();
        InitializeTraits();
        InitializeLifecycle();
        InitializeUi();
    }

    private void OnInit(Entity<VampireComponent> ent, ref MapInitEvent args)
    {
        _ui.SetUi((ent, EnsureComp<UserInterfaceComponent>(ent)),
            VampireBookKey.Book,
            new InterfaceData("VampireBookBoundUserInterface"));

        Give(ent, VampireAbility.Book, BookAction);
        Give(ent, VampireAbility.Feed, FeedAction);
        Give(ent, VampireAbility.Hypnosis, HypnosisAction);

        // Keep metabolism intact: carried reagents, medicines and alcohol still work.
        if (TryComp<HungerComponent>(ent, out var hunger))
        {
            ent.Comp.HungerBeforeCurse = _hunger.GetHunger(hunger);
            ent.Comp.OriginalHunger = _serialization.CreateCopy(hunger, notNullableOverride: true);

            RemComp<HungerComponent>(ent);
        }

        if (TryComp<ThirstComponent>(ent, out var thirst))
        {
            ent.Comp.OriginalThirst = _serialization.CreateCopy(thirst, notNullableOverride: true);

            RemComp<ThirstComponent>(ent);
            _alerts.ClearAlertCategory(ent.Owner, thirst.ThirstyCategory);
        }

        if (TryComp<RespiratorComponent>(ent, out var respirator))
        {
            // A plain EnsureComp<RespiratorComponent> would lose the configured required damage specs.
            ent.Comp.OriginalRespirator = _serialization.CreateCopy(respirator, notNullableOverride: true);

            RemComp<RespiratorComponent>(ent);
            _alerts.ClearAlertCategory(ent.Owner, Breathing);
        }

        ent.Comp.NextTick = _timing.CurTime + TimeSpan.FromSeconds(1);

        _movement.RefreshMovementSpeedModifiers(ent);
        RefreshBlood(ent);
    }

    private void OnShutdown(Entity<VampireComponent> ent, ref ComponentShutdown args)
    {
        StopFeeding(ent, notify: false);
        ForgetBody(ent);

        if (TerminatingOrDeleted(ent.Owner))
            return;

        ent.Comp.Revoked = true;
        UnregisterVampire(ent);

        _ui.CloseUi(ent.Owner, VampireBookKey.Book);

        foreach (var action in ent.Comp.Actions.Values)
        {
            _actions.RemoveAction(ent.Owner, action);
        }

        _alerts.ClearAlert(ent.Owner, Phylactery);
        RemComp<VampireBloodAlertComponent>(ent);

        if (ent.Comp.OriginalHunger is { } hunger && !HasComp<HungerComponent>(ent))
        {
            AddComp(ent.Owner, hunger);
            _hunger.SetHunger(ent.Owner, ent.Comp.HungerBeforeCurse, hunger);
        }

        if (ent.Comp.OriginalThirst is { } thirst && !HasComp<ThirstComponent>(ent))
        {
            AddComp(ent.Owner, thirst);
        }

        if (ent.Comp.OriginalRespirator is { } respirator && !HasComp<RespiratorComponent>(ent))
        {
            AddComp(ent.Owner, respirator);
        }

        _movement.RefreshMovementSpeedModifiers(ent);
    }

    private void Give(Entity<VampireComponent> ent, VampireAbility ability, EntProtoId prototype)
    {
        if (!ent.Comp.Actions.ContainsKey(ability) && _actions.AddAction(ent, prototype.Id) is { } action)
        {
            ent.Comp.Actions.Add(ability, action);
        }
    }

    private void RefreshBlood(Entity<VampireComponent> ent)
    {
        var vampire = ent.Comp;
        vampire.Blood = Math.Clamp(vampire.Blood, 0f, Capacity);

        var counter = EnsureComp<VampireBloodAlertComponent>(ent);
        var amount = (int) vampire.Blood;

        if (counter.Amount != amount || counter.Capacity != (int) Capacity)
        {
            counter.Amount = amount;
            counter.Capacity = (int) Capacity;
            Dirty(ent.Owner, counter);
        }

        var severity = (short) Math.Clamp(
            (int) MathF.Round(PhylacterySeverity * vampire.Blood / Capacity),
            0,
            PhylacterySeverity);

        if (severity != vampire.AlertLevel)
        {
            _alerts.ShowAlert(ent.Owner, Phylactery, severity);
            vampire.AlertLevel = severity;
        }

        if (vampire.InHunger != (vampire.Blood < HungerThreshold))
        {
            vampire.InHunger = vampire.Blood < HungerThreshold;
            _movement.RefreshMovementSpeedModifiers(ent);

            if (vampire.InHunger)
            {
                _popup.PopupEntity(Loc.GetString("vampire-hunger-warning"), ent.Owner, ent.Owner);
            }
        }

        RefreshBook(ent);
    }
}
