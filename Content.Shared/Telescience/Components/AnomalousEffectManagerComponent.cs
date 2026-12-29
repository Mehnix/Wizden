using Content.Shared.EntityTable;
using Content.Shared.Telescience.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Prototypes;

namespace Content.Shared.Telescience;

/// <summary>
/// Holds the data for determining anomalous effect spawning.
/// Does not permit those effects to spawn itself, requiring some other system to hook into its systems.
/// Base System: <see cref="SharedAnomalousEffectSystem"/>
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class AnomalousEffectManagerComponent : Component
{
    /// <summary>
    /// Severity Multiplier of Anomalous incidents. High Severity increases the likelyhood of very significant events.
    /// </summary>
    [DataField]
    public float SeverityMultiplier = 1f;

    /// <summary>
    /// Minimum Severity level required for an incident of Minor, Moderate, Major, or Malefic occuring.
    /// The final severity score must exceed this number to result in an incident at this threat level.
    /// </summary>
    [DataField]
    public Dictionary<ThreatLevel, float> SeverityThreatMinimum = new()
    {
        [ThreatLevel.Minor] = 0.5f,
        [ThreatLevel.Moderate] = 1.25f,
        [ThreatLevel.Major] = 2.5f,
        [ThreatLevel.Malefic] = 4f,
    };

    /// <summary>
    /// The entitytable to pull from for each Threat Level of Incident.
    /// </summary>
    [DataField]
    public Dictionary<ThreatLevel, ProtoId<EntityTablePrototype>> IncidentTable = new()
    {
        [ThreatLevel.Minor] = "AnomalousEffectMinorTable",
        [ThreatLevel.Moderate] = "AnomalousEffectMinorTable",
        [ThreatLevel.Major] = "AnomalousEffectMinorTable",
        [ThreatLevel.Malefic] = "AnomalousEffectMinorTable",
    };

    /// <summary>
    /// Name of the container created to store a teleport incident entity.
    /// This container is ensured in the process of creating an incident on whatever entity is determined to hold the effect entity.
    /// Which doesn't have to be the one this component is attached to.
    /// </summary>
    [DataField]
    public string IncidentContainer = "incident";

    /// <summary>
    /// Name of the trigger key used to trigger the teleport incident entity.
    /// "anomEffect" is assumed in all the default Anomalous Effect Entities.
    /// </summary>
    [DataField]
    public string TriggerKey = "anomEffect";
}

[Serializable, NetSerializable, Flags]
public enum ThreatLevel : byte //this is basically the diagetic version of LogImpact
{
    Minor, // [0-1] (in)convenience, amusement, at worst minor harm
    Moderate, // [1-2] notable benefit/danger, likely harm but unlikely to kill you
    Major, // [2-3] significant benefit/danger, may kill you and those around you, but gives a chance to get away.
    Malefic // [3+] station-level event, probably comes with a station alert. Mass casualties likely.
}

