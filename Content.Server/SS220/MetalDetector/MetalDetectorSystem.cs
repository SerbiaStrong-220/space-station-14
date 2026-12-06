// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Systems;
using Content.Server.Electrocution;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.Dataset;
using Content.Shared.Emag.Systems;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Localization;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.SS220.MetalDetector;

/// <summary>
/// Metal detector gate: scans every creature that walks through the frame and reports contraband,
/// or electrocutes clean visitors in secret mode after an EMAG.
/// </summary>
public sealed partial class MetalDetectorSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private FixtureSystem _fixture = default!;

    public override void Initialize()
    {
        base.Initialize();

        InitializeScanning();
        InitializeResponses();
        InitializeVisuals();
    }

    /// <summary>
    /// Starts the alarm feedback cooldown; returns false while the previous one is still running.
    /// The action itself is not gated by this, only its sound, popup and sprite.
    /// </summary>
    private bool TryStartFeedback(Entity<MetalDetectorComponent> ent, TimeSpan now)
    {
        DebugTools.Assert(ent.Comp.FeedbackCooldown >= TimeSpan.Zero);

        if (now < ent.Comp.NextFeedback)
            return false;

        ent.Comp.NextFeedback = now + ent.Comp.FeedbackCooldown;
        return true;
    }

    /// <summary>Sends an IC message from the gate, like any other talking machine.</summary>
    private void Say(Entity<MetalDetectorComponent> ent, string message)
    {
        if (string.IsNullOrEmpty(message))
            return;

        _chat.TrySendInGameICMessage(ent.Owner, message, InGameICChatType.Speak, hideChat: true);
    }

    private void SayClear(Entity<MetalDetectorComponent> ent)
    {
        Say(ent, Loc.GetString(ent.Comp.ClearMessage));
    }

    /// <summary>Picks a random phrase from a localized dataset, optionally formatted with the visitor name.</summary>
    private string RandomPhrase(ProtoId<LocalizedDatasetPrototype> dataset, string? name = null)
    {
        if (string.IsNullOrEmpty(dataset.Id))
            return string.Empty;

        var values = _prototypes.Index(dataset).Values;
        if (values.Count == 0)
            return string.Empty;

        var key = values[_random.Next(values.Count)];
        return name == null
            ? Loc.GetString(key)
            : Loc.GetString(key, ("name", name));
    }
}