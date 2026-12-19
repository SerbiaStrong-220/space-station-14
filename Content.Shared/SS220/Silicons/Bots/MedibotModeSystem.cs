// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Access.Systems;
using Content.Shared.Emag.Components;
using Content.Shared.Popups;
using Content.Shared.Silicons.Bots;
using Content.Shared.Verbs;

namespace Content.Shared.SS220.Silicons.Bots;

public sealed class SharedMedibotModeSystem : EntitySystem
{
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly AccessReaderSystem _accessReader = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MedibotModeComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnGetVerbs(EntityUid uid, MedibotModeComponent comp, GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        if (!HasComp<MedibotComponent>(uid))
            return;

        if (HasComp<EmaggedComponent>(uid))
            return;

        if (!_accessReader.IsAllowed(args.User, uid))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("medibot-mode-verb-no-access"),
                Category = VerbCategory.Adjust,
                Disabled = true,
                Priority = 100,
            });
            return;
        }

        foreach (var mode in Enum.GetValues<MedibotMode>())
        {
            var modeLocalized = Loc.GetString($"medibot-mode-{mode.ToString().ToLowerInvariant()}");
            var verb = new Verb
            {
                Text = Loc.GetString("medibot-mode-verb", ("mode", modeLocalized)),
                Category = VerbCategory.Adjust,
                Act = () => SetMode(uid, comp, mode, args.User),
                Disabled = comp.Mode == mode,
                Priority = mode switch
                {
                    MedibotMode.Large => 100,
                    MedibotMode.Medium => 80,
                    MedibotMode.Small => 60,
                    MedibotMode.Off => 40,
                    _ => 0,
                },
            };

            args.Verbs.Add(verb);
        }
    }

    public void SetMode(EntityUid uid, MedibotModeComponent comp, MedibotMode newMode, EntityUid? user = null)
    {
        if (comp.Mode == newMode)
            return;

        comp.Mode = newMode;
        Dirty(uid, comp);

        var ev = new MedibotModeChangedEvent(uid, comp);
        RaiseLocalEvent(uid, ev);

        var modeLocalized = Loc.GetString($"medibot-mode-{newMode.ToString().ToLowerInvariant()}");
        _popup.PopupPredicted(Loc.GetString("medibot-mode-changed", ("mode", modeLocalized)), uid, user ?? uid);
    }

    public float GetRadius(Entity<MedibotModeComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return 0f;

        return ent.Comp.Radii.GetValueOrDefault(ent.Comp.Mode, 0f);
    }
}

public sealed class MedibotModeChangedEvent : EntityEventArgs
{
    public EntityUid Uid { get; }
    public MedibotModeComponent Component { get; }

    public MedibotModeChangedEvent(EntityUid uid, MedibotModeComponent component)
    {
        Uid = uid;
        Component = component;
    }
}
