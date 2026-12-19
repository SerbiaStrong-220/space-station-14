// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Reflection;
using Content.Client.Lobby;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Players.PlayTimeTracking;
using Content.Server.Preferences.Managers;
using Content.Shared.Players;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.SS220.TTS.Systems;
using Moq;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests.SS220;

[TestFixture]
public sealed class CharacterPreferencesTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true };

    [Test]
    public async Task LatestSaveSurvivesReconnect()
    {
        var session = ServerSession!;
        var uid = session.UserId;
        var db = Server.ResolveDependency<IServerDbManager>();
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        var first = new HumanoidCharacterProfile { Name = "Иван Смирнов", Species = "Human" };
        var latest = first.Clone();
        latest.VoicePreferences[TtsProvider.Silero] = "Glados";
        var role = new RoleLoadout("JobPassenger");
        role.SelectedLoadouts["CommonBackpack"] = [new Loadout { Prototype = "CommonSatchel" }];
        role.SelectedLoadouts["PassengerJumpsuit"] = [new Loadout { Prototype = "RainbowJumpsuit" }];
        latest.SetLoadout(role);

        var playTime = Server.ResolveDependency<PlayTimeTrackingManager>();
        await Server.WaitPost(() =>
        {
            session.ContentData()!.SponsorInfo = new();
            playTime.AddTimeToTracker(session, "JobPassenger", TimeSpan.FromHours(11));
        });

        // Hold the first write while the second save reaches the server.
        var release = new TaskCompletionSource();
        var delayed = new Mock<IServerDbManager>(MockBehavior.Strict);
        delayed.Setup(d => d.SaveCharacterSlotAsync(uid, It.IsAny<HumanoidCharacterProfile>(), 0))
            .Returns(async (NetUserId id, HumanoidCharacterProfile profile, int slot) =>
            {
                if (!profile.Loadouts.ContainsKey("JobPassenger"))
                    await release.Task;

                await db.SaveCharacterSlotAsync(id, profile, slot);
            });

        await Server.WaitAssertion(() =>
        {
            var field = typeof(ServerPreferencesManager).GetField("_db", BindingFlags.Instance | BindingFlags.NonPublic)!;
            field.SetValue(prefs, delayed.Object);
            try
            {
                var oldSave = prefs.SetProfile(uid, 0, first);
                Assert.That(oldSave.IsCompleted, Is.False);
                var newSave = prefs.SetProfile(uid, 0, latest);
                Assert.That(newSave.IsCompleted, Is.False);

                release.SetResult();
                prefs.Shutdown();
                Assert.That(oldSave.IsCompletedSuccessfully, Is.True);
                Assert.That(newSave.IsCompletedSuccessfully, Is.True);
            }
            finally
            {
                field.SetValue(prefs, db);
            }
        });

        await Pair.Disconnect();
        var client = Client.ResolveDependency<IClientPreferencesManager>();
        var timeAtLoad = TimeSpan.Zero;
        await Client.WaitPost(() => client.OnServerDataLoaded += () =>
        {
            var trackers = Client.ResolveDependency<ISharedPlaytimeManager>().GetPlayTimes(Client.Session!);
            trackers.TryGetValue("JobPassenger", out timeAtLoad);
        });
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, session.Name));
        await Pair.RunTicksSync(20);

        var loaded = client.Preferences.SelectedCharacter;
        Assert.Multiple(() =>
        {
            Assert.That(timeAtLoad, Is.GreaterThanOrEqualTo(TimeSpan.FromHours(11)));
            Assert.That(loaded.VoicePreferences[TtsProvider.Silero].Id, Is.EqualTo("Glados"));
            Assert.That(loaded.Loadouts.ContainsKey("JobPassenger"), Is.True);
            if (loaded.Loadouts.TryGetValue("JobPassenger", out var passenger))
            {
                Assert.That(passenger.SelectedLoadouts["CommonBackpack"].Single().Prototype.Id, Is.EqualTo("CommonSatchel"));
                Assert.That(passenger.SelectedLoadouts["PassengerJumpsuit"].Single().Prototype.Id, Is.EqualTo("RainbowJumpsuit"));
            }
        });
    }
}
