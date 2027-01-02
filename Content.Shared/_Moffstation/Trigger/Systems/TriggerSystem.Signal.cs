using Content.Shared._Moffstation.Trigger.Effects;
using Content.Shared.DeviceLinking.Events;

namespace Content.Shared.Trigger.Systems;

public sealed partial class TriggerSystem
{
    [SubscribeLocalEvent]
    private void OnTrigger(Entity<SinkOnTriggerComponent> ent, ref TriggerEvent args)
    {
        if (args.Key != null && !ent.Comp.KeysIn.Contains(args.Key))
            return;

        var ev = new SignalReceivedEvent(ent.Comp.Port, args.User);
        RaiseLocalEvent(ent, ref ev);
        args.Handled = true;
    }
}
