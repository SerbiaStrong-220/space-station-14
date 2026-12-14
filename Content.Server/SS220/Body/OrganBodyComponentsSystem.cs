// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Body;
using Content.Shared.SS220.Body;

namespace Content.Server.SS220.Body;

public sealed partial class OrganBodyComponentsSystem : EntitySystem
{
    [Dependency] private IComponentFactory _componentFactory = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<OrganBodyComponentsComponent, OrganGotInsertedEvent>(OnInserted);
        SubscribeLocalEvent<OrganBodyComponentsComponent, OrganGotRemovedEvent>(OnRemoved);
    }

    private void OnInserted(Entity<OrganBodyComponentsComponent> ent, ref OrganGotInsertedEvent args)
    {
        ent.Comp.AddedComponents.Clear();
        foreach (var name in ent.Comp.Components.Keys)
        {
            if (!HasComp(args.Target, _componentFactory.GetRegistration(name).Type))
                ent.Comp.AddedComponents.Add(name);
        }

        EntityManager.AddComponents(args.Target, ent.Comp.Components, removeExisting: false);
    }

    private void OnRemoved(Entity<OrganBodyComponentsComponent> ent, ref OrganGotRemovedEvent args)
    {
        if (TerminatingOrDeleted(args.Target))
            return;

        foreach (var name in ent.Comp.AddedComponents)
        {
            RemComp(args.Target, _componentFactory.GetRegistration(name).Type);
        }

        ent.Comp.AddedComponents.Clear();
    }
}
