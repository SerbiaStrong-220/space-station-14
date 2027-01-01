using Robust.Shared.Serialization;

namespace Content.Shared.Preferences
{
    /// <summary>
    /// Information needed for character setup.
    /// </summary>
    [Serializable, NetSerializable]
    public sealed class GameSettings
    {
        private int _maxCharacterSlots;

        //SS220-character-preferences begin
        // Echo this value until the server sends a fresh copy of the preferences.
        public long LoadedRevision;
        //SS220-character-preferences end

        public int MaxCharacterSlots
        {
            get => _maxCharacterSlots;
            set => _maxCharacterSlots = value;
        }
    }
}
