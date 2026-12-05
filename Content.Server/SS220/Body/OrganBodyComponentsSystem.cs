// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Body;
using Content.Shared.SS220.Body;

namespace Content.Server.SS220.Body;

public sealed partial class OrganBodyComponentsSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<OrganBodyComponentsComponent, OrganGotInsertedEvent>(OnInserted);
        SubscribeLocalEvent<OrganBodyComponentsComponent, OrganGotRemovedEvent>(OnRemoved);
    }

    private void OnInserted(Entity<OrganBodyComponentsComponent> ent, ref OrganGotInsertedEvent args)
    {
        EntityManager.AddComponents(args.Target, ent.Comp.Components, removeExisting: false);
    }

    private void OnRemoved(Entity<OrganBodyComponentsComponent> ent, ref OrganGotRemovedEvent args)
    {
        if (TerminatingOrDeleted(args.Target))
            return;

        EntityManager.RemoveComponents(args.Target, ent.Comp.Components);
    }
}
