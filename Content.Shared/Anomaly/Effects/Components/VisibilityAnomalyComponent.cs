using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.Anomaly.Effects.Components;

/// <summary>
/// An anomaly that only visible to ghosts unless it is pulsing or going supercritical
/// </summary>

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class VisibilityAnomalyComponent : Component
{
    /// <summary>
    /// Whether the anomaly is visible.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Visible = false;

    /// <summary>
    /// Time until visibility wears off
    /// </summary>
    [DataField("endTime", customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    [AutoPausedField]
    public TimeSpan? HideTime;

    /// <summary>
    /// Whether the anomaly becomes visible on pulsing
    /// </summary>
    [DataField]
    public bool VisiblePulse = false;
}
