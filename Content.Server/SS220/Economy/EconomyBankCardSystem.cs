// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Managers;
using Content.Server.Kitchen.Components;
using Content.Server.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Kitchen;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.SS220.Economy;
using Content.Shared.Stacks;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.SS220.Economy;

public sealed partial class EconomyBankCardSystem : SharedEconomyBankCardSystem
{
    [Dependency] private SharedStackSystem _stackSystem = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedIdCardSystem _idCardSystem = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private PopupSystem _popupSystem = default!;
    [Dependency] private IChatManager _chatManager = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawned);
        SubscribeLocalEvent<EconomyBankCardComponent, BeingMicrowavedEvent>(OnMicrowaved);
    }

    private void OnMicrowaved(Entity<EconomyBankCardComponent> ent, ref BeingMicrowavedEvent args)
    {
        if (!TryComp<MicrowaveComponent>(args.Microwave, out var micro) || micro.Broken)
            return;

        if (!_random.Prob(ent.Comp.MicrowaveResetChance))
            return;

        ent.Comp.AccountId = default;
        Dirty(ent);
    }

    public override void PonderForData(Entity<EconomySalaryReceiverComponent> user)
    {
        string msg;

        if (user.Comp.AccountId == default || user.Comp.AccountPin == default)
            msg = Loc.GetString("economy-ponder-for-data-failed");
        else
            msg = Loc.GetString("economy-ponder-for-data-success", ("accountId", user.Comp.AccountId), ("accountPin", user.Comp.AccountPin));

        if (!TryComp(user, out ActorComponent? actor))
            return;

        _popupSystem.PopupEntity(msg, user, user, PopupType.Medium);
        _chatManager.ChatMessageToOne(ChatChannel.Local, msg, msg, EntityUid.Invalid, false, actor.PlayerSession.Channel);
    }

    private void OnPlayerSpawned(PlayerSpawnCompleteEvent ev)
    {
        if (!_idCardSystem.TryFindIdCard(ev.Mob, out var idCard) || !TryComp<EconomyBankCardComponent>(idCard, out var bankCardComponent))
            return;

        if (ev.JobId is null || !_prototypeManager.Resolve<JobPrototype>(ev.JobId, out var jobPrototype))
            return;

        var startingBalance = 0;

        if (_prototypeManager.Resolve(jobPrototype.EconomySalaryPrototype, out var economySalaryPrototype))
            startingBalance = economySalaryPrototype.Amount;

        if (!TryCreateAccount(out var account, startingBalance: startingBalance))
            return;

        bankCardComponent.AccountId = account.AccountId;

        account.AccountOwnerName = Name(ev.Mob);

        Dirty(idCard, bankCardComponent);

        EnsureComp<EconomySalaryReceiverComponent>(ev.Mob, out var economySalaryReceiverComponent);

        economySalaryReceiverComponent.AccountId = account.AccountId;
        economySalaryReceiverComponent.AccountPin = account.AccountPin;

        TryWithdrawOnSpawn(ev, account.AccountId);
    }
}
