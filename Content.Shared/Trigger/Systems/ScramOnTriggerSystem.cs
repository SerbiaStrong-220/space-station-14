using Content.Shared.SS220.Teleport.Systems; //SS220-bluespace-tomato
using Content.Shared.Trigger.Components.Effects;
using Robust.Shared.Audio.Systems;

namespace Content.Shared.Trigger.Systems;

//SS220-bluespace-tomato begin
public sealed partial class ScramOnTriggerSystem : XOnTriggerSystem<ScramOnTriggerComponent>
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTeleportSystem _teleport = default!;

    protected override void OnTrigger(Entity<ScramOnTriggerComponent> ent, EntityUid target, ref TriggerEvent args)
    {
        _audio.PlayPredicted(ent.Comp.TeleportSound, ent, args.User);

        if (_teleport.TryScram(target, ent.Comp.TeleportRadius))
            args.Handled = true;
    }
}
//SS220-bluespace-tomato end
