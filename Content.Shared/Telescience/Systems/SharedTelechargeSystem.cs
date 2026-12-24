using Content.Shared.Anomaly.Components;
using Content.Shared.Telescience.Components;
using Content.Shared.Telescience.Events;
using Content.Shared.Whitelist;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Content.Shared.Examine;

namespace Content.Shared.Telescience.Systems;

public abstract partial class SharedTelechargeSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityWhitelistSystem _whitelistSystem = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] protected IGameTiming Timing = default!;
    private const LookupFlags RangeFlags = LookupFlags.Approximate | LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Static;

    public override void Initialize()
    {
        base.Initialize();
    }

    /// <summary>
    /// Scan for telecharges in range that are recharging, if any stop.
    /// Scan for telefractures in range.
    /// If none in range say so.
    /// If some in range but not scan range say how far away the closest is
    /// If some in scan range send an event to each of them and say that that has happened.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnTeleported(Entity<TelechargeComponent> ent, ref TeleframeUserTeleportedEvent args)
    {
        if (_lookup.GetEntitiesInRange<TelechargeRechargingComponent>(Transform(ent).Coordinates, ent.Comp.Range, RangeFlags).Count > 0) //if detecting any recharging telecharges, stop now.
            return;

        var rechargeComp = AddComp<TelechargeRechargingComponent>(ent); //recharge to prevent other telecharges also scanning
        rechargeComp.Duration = ent.Comp.RechargeDuration;
        rechargeComp.EndTime = ent.Comp.RechargeDuration + Timing.CurTime;
        Dirty(ent.Owner, rechargeComp);

        var inRange = _lookup.GetEntitiesInRange<TelescienceFractureComponent>(Transform(ent).Coordinates, ent.Comp.Range, RangeFlags);
        if (inRange == null) //if no targets in range, say so. Gotta go out and look for signs.
        {
            var message = Loc.GetString("telecharge-range-none", ("range", ent.Comp.Range));
            SendRadioMessage(ent, message);
            return;
        }

        var inScanRange = _lookup.GetEntitiesInRange<AnomalyComponent>(Transform(ent).Coordinates, ent.Comp.ScanRange, RangeFlags); //pulse anomalies as well as fractures
        var (closeEnt, closeDistance) = GetClosestFracture(inRange, ent); //the user will only know the teleported target destination coords, but distance is calculated from the true, scattered location. Introducing uncertainty.
        if (closeDistance == null || closeDistance > ent.Comp.ScanRange) //if targets in range, but none in scan range, say how far away closest is
        {
            //telecharge-range-detect = [num] distortions detected, closest [distance] metres away, adjust coordinates to bring within [range] metre scanning range.
            var message = Loc.GetString("telecharge-range-detect", ("num", inRange.Count), ("distance", closeDistance!.Value), ("range", ent.Comp.ScanRange));
            SendRadioMessage(ent, message);
            return;
        }
        else //if at least one in range, scan it
        {
            var incidentMult = 0f; //initialise incident mult. Only stays zero if teleframe isn't capable of incidents (admeme only)
            if (TryComp<TeleframeIncidentLiableComponent>(args.Teleframe, out var teleComp)) //if the teleframe that sent the telecharge is incident liable, update incident multiplier
                incidentMult = teleComp.IncidentMultiplier;

            foreach (var target in inScanRange) //for each scanned target
            {
                _physics.TryGetDistance(target, ent, out var distance); //distance between telecharge and target
                var scanEv = new TelechargeScanEvent(ent.Owner, distance, incidentMult);
                RaiseLocalEvent(target, ref scanEv); //send a scan event, they can then send back how much science the telecharge gets.
            }
            //telecharge-range-scan = [num] Distortion reactions detected within [range] metres, closest [distance] metres away. Data collected for retrieval.
            var message = Loc.GetString("telecharge-range-scan", ("num", inScanRange.Count), ("range", ent.Comp.ScanRange), ("distance", closeDistance!.Value)); //send a message
            SendRadioMessage(ent, message);
            Dirty(ent);
        }

    }

    /// <summary>
    /// On a teleport incident send a custom event to whitelisted elements in scanning range so they can do something.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnIncident(Entity<TelechargeComponent> ent, ref TeleframeUserIncidentEvent args)
    {
        if (_lookup.GetEntitiesInRange<TelechargeRechargingComponent>(Transform(ent).Coordinates, ent.Comp.Range, RangeFlags).Count > 0) //if detecting any recharging telecharges, stop now.
            return;

        var inScanRange = _lookup.GetEntitiesInRange<TelescienceFractureComponent>(Transform(ent).Coordinates, ent.Comp.ScanRange, RangeFlags);
        if (inScanRange != null)
        {
            foreach (var target in inScanRange) //for each scanned target
            {
                RaiseLocalEvent(target, ref args); //send an incident event, just a copy of the TeleframeUserIncidentEvent
            }
        }
    }

    /// <summary>
    /// Event sent to the telecharge to give it science
    /// </summary>
    [SubscribeLocalEvent]
    private void OnScience(Entity<TelechargeComponent> ent, ref TelechargeAddScienceEvent args)
    {
        ent.Comp.Science += args.Science;
        Dirty(ent);
        UpdateAppearance(ent);
    }

    /// <summary>
    /// Telecharge will display its science points if it has any
    /// </summary>
    [SubscribeLocalEvent]
    private void OnExamined(Entity<TelechargeComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Science > 0)
        {
            args.PushMarkup(Loc.GetString("telecharge-examine", ("points", ent.Comp.Science)));
        }
    }

    [SubscribeLocalEvent]
    private void OnRechargeStart(Entity<TelechargeRechargingComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<TelechargeComponent>(ent, out var telecomp) && telecomp.Science > 0)
            _appearance.SetData(ent.Owner, TelechargeVisuals.ChargeState, TelechargeChargeState.Recharging);
    }

    [SubscribeLocalEvent]
    private void OnRechargeEnd(Entity<TelechargeRechargingComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<TelechargeComponent>(ent, out var telecomp) && telecomp.Science > 0)
            _appearance.SetData(ent.Owner, TelechargeVisuals.ChargeState, TelechargeChargeState.Charged);
    }

    /// <summary>
    /// find which target is the closest to the telecharge
    /// </summary>
    /// <param name="targets">Hashset of all targets</param>
    /// <param name="source">MapCoordinates of Telecharge</param>
    /// <returns>Closest entity and its MapCoordinates</returns>
    private (EntityUid, double?) GetClosestFracture(HashSet<Entity<TelescienceFractureComponent>> targets, EntityUid telecharge)
    {
        double? closest = null;
        var closestEnt = new EntityUid();
        var distance = 0f;
        foreach (var target in targets)
        {
            if (_physics.TryGetDistance(target, telecharge, out distance) && distance < closest || closest == null)
            {
                closest = distance;
                closestEnt = target;
            }
        }
        return (closestEnt, closest);
    }

    protected void UpdateAppearance(Entity<TelechargeComponent> ent)
    {
        TelechargeContentState content;
        if (ent.Comp.Science > 0)
            content = TelechargeContentState.Full;
        else
        {
            content = TelechargeContentState.Empty;
            _appearance.SetData(ent.Owner, TelechargeVisuals.ChargeState, TelechargeChargeState.Empty);
        }

        _appearance.SetData(ent.Owner, TelechargeVisuals.ContentState, content); //Dirties itself
    }

    // See server-side
    protected virtual string GetVagueLocation(MapCoordinates coords)
    {
        return "[Unknown]";
    }

    // See server-side
    protected virtual void SendRadioMessage(Entity<TelechargeComponent> ent, string message)
    {
    }


}
