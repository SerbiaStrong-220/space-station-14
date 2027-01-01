// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Stealth.Components;
using Robust.Shared.Network;

namespace Content.Shared.SS220.StealthProvider;

public sealed partial class SharedProvidedStealthSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        if (_net.IsClient)
            return;

        SubscribeLocalEvent<ProvidedStealthComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<StealthComponent, ComponentShutdown>(OnStealthShutdown);
        SubscribeLocalEvent<StealthOnMoveComponent, ComponentShutdown>(OnMovementStealthShutdown);
    }

    /// <summary>Registers a source and ensures its target has the required stealth components.</summary>
    internal void ProviderAdd(Entity<StealthProviderComponent> provider, EntityUid recipient)
    {
        EnsureComp<ProvidedStealthComponent>(recipient, out var provided);
        provided.StealthProviders.Add(provider.Owner);
        provider.Comp.ProvidedEntities.Add(recipient);

        if (!provided.EffectsNeedRefresh)
            return;

        // The visibility components themselves are networked. Only the server creates and owns them.
        // EnsureComp reports false when it added a component, including replacement of a stopped one.
        if (!EnsureComp<StealthComponent>(recipient, out var stealth))
            provided.OwnedStealth = stealth;
        if (!EnsureComp<StealthOnMoveComponent>(recipient, out var movement))
            provided.OwnedMovementStealth = movement;

        provided.EffectsNeedRefresh = false;
    }

    private void OnStealthShutdown(Entity<StealthComponent> ent, ref ComponentShutdown args)
    {
        MarkEffectsForRefresh(ent.Owner);
    }

    private void OnMovementStealthShutdown(Entity<StealthOnMoveComponent> ent, ref ComponentShutdown args)
    {
        MarkEffectsForRefresh(ent.Owner);
    }

    private void MarkEffectsForRefresh(EntityUid recipient)
    {
        if (_net.IsClient || !TryComp<ProvidedStealthComponent>(recipient, out var provided))
            return;

        if (provided.LifeStage >= ComponentLifeStage.Stopping)
            return;

        provided.EffectsNeedRefresh = true;
    }

    /// <summary>Removes one source without affecting another source or preexisting stealth.</summary>
    internal void ProviderRemove(EntityUid recipient, EntityUid provider)
    {
        // The entity shutdown path owns removal of terminating recipients, including self-providers.
        if (TerminatingOrDeleted(recipient) || !TryComp<ProvidedStealthComponent>(recipient, out var provided) ||
            !provided.StealthProviders.Remove(provider) || provided.StealthProviders.Count != 0)
        {
            return;
        }

        RemComp(recipient, provided);
    }

    private void OnShutdown(Entity<ProvidedStealthComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsClient)
            return;

        // A recipient can disappear or lose its marker independently of its providers.
        foreach (var provider in ent.Comp.StealthProviders)
        {
            if (TryComp<StealthProviderComponent>(provider, out var comp))
                comp.ProvidedEntities.Remove(ent.Owner);
        }
        ent.Comp.StealthProviders.Clear();

        // When the entity is terminating the ECS removes all of its components anyway.
        if (TerminatingOrDeleted(ent.Owner))
            return;

        // Defer removal as before, but never remove an independently owned or replaced component.
        if (ent.Comp.OwnedMovementStealth is { } movement &&
            TryComp<StealthOnMoveComponent>(ent.Owner, out var currentMovement) && ReferenceEquals(movement, currentMovement))
        {
            RemCompDeferred(ent.Owner, movement);
        }
        if (ent.Comp.OwnedStealth is { } stealth &&
            TryComp<StealthComponent>(ent.Owner, out var currentStealth) && ReferenceEquals(stealth, currentStealth))
        {
            RemCompDeferred(ent.Owner, stealth);
        }
    }
}
