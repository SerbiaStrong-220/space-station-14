using Content.Server.Chat.Systems;
using Content.Shared.Actions.Events;
using Content.Shared.Chat;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.Speech.Muting;
using Content.Shared.SS220.Actions;

namespace Content.Server.Speech.EntitySystems;

/// <summary>
/// As soon as the chat refactor moves to Shared
/// the logic here can move to the shared <see cref="SharedSpeakOnActionSystem"/>
/// </summary>
public sealed class SpeakOnActionSystem : SharedSpeakOnActionSystem
{
    [Dependency] private readonly ChatSystem _chat = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpeakOnActionComponent, ActionPerformedEvent>(OnActionPerformed);
        SubscribeLocalEvent<ActionTimelineSpeechEvent>(OnTimelineSpeech); //SS220-actions-refactor
    }

    //SS220-actions-refactor begin
    private void OnTimelineSpeech(ActionTimelineSpeechEvent ev)
    {
        if (!TryComp<SpeechComponent>(ev.Performer, out var speech) || !speech.Enabled || HasComp<MutedComponent>(ev.Performer))
        {
            return;
        }

        _chat.TrySendInGameICMessage(ev.Performer, Loc.GetString(ev.Speech), InGameICChatType.Speak, false, bypassEnglishFilter: true);
    }
    //SS220-actions-refactor end

    private void OnActionPerformed(Entity<SpeakOnActionComponent> ent, ref ActionPerformedEvent args)
    {
        var user = args.Performer;

        // If we can't speak, we can't speak
        if (!HasComp<SpeechComponent>(user) || HasComp<MutedComponent>(user))
            return;

        if (string.IsNullOrWhiteSpace(ent.Comp.Sentence))
            return;

        _chat.TrySendInGameICMessage(user, Loc.GetString(ent.Comp.Sentence), InGameICChatType.Speak, false, bypassEnglishFilter: true); // SS220 FIX wizard spell speak
    }
}
