using Content.Shared.Hands.EntitySystems;

namespace Content.Shared.Body;

public sealed partial class HandOrganSystem : EntitySystem //SS220-zombie-infection-diagnosis
{
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private BodySystem _body = default!; //SS220-zombie-infection-diagnosis

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HandOrganComponent, OrganGotInsertedEvent>(OnGotInserted);
        SubscribeLocalEvent<HandOrganComponent, OrganGotRemovedEvent>(OnGotRemoved);
        SubscribeLocalEvent<HandOrganComponent, BodyRelayedEvent<RestoreOrganHandsEvent>>(OnRestoreOrganHand); //SS220-zombie-infection-diagnosis
    }

    //SS220-zombie-infection-diagnosis begin
    /// <summary>
    /// Rebuilds the empty hand slots for organs actually present in a body.
    /// </summary>
    public void RestoreOrganHands(EntityUid patient)
    {
        if (!TryComp<BodyComponent>(patient, out var body))
            return;

        var ev = new RestoreOrganHandsEvent();
        _body.RelayEvent((patient, body), ref ev);
    }

    private void OnRestoreOrganHand(Entity<HandOrganComponent> ent, ref BodyRelayedEvent<RestoreOrganHandsEvent> args)
    {
        _hands.AddHand(args.Body.Owner, ent.Comp.HandID, ent.Comp.Data);
    }

    [ByRefEvent]
    private readonly record struct RestoreOrganHandsEvent;
    //SS220-zombie-infection-diagnosis end

    private void OnGotInserted(Entity<HandOrganComponent> ent, ref OrganGotInsertedEvent args)
    {
        _hands.AddHand(args.Target, ent.Comp.HandID, ent.Comp.Data);
    }

    private void OnGotRemoved(Entity<HandOrganComponent> ent, ref OrganGotRemovedEvent args)
    {
        // prevent a recursive double-delete bug
        if (LifeStage(args.Target) >= EntityLifeStage.Terminating)
            return;

        _hands.RemoveHand(args.Target, ent.Comp.HandID);
    }
}
