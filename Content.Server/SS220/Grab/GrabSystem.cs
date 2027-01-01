using Content.Shared.SS220.Grab;

namespace Content.Server.SS220.Grab;

public sealed partial class GrabSystem : SharedGrabSystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GrabberComponent, ComponentStartup>(OnGrabberStartup);
    }

    private void OnGrabberStartup(Entity<GrabberComponent> grabber, ref ComponentStartup args)
    {
        if (grabber.Comp.Grabbing != null)
            SetGrabCorrectionActive(grabber, true);
    }

    protected override void SetGrabCorrectionActive(EntityUid grabber, bool active)
    {
        if (TerminatingOrDeleted(grabber))
            return;

        if (active)
            EnsureComp<ActiveGrabberComponent>(grabber);
        else
            RemComp<ActiveGrabberComponent>(grabber);
    }

    public override void Update(float frameTime)
    {
        // don't predict this until you know how to stop networking overriding predicted results
        // it may work with small steps but in the case of grabs the gap between old and new position
        // is highly noticable and looks laggy

        if (Count<ActiveGrabberComponent>() == 0)
            return;

        // The first component drives the query; only grabbers with a pending correction are visited.
        var query = EntityQueryEnumerator<ActiveGrabberComponent, GrabberComponent>();
        while (query.MoveNext(out var uid, out _, out var grabber))
        {
            if (grabber.Grabbing is not { } grabbableUid || TerminatingOrDeleted(grabbableUid) ||
                !_grabbableQuery.TryComp(grabbableUid, out var grabbableComp) || grabbableComp.GrabbedBy != uid)
            {
                BreakGrabFromGrabber((uid, grabber));
                continue;
            }

            PlaceGrabbable((uid, grabber), (grabbableUid, grabbableComp));
        }
    }
}
