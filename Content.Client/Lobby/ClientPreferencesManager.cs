using System.Linq;
using System.Threading.Tasks;
using Content.Client.Corvax.Sponsors;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.SS220.Preferences;
using Robust.Client;
using Robust.Client.Player;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Lobby
{
    /// <summary>
    ///     Receives <see cref="PlayerPreferences" /> and <see cref="GameSettings" /> from the server during the initial
    ///     connection.
    ///     Stores preferences on the server through <see cref="SelectCharacter" /> and <see cref="UpdateCharacter" />.
    /// </summary>
    public sealed class ClientPreferencesManager : IClientPreferencesManager
    {
        [Dependency] private readonly IClientNetManager _netManager = default!;
        [Dependency] private readonly IBaseClient _baseClient = default!;
        [Dependency] private readonly IPlayerManager _playerManager = default!;
        //SS220-third-floppa-iteration begin
        [Dependency] private readonly IPrototypeManager _prototypes = default!;
        private readonly Dictionary<int, TaskCompletionSource<LocId?>> _sponsorSaves = new();
        //SS220-third-floppa-iteration end

        public event Action? OnServerDataLoaded;

        public GameSettings Settings { get; private set; } = default!;
        public PlayerPreferences Preferences { get; private set; } = default!;

        public void Initialize()
        {
            _netManager.RegisterNetMessage<MsgPreferencesAndSettings>(HandlePreferencesAndSettings);
            _netManager.RegisterNetMessage<MsgUpdateCharacter>();
            _netManager.RegisterNetMessage<MsgSponsorCharacterSaveResult>(OnSponsorSaveResult); //SS220-third-floppa-iteration
            _netManager.RegisterNetMessage<MsgSelectCharacter>();
            _netManager.RegisterNetMessage<MsgDeleteCharacter>();

            _baseClient.RunLevelChanged += BaseClientOnRunLevelChanged;
        }

        private void BaseClientOnRunLevelChanged(object? sender, RunLevelChangedEventArgs e)
        {
            if (e.NewLevel == ClientRunLevel.Initialize)
            {
                Settings = default!;
                Preferences = default!;
                //SS220-third-floppa-iteration begin
                foreach (var save in _sponsorSaves.Values)
                    save.TrySetResult("character-save-failed");
                _sponsorSaves.Clear();
                //SS220-third-floppa-iteration end
            }
        }

        public void SelectCharacter(HumanoidCharacterProfile profile)
        {
            SelectCharacter(Preferences.IndexOfCharacter(profile));
        }

        public void SelectCharacter(int slot)
        {
            Preferences = new PlayerPreferences(Preferences.Characters, slot, Preferences.AdminOOCColor, Preferences.ConstructionFavorites);
            var msg = new MsgSelectCharacter
            {
                SelectedCharacterIndex = slot
            };
            _netManager.ClientSendMessage(msg);
        }

        public async Task<LocId?> UpdateCharacter(HumanoidCharacterProfile profile, int slot) //SS220-third-floppa-iteration
        {
            var collection = IoCManager.Instance!;
            profile.EnsureValid(_playerManager.LocalSession!, collection);
            var msg = new MsgUpdateCharacter
            {
                Profile = profile,
                Slot = slot
            };
            //SS220-third-floppa-iteration begin
            if (_prototypes.Index(profile.Species).RequiresSponsor)
            {
                if (_sponsorSaves.ContainsKey(slot))
                    return "character-save-pending";

                var previous = Preferences.Characters.GetValueOrDefault(slot);
                var save = new TaskCompletionSource<LocId?>();
                _sponsorSaves.Add(slot, save);
                _netManager.ClientSendMessage(msg);

                if (await save.Task is { } error)
                    return error;

                if (!ReferenceEquals(Preferences.Characters.GetValueOrDefault(slot), previous))
                    return "character-save-failed";
            }
            else
            {
                _netManager.ClientSendMessage(msg);
            }

            var characters = new Dictionary<int, HumanoidCharacterProfile>(Preferences.Characters) { [slot] = profile };
            Preferences = new PlayerPreferences(characters, Preferences.SelectedCharacterIndex, Preferences.AdminOOCColor, Preferences.ConstructionFavorites);
            return null;
        }

        private void OnSponsorSaveResult(MsgSponsorCharacterSaveResult result)
        {
            if (_sponsorSaves.Remove(result.Slot, out var save))
                save.TrySetResult(result.Error);
        }
        //SS220-third-floppa-iteration end

        public void CreateCharacter(HumanoidCharacterProfile profile)
        {
            var characters = new Dictionary<int, HumanoidCharacterProfile>(Preferences.Characters);
            var lowest = Enumerable.Range(0, Settings.MaxCharacterSlots)
                .Except(characters.Keys)
                .FirstOrNull();

            if (lowest == null)
            {
                throw new InvalidOperationException("Out of character slots!");
            }

            _ = UpdateCharacter(profile, lowest.Value); //SS220-third-floppa-iteration
        }

        public void DeleteCharacter(HumanoidCharacterProfile profile)
        {
            DeleteCharacter(Preferences.IndexOfCharacter(profile));
        }

        public void DeleteCharacter(int slot)
        {
            var characters = Preferences.Characters.Where(p => p.Key != slot);
            Preferences = new PlayerPreferences(characters, Preferences.SelectedCharacterIndex, Preferences.AdminOOCColor, Preferences.ConstructionFavorites);
            var msg = new MsgDeleteCharacter
            {
                Slot = slot
            };
            _netManager.ClientSendMessage(msg);
        }

        public void UpdateConstructionFavorites(List<ProtoId<ConstructionPrototype>> favorites)
        {
            Preferences = new PlayerPreferences(Preferences.Characters, Preferences.SelectedCharacterIndex, Preferences.AdminOOCColor, favorites);
            var msg = new MsgUpdateConstructionFavorites
            {
                Favorites = favorites
            };
            _netManager.ClientSendMessage(msg);
        }

        private void HandlePreferencesAndSettings(MsgPreferencesAndSettings message)
        {
            Preferences = message.Preferences;
            Settings = message.Settings;

            OnServerDataLoaded?.Invoke();
        }
    }
}
