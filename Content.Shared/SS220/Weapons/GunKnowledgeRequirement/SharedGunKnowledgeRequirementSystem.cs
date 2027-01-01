// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Experience.Systems.Experience;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared.SS220.Weapons.GunKnowledgeRequirement;

public sealed partial class SharedGunKnowledgeRequirementSystem : EntitySystem
{
    [Dependency] private ExperienceSystem _experience = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GunKnowledgeRequirementComponent, ShotAttemptedEvent>(OnShotAttempted);
    }

    /// <summary>
    /// Checks whether the user has any required knowledge.
    /// An empty set or no component allows everyone.
    /// Also used by weapon-specific configuration interfaces.
    /// </summary>
    public bool CanUse(Entity<GunKnowledgeRequirementComponent?> weapon, EntityUid user)
    {
        if (!Resolve(weapon.Owner, ref weapon.Comp, false) || weapon.Comp.RequiredKnowledges.Count == 0)
            return true;

        foreach (var knowledge in weapon.Comp.RequiredKnowledges)
        {
            if (_experience.HaveKnowledge(user, knowledge))
                return true;
        }

        return false;
    }

    private void OnShotAttempted(Entity<GunKnowledgeRequirementComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled || CanUse((ent.Owner, ent.Comp), args.User))
            return;

        args.Cancel();

        var denied = new GunKnowledgeUseDeniedEvent(args.User, args.Used.Comp.UseKey);
        RaiseLocalEvent(ent, ref denied);
    }
}
