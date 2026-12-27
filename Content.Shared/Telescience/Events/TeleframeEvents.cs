using Content.Shared.Telescience.Components;
using Content.Shared.Telescience.Ui;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Shared.Telescience.Events;

[ByRefEvent]
public readonly record struct TeleframeConsoleToFrameRelayEvent<T>(Entity<TeleframeConsoleComponent> Console, T Args);

[ByRefEvent]
public readonly record struct TeleframeToConsoleRelayEvent<T>(Entity<TeleframeComponent> Frame, T Args);

/// <summary>
/// Event raised on the teleframe and console when teleportation fails
/// </summary>
[ByRefEvent]
public readonly record struct TeleframeTeleportFailedEvent(string Reason, TeleframeActiveTeleportInfo? TeleportInfo);

/// <summary>
/// Event containing the BUI message from the console for delivery to the teleframe
/// Can't just re-send the TeleframeActivateMessage as this will result in an infinite loop if console and frame are the same entity
/// </summary>
[ByRefEvent]
public readonly record struct TeleframeInitiateEvent(TeleframeActivateMessage Msg);

///<summary>
/// Event raised on the teleframe, console, and any upgrade modules when teleportation charging is successfully initiated
/// </summary>
[ByRefEvent]
public readonly record struct TeleframeInitiatedEvent(EntityUid Teleframe, TeleframeActiveTeleportInfo TeleportInfo);

/// <summary>
/// Event raised on the teleframe and any upgrade modules just before it begins teleporting
/// If incidents are possible, threat level will be updated
/// </summary>
[ByRefEvent]
public record struct TeleframeTeleportBeginEvent(EntityUid Teleframe, TeleframeActiveTeleportInfo TeleportInfo, float Severity, ThreatLevel? Threat);

/// <summary>
/// Event raised on an entity that has been teleported by a teleframe
/// </summary>
[ByRefEvent]
public record struct TeleframeAttemptUserTeleportEvent(EntityUid Teleframe, TeleframeActiveTeleportInfo TeleportInfo, float Severity, ThreatLevel? Threat, bool Cancelled = false);

/// <summary>
/// Event raised on an entity that has been teleported by a teleframe
/// </summary>
[ByRefEvent]
public readonly record struct TeleframeUserTeleportedEvent(EntityUid Teleframe, TeleframeActiveTeleportInfo TeleportInfo, float Severity, ThreatLevel? Threat);

/// <summary>
/// Event raised on the teleframe just before it teleports everything it can
/// </summary>
[ByRefEvent]
public readonly record struct TeleframeTeleportedAllEvent(List<EntityUid> Teleported, TeleframeActiveTeleportInfo TeleportInfo, float Severity, ThreatLevel? Threat);

/// <summary>
/// Event raised on the teleframe and console when experiencing a teleport incident
/// </summary>
[ByRefEvent]
public readonly record struct TeleframeIncidentEvent(EntProtoId Incident, EntityUid Teleportal, float Severity, ThreatLevel Threat);

/// <summary>
/// Event raised on the teleframe and upgrades when it has finished recharging and may be used again
/// </summary>
[ByRefEvent]
public readonly record struct TeleframeReadyEvent(EntityUid Teleframe, NetEntity? User);
