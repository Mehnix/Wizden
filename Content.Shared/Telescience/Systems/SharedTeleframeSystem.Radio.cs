using Content.Shared.Telescience.Components;
using Content.Shared.Telescience.Events;

namespace Content.Shared.Telescience.Systems;

public abstract partial class SharedTeleframeSystem : EntitySystem
{
    protected virtual void InitializeRadio()
    {
        base.Initialize();
    }

    /// <summary>
    /// Sends message for teleport failiures, reason provided beforehand.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnRadioTeleportFailed(Entity<TeleframeConsoleRadioComponent> ent, ref TeleframeToConsoleRelayEvent<TeleframeTeleportFailedEvent> args)
    {
        SendRadioMessage(ent, args.Args.Reason);
    }

    /// <summary>
    /// Inform players that a teleport incident occurred
    /// </summary>
    /// <param name="ent"></param>
    /// <param name="args"></param>
    [SubscribeLocalEvent]
    private void OnIncident(Entity<TeleframeConsoleRadioComponent> ent, ref TeleframeToConsoleRelayEvent<TeleframeIncidentEvent> args)
    {
        if (_proto.Resolve(args.Args.Incident, out var proto) == false)
            return;

        var reasonWrapped = Loc.GetString("teleport-incident", ("reason", Loc.GetString(proto.Name)), ("threat", args.Args.Threat));
        SendRadioMessage(ent, reasonWrapped, speakRadio: false); //radio spam
    }

    // See server-side
    protected virtual void SendRadioMessage(Entity<TeleframeConsoleRadioComponent> ent, string message, bool speakIc = true, bool speakRadio = true)
    {
    }
}
