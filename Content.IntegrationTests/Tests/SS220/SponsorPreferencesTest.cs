// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using Content.Client.Lobby;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Server.SS220.Discord;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.TTS.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests.SS220;

[TestFixture]
public sealed class SponsorPreferencesTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true };

    // Do not rely on the current balance of real voices (their requirements may change).
    private const string SponsorVoice = "SponsorPreferencesTestVoice";

    [TestPrototypes]
    private const string TestVoice = """
        - type: ttsVoice
          id: SponsorPreferencesTestVoice
          name: Test sponsor voice
          speaker: dude
          provider: Silero
          editorHidden: true
          requirement: !type:TtsAllRequirement
            requirements:
            - !type:TtsSexRequirement
              sexes: [ Male ]
            - !type:TtsSponsorRequirement
              sponsorTier: Shlopa
        """;

    private sealed class SponsorApi(Func<bool> inGame) : HttpMessageHandler
    {
        public TaskCompletionSource<string> Result = new();
        public bool Requested;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var json = "{\"tiers\":[]}";

            // The queue checks priority before player data starts loading.
            if (request.RequestUri!.AbsolutePath.EndsWith("/sponsors"))
                json = "null";
            else if (inGame())
            {
                Requested = true;
                json = await Result.Task.WaitAsync(token);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
        }
    }

    [Test]
    public async Task SponsorSelectionsSurviveReconnectAndUnavailableStatus()
    {
        var uid = ServerSession!.UserId;
        var db = Server.ResolveDependency<IServerDbManager>();
        var api = new SponsorApi(() => Server.PlayerMan.Sessions.Any(s => s.Status == SessionStatus.InGame));
        var profile = new HumanoidCharacterProfile { Name = "Иван Смирнов", Species = "Human" };
        profile.VoicePreferences[TtsProvider.Silero] = SponsorVoice;
        var role = new RoleLoadout("JobPassenger");
        role.SelectedLoadouts["CommonBackpack"] = [new Loadout { Prototype = "CommonSatchel" }];
        role.SelectedLoadouts["Survival"] = [new Loadout { Prototype = "EmergencyOxygenSponsor" }];
        profile.SetLoadout(role);
        Assert.That(await db.SaveCharacterSlotAsync(uid, profile, 0, 0), Is.True);

        await Server.WaitPost(() =>
        {
            var discord = Server.ResolveDependency<DiscordPlayerManager>();
            var field = typeof(DiscordPlayerManager).GetField("_httpClient", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ((HttpClient)field.GetValue(discord)!).Dispose();
            field.SetValue(discord, new HttpClient(api));
            Server.CfgMan.SetCVar(CCVars220.DiscordLinkApiUrl, "https://mock.invalid");
        });

        const string subscriber = "{\"tiers\":[\"Shlopa\"]}";
        await Reconnect(api, subscriber, true);
        await RenameCharacter("Пётр Смирнов");
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        CheckSelections(prefs.GetPreferences(uid).SelectedCharacter, true);

        // A failed lookup must clear stale privileges but keep the choices on disk.
        foreach (var response in new[] { "null", "{}", "{\"tiers\":null}" })
        {
            await Reconnect(api, response, false);
            Assert.That(ServerSession!.ContentData()!.SponsorInfo, Is.Null);
            await RenameCharacter("Павел Смирнов");
            await Reconnect(api, subscriber, true);
            Assert.That(prefs.GetPreferences(uid).SelectedCharacter.Name, Is.EqualTo("Павел Смирнов"));
        }

        // An explicitly empty tier list is authoritative.
        await Reconnect(api, "{\"tiers\":[]}", false);
        await RenameCharacter("Иван Смирнов");
        var stored = await db.GetPlayerPreferencesAsync(uid, default);
        var saved = stored.Profiles.Single(p => p.Slot == 0);
        Assert.That(saved.TtsVoicePreferences.Single(p => p.ProviderName == "Silero").VoiceId, Is.EqualTo(SharedTtsSystem.DefaultVoicePreferences[TtsProvider.Silero].Id));
        Assert.That(saved.Loadouts.Single(l => l.RoleName == "JobPassenger").Groups
            .Single(g => g.GroupName == "Survival").Loadouts.Single().LoadoutName, Is.EqualTo("EmergencyOxygen"));
    }

    private async Task Reconnect(SponsorApi api, string response, bool subscribed)
    {
        var session = ServerSession!;
        var userDb = Server.ResolveDependency<UserDbDataManager>();
        await Pair.Disconnect();
        api.Result = new();
        api.Requested = false;
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, session.Name));
        await Pair.RunTicksSync(20);
        Assert.That(api.Requested, Is.True);
        Assert.That(ServerSession!.UserId, Is.EqualTo(session.UserId));
        Assert.That(userDb.IsLoadComplete(ServerSession!), Is.False);
        await Server.WaitPost(() => api.Result.SetResult(response));
        await Pair.RunTicksSync(20);
        Assert.That(userDb.IsLoadComplete(ServerSession!), Is.True);

        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        CheckSelections(prefs.GetPreferences(session.UserId).SelectedCharacter, subscribed);
        CheckSelections(Client.ResolveDependency<IClientPreferencesManager>().Preferences.SelectedCharacter, subscribed);
    }

    private async Task RenameCharacter(string name)
    {
        await Client.WaitPost(() =>
        {
            var prefs = Client.ResolveDependency<IClientPreferencesManager>();
            prefs.UpdateCharacter(prefs.Preferences.SelectedCharacter.WithName(name), 0);
        });
        await Pair.RunTicksSync(5);
    }

    private static void CheckSelections(HumanoidCharacterProfile profile, bool subscribed)
    {
        var groups = profile.Loadouts["JobPassenger"].SelectedLoadouts;
        Assert.That(profile.VoicePreferences[TtsProvider.Silero].Id, Is.EqualTo(subscribed ? SponsorVoice : SharedTtsSystem.DefaultVoicePreferences[TtsProvider.Silero].Id));
        Assert.That(groups["Survival"].Single().Prototype.Id, Is.EqualTo(subscribed ? "EmergencyOxygenSponsor" : "EmergencyOxygen"));
        Assert.That(groups["CommonBackpack"].Single().Prototype.Id, Is.EqualTo("CommonSatchel"));
    }
}
