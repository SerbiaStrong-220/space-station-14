// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Systems;
using Content.Server.Speech;
using Content.Server.Speech.Components;
using Content.Server.Speech.EntitySystems;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Humanoid;
using Content.Shared.Mindshield.Components;
using Content.Shared.Speech;
using Content.Shared.SS220.VoiceOfGod;
using Content.Shared.StatusEffectNew;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Server.SS220.VoiceOfGod;

public sealed partial class VoiceOfGodSystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private void InitializeSpeech()
    {
        SubscribeLocalEvent<VoiceOfGodActionComponent, VoiceOfGodSpeakMessage>(OnSpeak);
        SubscribeLocalEvent<VoiceOfGodSpeechComponent, BeforeAccentGetEvent>(OnBeforeAccent);
        SubscribeLocalEvent<VoiceOfGodSpeechComponent, TransformSpeechEvent>(OnTransformSpeech,
            after: [typeof(AccentSystem)]);
        SubscribeLocalEvent<VoiceOfGodSpeechComponent, AccentGetEvent>(OnAccent,
            after: [typeof(StutteringSystem), typeof(SlurredSystem), typeof(StatusEffectsSystem)]);
        SubscribeLocalEvent<VoiceOfGodSpeechComponent, EntitySpokeEvent>(OnSpoken);
    }

    private void OnSpeak(Entity<VoiceOfGodActionComponent> ent, ref VoiceOfGodSpeakMessage args)
    {
        var source = args.Actor;
        if (string.IsNullOrWhiteSpace(args.Text) || args.Text.Length > VoiceOfGodSpeakMessage.MaxLength ||
            !_ui.IsUiOpen((ent.Owner, null), VoiceOfGodUiKey.Key, source) || !CanInvoke(ent, source) ||
            !TryComp<ActorComponent>(source, out var actor) || HasComp<VoiceOfGodSpeechComponent>(source))
            return;

        var speech = AddComp<VoiceOfGodSpeechComponent>(source);
        try
        {
            _chat.TrySendInGameICMessage(source, args.Text.Trim(), InGameICChatType.Speak,
                ChatTransmitRange.Normal, player: actor.PlayerSession, checkRadioPrefix: false);
        }
        finally
        {
            if (!TerminatingOrDeleted(source))
                RemComp<VoiceOfGodSpeechComponent>(source);
        }

        if (!speech.Spoken || TerminatingOrDeleted(source) || TerminatingOrDeleted(ent.Owner))
            return;

        _actions.SetCooldown(ent.Owner, ent.Comp.Cooldown);
        _ui.CloseUi((ent.Owner, null), VoiceOfGodUiKey.Key);
        _audio.PlayPvs(ent.Comp.Sound, source, ent.Comp.Sound.Params.WithMaxDistance(ent.Comp.Range));

        if (speech.Impaired || HasComp<MumbleAccentComponent>(source) || !TryParseCommand(ent.Comp, speech.Phrase, out var command))
        {
            _popup.PopupEntity(Loc.GetString("voice-of-god-unrecognized"), source, source);
            _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(source)} failed to invoke Voice of God");
            return;
        }

        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(source)} invoked Voice of God: {command}");
        Invoke(source, ent.Comp.Range, command);
    }

    private void OnBeforeAccent(Entity<VoiceOfGodSpeechComponent> ent, ref BeforeAccentGetEvent args)
    {
        AppendPhrase(ent.Comp, args.Message);
    }

    private void OnTransformSpeech(Entity<VoiceOfGodSpeechComponent> ent, ref TransformSpeechEvent args)
    {
        // A voice mask can suppress accent processing without preventing speech.
        if (args.Cancelled)
            AppendPhrase(ent.Comp, args.Message);
    }

    private static void AppendPhrase(VoiceOfGodSpeechComponent speech, string message)
    {
        if (speech.Phrase.Length != 0)
            speech.Phrase += " ";

        speech.Phrase += message;
    }

    private void OnAccent(Entity<VoiceOfGodSpeechComponent> ent, ref AccentGetEvent args)
    {
        ent.Comp.Impaired |= args.SpeechImpaired;
    }

    private void OnSpoken(Entity<VoiceOfGodSpeechComponent> ent, ref EntitySpokeEvent args)
    {
        if (args.Source == ent.Owner && !args.IsRadio && args.ObfuscatedMessage == null)
            ent.Comp.Spoken = true;
    }

    private static bool TryParseCommand(VoiceOfGodActionComponent action, string text, out VoiceOfGodCommand command)
    {
        var phrase = text.Trim().TrimEnd('!', '?', '.', '…').TrimEnd().ToLowerInvariant().Replace('ё', 'е');
        return action.Commands.TryGetValue(phrase, out command);
    }

    private void Invoke(EntityUid source, float range, VoiceOfGodCommand command)
    {
        var position = _transform.GetMapCoordinates(source);
        foreach (var target in _lookup.GetEntitiesInRange<HumanoidProfileComponent>(position, range))
        {
            if (target.Owner == source || TerminatingOrDeleted(target.Owner) || EntityManager.IsQueuedForDeletion(target.Owner) ||
                (!_mobState.IsAlive(target.Owner) && !_mobState.IsCritical(target.Owner)) ||
                HasComp<MindShieldComponent>(target) || !position.InRange(_transform.GetMapCoordinates(target.Owner), range))
                continue;

            var attempt = new ListenAttemptEvent(source);
            RaiseLocalEvent(target.Owner, attempt);
            if (!attempt.Cancelled)
                ApplyCommand(source, target.Owner, command);
        }
    }
}
