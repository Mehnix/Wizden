using Content.Shared.Anomaly.Effects;
using Content.Shared.Anomaly.Components;
using Content.Shared.Anomaly.Effects.Components;
using Content.Shared.Eye;
using Robust.Shared.Timing;
using Robust.Server.GameObjects;

namespace Content.Server.Anomaly.Effects;

public sealed partial class VisibilityAnomalySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private VisibilitySystem _visibility = default!;
    public override void Initialize()
    {
        base.Initialize();
    }

    [SubscribeLocalEvent]
    private void OnPulse(Entity<VisibilityAnomalyComponent> ent, ref AnomalyPulseEvent args)
    {
        if (HasComp<AnomalySupercriticalComponent>(ent)) //we're exploding so don't do anything
            return;

        SetVisibility(ent, true);
        ent.Comp.Visible = true;
        if (TryComp(ent, out AnomalyPulsingComponent? anomComp))
            ent.Comp.HideTime = anomComp.EndTime;
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnSupercrit(Entity<VisibilityAnomalyComponent> ent, ref AnomalySeverityChangedEvent args)
    {
        if (args.Severity < 1)
            return;

        SetVisibility(ent, true);
        ent.Comp.Visible = true;
        ent.Comp.HideTime = null;
        Dirty(ent);
    }

    /// <summary>
    /// Set whether or not this anomaly is visible to people or only ghosts.
    /// </summary>
    private void SetVisibility(EntityUid uid, bool visible)
    {
        if (!TryComp(uid, out VisibilityComponent? vis))
            return;

        if (visible)
        {
            _visibility.AddLayer((uid, vis), (int)VisibilityFlags.Normal, false);
            _visibility.RemoveLayer((uid, vis), (int)VisibilityFlags.Ghost, false);
        }
        else
        {
            _visibility.AddLayer((uid, vis), (int)VisibilityFlags.Ghost, false);
            _visibility.RemoveLayer((uid, vis), (int)VisibilityFlags.Normal, false);
        }
        _visibility.RefreshVisibility(uid, vis);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<VisibilityAnomalyComponent>();
        while (query.MoveNext(out var uid, out var anom))
        {
            if (anom.HideTime == null)
                continue;

            if (anom.Visible == true && _timing.CurTime >= anom.HideTime)
            {
                anom.HideTime = null;
                anom.Visible = false;
                SetVisibility(uid, false);
                Dirty(uid, anom);
            }
        }
    }

}

