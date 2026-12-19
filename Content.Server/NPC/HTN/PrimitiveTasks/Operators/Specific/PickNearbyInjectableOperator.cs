using System.Threading;
using System.Threading.Tasks;
using Content.Shared.NPC.Components;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.Bots;
using Content.Shared.SS220.Silicons.Bots; //SS220-medibot2.0
using Content.Shared.Emag.Components;
using Content.Shared.Stealth.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes; //ss220 fix medibot
using Content.Shared.FixedPoint;

namespace Content.Server.NPC.HTN.PrimitiveTasks.Operators.Specific;

public sealed partial class PickNearbyInjectableOperator : HTNOperator
{
    [Dependency] private readonly IEntityManager _entManager = default!;
    [Dependency] private IPrototypeManager _proto = default!; //ss220-FixMedibot

    private MedibotSystem _medibot = default!;
    private PathfindingSystem _pathfinding = default!;
    private DamageableSystem _damageable = default!;

    private EntityQuery<DamageableComponent> _damageQuery = default!;
    private EntityQuery<InjectableSolutionComponent> _injectQuery = default!;
    private EntityQuery<NPCRecentlyInjectedComponent> _recentlyInjected = default!;
    private EntityQuery<MobStateComponent> _mobState = default!;
    private EntityQuery<EmaggedComponent> _emaggedQuery = default!;
    private SharedContainerSystem _container = default!; //ss220 stealth inject fix

    [DataField("rangeKey")] public string RangeKey = NPCBlackboard.MedibotInjectRange;

    /// <summary>
    /// Target entity to inject
    /// </summary>
    [DataField("targetKey", required: true)]
    public string TargetKey = string.Empty;

    /// <summary>
    /// Target entitycoordinates to move to.
    /// </summary>
    [DataField("targetMoveKey", required: true)]
    public string TargetMoveKey = string.Empty;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _medibot = sysManager.GetEntitySystem<MedibotSystem>();
        _pathfinding = sysManager.GetEntitySystem<PathfindingSystem>();
        _damageable = sysManager.GetEntitySystem<DamageableSystem>();

        _damageQuery = _entManager.GetEntityQuery<DamageableComponent>();
        _injectQuery = _entManager.GetEntityQuery<InjectableSolutionComponent>();
        _recentlyInjected = _entManager.GetEntityQuery<NPCRecentlyInjectedComponent>();
        _mobState = _entManager.GetEntityQuery<MobStateComponent>();
        _emaggedQuery = _entManager.GetEntityQuery<EmaggedComponent>();
        _container = sysManager.GetEntitySystem<SharedContainerSystem>(); //ss220 npc stealth inject fix
    }

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);

        if (!blackboard.TryGetValue<float>(RangeKey, out var range, _entManager))
            return (false, null);

        if (!_entManager.TryGetComponent<MedibotComponent>(owner, out var medibot))
            return (false, null);

        //SS220-medibot2.0 begin
        MedibotModeComponent? modeComp = null;
        if (_entManager.TryGetComponent<MedibotModeComponent>(owner, out modeComp))
        {
            var modeRadius = modeComp.Radii.GetValueOrDefault(modeComp.Mode, 0f);
            if (modeRadius <= 0f)
                return (false, null);
        }
        //SS220-medibot2.0 end

        var stealthQuery = _entManager.GetEntityQuery<StealthComponent>(); //ss220 medibot inject in stealth entity fix

        if (!blackboard.TryGetValue<IEnumerable<KeyValuePair<EntityUid, float>>>("TargetList", out var patients, _entManager))
            return (false, null);

        var isEmagged = _emaggedQuery.HasComponent(owner); //ss220-FixMedibot

        foreach (var (entity, _) in patients)
        {
            if (_mobState.TryGetComponent(entity, out var state) &&
                _injectQuery.HasComponent(entity) &&
                _damageQuery.TryGetComponent(entity, out var damage) &&
                !_recentlyInjected.HasComponent(entity))
            {
                //ss220 medibot inject in stealth entity fix start
                if (_container.IsEntityInContainer(entity))
                {
                    continue;
                }
                if (stealthQuery.TryGetComponent(entity, out var stealthComponent) && stealthComponent.Enabled)
                {
                    continue;
                }
                //ss220 medibot inject in stealth entity fix end

                //SS220-medibot2.0 begin
                if (modeComp != null)
                {
                    var modeRadius = modeComp.Radii.GetValueOrDefault(modeComp.Mode, 0f);
                    if (modeRadius <= 0f)
                        continue;

                    var ownerPos = _entManager.GetComponent<TransformComponent>(owner).WorldPosition;
                    var targetPos = _entManager.GetComponent<TransformComponent>(entity).WorldPosition;
                    if ((targetPos - ownerPos).Length() > modeRadius)
                        continue;
                }
                //SS220-medibot2.0 end

                // no treating dead bodies
                if (!_medibot.TryGetTreatment(medibot, state.CurrentState, out var treatment))
                    continue;

                // Only go towards a target if the bot can actually help them or if the medibot is emagged
                // note: this and the actual injecting don't check for specific damage types so for example,
                // radiation damage will trigger injection but the tricordrazine won't heal it.
                //ss220-FixMedibot begin
                if (!treatment.IsValid(_damageable.GetPositiveDamage((entity, damage)), isEmagged, _proto))
                    continue;
                //ss220-FixMedibot end

                //Needed to make sure it doesn't sometimes stop right outside it's interaction range
                var pathRange = SharedInteractionSystem.InteractionRange - 1f;
                var path = await _pathfinding.GetPath(owner, entity, pathRange, cancelToken);

                if (path.Result == PathResult.NoPath)
                    continue;

                return (true, new Dictionary<string, object>()
                {
                    {TargetKey, entity},
                    {TargetMoveKey, _entManager.GetComponent<TransformComponent>(entity).Coordinates},
                    {NPCBlackboard.PathfindKey, path},
                });
            }
        }

        return (false, null);
    }
}
