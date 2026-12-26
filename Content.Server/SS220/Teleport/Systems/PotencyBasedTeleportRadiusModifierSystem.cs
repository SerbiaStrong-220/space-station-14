// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Server.SS220.Teleport.Components;
using Content.Shared.SS220.Teleport;

namespace Content.Server.SS220.Teleport.Systems;

/// <summary>
/// Contributes a radius multiplier based on produce potency.
/// </summary>
public sealed partial class PotencyBasedTeleportRadiusModifierSystem : EntitySystem
{
    [Dependency] private BotanySystem _botany = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PotencyBasedTeleportRadiusModifierComponent, RefreshTeleportRadiusModifiersEvent>(OnRefreshTeleportRadiusModifiers);
    }

    private void OnRefreshTeleportRadiusModifiers(Entity<PotencyBasedTeleportRadiusModifierComponent> ent, ref RefreshTeleportRadiusModifiersEvent args)
    {
        if (!TryComp<ProduceComponent>(ent, out var produce))
            return;

        if (!_botany.TryGetSeed(produce, out var seed))
            return;

        if (!float.IsFinite(seed.Potency))
            return;

        var comp = ent.Comp;
        var fraction = Math.Clamp((seed.Potency - comp.MinPotency) / (comp.MaxPotency - comp.MinPotency), 0f, 1f);
        args.ModifyRadius(1f + (comp.MaxMultiplier - 1f) * fraction);
    }
}
