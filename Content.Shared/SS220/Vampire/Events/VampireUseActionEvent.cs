// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Actions;

namespace Content.Shared.SS220.Vampire.Events;

public sealed partial class VampireUseActionEvent : InstantActionEvent
{
    [DataField(required: true)]
    public VampireAbility Ability;
}
