// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Network;

namespace Content.Shared.SS220.StaminaDamageConversion;

public sealed partial class StaminaDamageConversionSystem : EntitySystem
{
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StaminaDamageConversionComponent, DamageChangedEvent>(OnDamageDealt, after: [typeof(MobThresholdSystem)]);
    }

    private void OnDamageDealt(Entity<StaminaDamageConversionComponent> ent, ref DamageChangedEvent args)
    {
        // Damage state replication can also raise DamageChangedEvent on clients.
        if (_net.IsClient || ent.Comp.Converting || TerminatingOrDeleted(ent) || args.DamageDelta == null || !args.DamageIncreased || _mobState.IsDead(ent))
            return;

        var staminaDamage = 0f;
        foreach (var (key, value) in args.DamageDelta.DamageDict)
        {
            if (value <= 0 || !ent.Comp.ConversionDict.TryGetValue(key, out var coefficient) || coefficient <= 0f)
                continue;

            // Melee weapons retain their own Blunt coefficient; all other damage uses the
            // recipient's conversion table. Only the actual post-resistance delta is converted.
            if (key.Id == "Blunt" && args.MeleeBluntStaminaDamageFactor is { } meleeFactor)
                staminaDamage += Math.Max(0f, (value * meleeFactor).Float());
            else
                staminaDamage += value.Float() * coefficient;
        }

        if (staminaDamage <= 0f)
            return;

        ent.Comp.Converting = true;
        try
        {
            // Physical resistances are already included in DamageDelta. Direct stamina damage
            // still uses StaminaResistance, but converted damage must not use it a second time.
            _stamina.TakeStaminaDamage(ent, staminaDamage, source: args.Origin, visual: false, ignoreResist: true);
        }
        finally
        {
            ent.Comp.Converting = false;
        }
    }
}
