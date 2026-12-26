// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Akimbo.Components;
using Content.Shared.SS220.Experience.Skill;

namespace Content.Shared.SS220.Akimbo.Systems;

public sealed partial class AkimboSkillSystem : SkillEntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AkimboSkillComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<AkimboSkillComponent, ComponentRemove>(OnCompRemove);
    }

    private void OnMapInit(Entity<AkimboSkillComponent> ent, ref MapInitEvent args)
    {
        if (!ResolveExperienceEntityFromSkillEntity(ent, out var user))
            return;

        EnsureComp<AkimboOwnerComponent>(user.Value, out var ownerComp);
        ownerComp.Level = ent.Comp.Level;

        var ev = new AkimboSkillAddedEvent(ent.Owner);
        RaiseLocalEvent(user.Value.Owner, ref ev);
    }

    private void OnCompRemove(Entity<AkimboSkillComponent> ent, ref ComponentRemove args)
    {
        if (!ResolveExperienceEntityFromSkillEntity(ent, out var user))
            return;

        RemComp<AkimboOwnerComponent>(user.Value);
    }
}
