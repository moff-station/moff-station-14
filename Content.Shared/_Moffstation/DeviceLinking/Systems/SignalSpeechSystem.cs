using System.Linq;
using Content.Shared._Moffstation.DeviceLinking.Components;
using Content.Shared.Chat;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.DeviceLinking.Systems;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Content.Shared.Verbs;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._Moffstation.DeviceLinking.Systems;

public sealed partial class SignalSpeechSystem : EntitySystem
{
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DeviceLinkSystem _links = default!;
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<SignalSpeechComponent> ent, ref ComponentStartup ev)
    {
        foreach (var port in _links.GetSinkPorts(ent.Owner))
        {
            if (port == ent.Comp.RandomPort)
                continue;

            if (!ent.Comp.Lines.ContainsKey(port))
                ent.Comp.Lines.Add(port, string.Empty);
        }
    }

    [SubscribeLocalEvent]
    private void OnTrigger(Entity<SignalSpeechComponent> ent, ref SignalReceivedEvent ev)
    {
        if (ent.Comp.Lines.TryGetValue(ev.Port, out var line))
        {
            _chat.TrySendInGameICMessage(ent,
                line,
                InGameICChatType.Speak,
                ChatTransmitRange.Normal,
                true);
        }
        else if (ev.Port == ent.Comp.RandomPort && ent.Comp.Lines.Count > 0)
        {
            var rand = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent.Owner));
            line = rand.Pick(ent.Comp.Lines.Values);

            _chat.TrySendInGameICMessage(ent,
                line,
                InGameICChatType.Speak,
                ChatTransmitRange.Normal,
                true);
        }
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<SignalSpeechComponent> ent, ref GetVerbsEvent<AlternativeVerb> ev)
    {
        if (!ev.CanAccess || !ev.CanComplexInteract)
            return;

        if (TryComp<RecordingSignalSpeechComponent>(ent, out var recording))
        {
            ev.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("moff-voice-emitter-stop"),
                Act = () => StopRecording((ent.Owner, recording), Loc.GetString("moff-voice-emitter-stop-recording")),
                Priority = 0,
            });
        }
        else
        {
            var category = new VerbCategory(Loc.GetString("moff-voice-emitter-record"), null);
            foreach (var (i, port) in ent.Comp.Lines.Keys.Index())
            {
                ev.Verbs.Add(new AlternativeVerb
                {
                    Text = Loc.GetString("moff-voice-emitter-record-line", ("index", i+1)),
                    Act = () => StartRecording(ent, port),
                    Priority = -i,
                    Category = category,
                });
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnListen(Entity<RecordingSignalSpeechComponent> ent, ref ListenEvent ev)
    {
        if (ev.Source == ent.Owner || !TryComp<SignalSpeechComponent>(ent, out var comp))
            return;

        var line = ev.Message.Trim();

        var popupId = Loc.GetString("moff-voice-emitter-recorded");
        if (line.Length >= ent.Comp.MinLength && line.Length <= ent.Comp.MaxLength)
            comp.Lines[ent.Comp.RecordingPort] = line;
        else if (line.Length < ent.Comp.MinLength)
            popupId = Loc.GetString("moff-voice-emitter-failed-record-failed-too-short");
        else if (line.Length > ent.Comp.MaxLength)
            popupId = Loc.GetString("moff-voice-emitter-record-failed-too-long");

        StopRecording(ent, popupId);
    }

    private void StartRecording(Entity<SignalSpeechComponent> ent, ProtoId<SinkPortPrototype> port)
    {
        _popup.PopupEntity(Loc.GetString("moff-voice-emitter-start-recording"), ent);
        Dirty(ent);

        var comp1 = EnsureComp<ActiveListenerComponent>(ent);
        comp1.Range = ent.Comp.RecordingRange;

        var comp2 = EnsureComp<RecordingSignalSpeechComponent>(ent);
        comp2.RecordingPort = port;
        comp2.MaxLength = ent.Comp.MaxLength;
        comp2.MinLength = ent.Comp.MinLength;
    }

    private void StopRecording(Entity<RecordingSignalSpeechComponent> ent, string popupId)
    {
        _popup.PopupEntity(popupId, ent);
        Dirty(ent);
        RemCompDeferred<RecordingSignalSpeechComponent>(ent);
        RemCompDeferred<ActiveListenerComponent>(ent);
    }
}
