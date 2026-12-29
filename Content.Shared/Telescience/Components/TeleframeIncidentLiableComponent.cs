using Robust.Shared.GameStates;

namespace Content.Shared.Telescience;

/// <summary>
/// Links a Teleframe to the <see cref="AnomalousEffectManagerComponent"/> to allow it to spawn Anomalous Effects as Teleport Incidents
/// These incident entities are stored in containers on a randomly chosen teleportal, and deleted when it is.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class TeleframeIncidentLiableComponent : Component
{
    /// <summary>
    /// Effect of an emag on Teleframe Incident Multiplier. Additive.
    /// </summary>
    [DataField]
    public float EmagIncidentMultiplier = 1f;

    /// <summary>
    /// Chance an incident will occur at the teleport target, inverse of this is chance of occurring at the source (the teleframe).
    /// </summary>
    [DataField]
    public float IncidentTarget = 0.5f;
}
