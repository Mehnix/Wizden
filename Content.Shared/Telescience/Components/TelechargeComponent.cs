using Content.Shared.Radio;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Telescience.Components;

/// <summary>
/// finds <see cref="BluespaceDistortionComponent"=> in range
/// if in scanning range, take some of distortion's stored science
/// if suffering an incident, tell distortion and it flickers
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class TelechargeComponent : Component
{
    /// <summary>
    /// Detection range (radius)
    /// </summary>
    [DataField]
    public int Range = 20;

    /// <summary>
    /// Sends a special event to detected targets if the entity this component is attached to suffers a teleport incident
    /// </summary>
    [DataField]
    public bool InformOnIncident = true;
    /// <summary>
    /// Radio channel to announce discovery on
    /// </summary>
    [DataField]
    public ProtoId<RadioChannelPrototype>? AnnouncementChannel;

    /// <summary>
    /// Max range at which the telecharge gains science from a distortion
    /// </summary>
    [DataField]
    public int ScanRange = 4;

    /// <summary>
    /// Time before telecharge cools off. A cooling off telecharge has the TelechargeRechargingComponent, which can be added to the blacklist to prevent other telecharges scanning
    /// </summary>
    [DataField]
    public TimeSpan RechargeDuration = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Amount of stored science
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int Science = 0;

}

[NetSerializable, Serializable]
public enum TelechargeVisuals : byte
{
    ChargeState,
    ContentState
}

[NetSerializable, Serializable]
public enum TelechargeContentState : byte
{
    Empty,
    Full
}

[NetSerializable, Serializable]
public enum TelechargeChargeState : byte
{
    Empty,
    Recharging,
    Charged
}

