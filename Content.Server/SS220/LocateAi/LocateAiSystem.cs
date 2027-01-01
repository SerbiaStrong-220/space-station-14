using Content.Server.Popups;
using Content.Shared.Interaction.Events;
using Content.Shared.Silicons.StationAi;
using Content.Shared.SS220.LocateAi;

namespace Content.Server.SS220.LocateAi;

public sealed partial class LocateAiSystem : SharedLocateAiSystem
{
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private readonly HashSet<Entity<StationAiCoreComponent>> _nearbyCores = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LocateAiComponent, UseInHandEvent>(OnUseInHand);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<LocateAiComponent, TransformComponent>();
        bool? hasCores = null;
        while (query.MoveNext(out var uid, out var locator, out var xform))
        {
            var detected = false;
            if (locator.IsActive && (hasCores ??= Count<StationAiCoreComponent>() != 0) == true)
            {
                // Preserve the typed lookup's exact range and container semantics without allocating a set per locator.
                try
                {
                    _lookup.GetEntitiesInRange(xform.Coordinates, locator.RangeDetection, _nearbyCores);
                    detected = _nearbyCores.Count != 0;
                }
                finally
                {
                    _nearbyCores.Clear();
                }
            }

            if (locator.LastDetected == detected)
                continue;

            locator.LastDetected = detected;
            RaiseNetworkEvent(new LocateAiEvent(GetNetEntity(uid), detected));
        }
    }

    private void OnUseInHand(Entity<LocateAiComponent> ent, ref UseInHandEvent args)
    {
        ent.Comp.IsActive = !ent.Comp.IsActive;

        var message = Loc.GetString(
            ent.Comp.IsActive ? "multitool-syndie-toggle-on" : "multitool-syndie-toggle-off");

        _popup.PopupEntity(message, args.User, args.User);
    }
}
