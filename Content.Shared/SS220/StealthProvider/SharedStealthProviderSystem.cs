// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Shared.SS220.StealthProvider;

public sealed partial class SharedStealthProviderSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedProvidedStealthSystem _provided = default!;
    [Dependency] private INetManager _net = default!;

    private readonly HashSet<EntityUid> _nearby = [];
    private readonly HashSet<EntityUid> _noLongerProvided = [];
    private readonly HashSet<EntityUid> _checkedRecipients = [];
    private readonly List<(Entity<StealthProviderComponent> Provider, EntityUid Recipient)> _pendingRemovals = [];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StealthProviderComponent, StealthProviderStatusChanged>(OnEnabilityChange);
        SubscribeLocalEvent<StealthProviderComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnEnabilityChange(Entity<StealthProviderComponent> ent, ref StealthProviderStatusChanged args)
    {
        if (_net.IsClient)
            return;

        ent.Comp.Enabled = args.Enabled;
        if (!ent.Comp.Enabled)
            DisableAllProvidedStealth(ent);
    }

    private void OnShutdown(Entity<StealthProviderComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsClient)
            return;

        ent.Comp.Enabled = false;
        DisableAllProvidedStealth(ent);
    }

    private void DisableAllProvidedStealth(Entity<StealthProviderComponent> ent)
    {
        foreach (var recipient in ent.Comp.ProvidedEntities)
            _provided.ProviderRemove(recipient, ent.Owner);

        ent.Comp.ProvidedEntities.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_net.IsClient)
            return;

        _checkedRecipients.Clear();
        _pendingRemovals.Clear();
        var query = AllEntityQuery<StealthProviderComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var transform))
        {
            Entity<StealthProviderComponent> provider = (uid, comp);
            if (!comp.Enabled)
            {
                // Also handle disabling through VV rather than the normal activation event.
                if (comp.ProvidedEntities.Count > 0)
                    DisableAllProvidedStealth(provider);
                continue;
            }

            if (IsPaused(uid))
            {
                // A paused map does not advance stealth; keep its local links. A provider moved
                // to another (paused or nullspace) map must release its old recipients, however.
                foreach (var recipient in comp.ProvidedEntities)
                {
                    if (TerminatingOrDeleted(recipient) || Transform(recipient).MapID != transform.MapID)
                        _pendingRemovals.Add((provider, recipient));
                }
                continue;
            }

            ProvideStealthInRange(provider, transform);
        }

        // Add new sources before releasing old ones so crossing between overlapping providers
        // within one tick cannot destroy and recreate a continuously covered recipient's stealth.
        foreach (var (provider, recipient) in _pendingRemovals)
        {
            if (TryComp<StealthProviderComponent>(provider.Owner, out var comp) &&
                ReferenceEquals(comp, provider.Comp) && comp.ProvidedEntities.Remove(recipient))
            {
                _provided.ProviderRemove(recipient, provider.Owner);
            }
        }

        _checkedRecipients.Clear();
        _pendingRemovals.Clear();
        _nearby.Clear();
        _noLongerProvided.Clear();
    }

    private void ProvideStealthInRange(Entity<StealthProviderComponent> ent, TransformComponent transform)
    {
        _nearby.Clear();
        _noLongerProvided.Clear();
        _noLongerProvided.UnionWith(ent.Comp.ProvidedEntities);

        // Contained entities are ineligible anyway. Retain the explicit container guard for
        // nested parents while avoiding the lookup's recursive expansion of container contents.
        _entityLookup.GetEntitiesInRange(transform.Coordinates, ent.Comp.Range, _nearby, LookupFlags.Uncontained);
        foreach (var recipient in _nearby)
        {
            if (TerminatingOrDeleted(recipient) ||
                (ent.Comp.Whitelist != null && !_whitelist.IsValid(ent.Comp.Whitelist, recipient)) ||
                _container.IsEntityOrParentInContainer(recipient))
            {
                continue;
            }

            _noLongerProvided.Remove(recipient);
            _provided.ProviderAdd(ent, recipient, _checkedRecipients.Add(recipient));
        }

        foreach (var recipient in _noLongerProvided)
            _pendingRemovals.Add((ent, recipient));
    }
}
