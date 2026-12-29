using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Emag.Systems;
using Content.Shared.EntityTable;
using Content.Shared.Random.Helpers;
using Content.Shared.Telescience.Events;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.Telescience.Systems;

public abstract partial class SharedAnomalousEffectSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private EntityTableSystem _table = default!;
    [Dependency] private SharedTeleframeSystem _teleframe = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    public override void Initialize()
    {
        base.Initialize();
    }

    /// <summary>
    /// Just before teleportation occurs, determine teleportation severity.
    /// </summary>
    [SubscribeLocalEvent(before: [typeof(SharedTeleframeSystem)])]
    private void OnIncidentBegin(Entity<TeleframeIncidentLiableComponent> ent, ref TeleframeTeleportBeginEvent args)
    {
        if (_timing.ApplyingState)
            return;

        var (severity, threatLevel) = RollSeverity(ent.Owner, _emag.CheckFlag(ent.Owner, EmagType.Interaction) ? ent.Comp.EmagIncidentMultiplier : 0);
        if (severity == null)
            return;

        args.Severity = severity.Value;
        args.Threat = threatLevel;
        Dirty(ent);
    }

    /// <summary>
    /// Translate teleportation severity into an incident, if it's high enough.
    /// </summary>
    /// <param name="ent"></param>
    /// <param name="args"></param>

    [SubscribeLocalEvent]
    private void OnIncidentTeleport(Entity<TeleframeIncidentLiableComponent> ent, ref TeleframeTeleportedAllEvent args)
    {
        if (_timing.ApplyingState || args.Threat == null) //no threat
            return;

        var rand = new RobustRandom(); //generate a new RobustRandom object with its own seed the Client and Server can agree on
        rand.SetSeed(SharedRandomExtensions.HashCodeCombine((int)_timing.CurTick.Value, GetNetEntity(ent.Owner).Id));
        var roll = rand.NextFloat();

        var incidentEnt = EntityUid.Invalid;
        if (roll < ent.Comp.IncidentTarget) //choose whether incident occurs at target or source
        {
            var target = _teleframe.GetTeleportalTarget(args.TeleportInfo);
            if (target != EntityUid.Invalid)
                incidentEnt = GetIncident(ent.Owner, args.Threat.Value, target);
            if (incidentEnt != EntityUid.Invalid)
                DoIncident(ent.Owner, incidentEnt, args.Severity, args.Threat.Value, target);
        }
        else
        {
            var source = _teleframe.GetTeleportalSource(args.TeleportInfo);
            if (source != EntityUid.Invalid)
                incidentEnt = GetIncident(ent.Owner, args.Threat.Value, source);
            if (incidentEnt != EntityUid.Invalid)
                DoIncident(ent.Owner, incidentEnt, args.Severity, args.Threat.Value, source);
        }

    }

    /// <summary>
    /// Some Teleport failiures can also result in incidents, but only at the source
    /// </summary>
    [SubscribeLocalEvent]
    private void OnIncidentFailed(Entity<TeleframeIncidentLiableComponent> ent, ref TeleframeTeleportFailedEvent args)
    {
        if (args.TeleportInfo == null || args.TeleportInfo is not { } teleInfo)
            return;

        var target = _teleframe.GetTeleportalSource(teleInfo); //teleportation failed, blame the teleframe
        if (target == EntityUid.Invalid)
            return;
        var (severity, threatLevel) = RollSeverity(ent.Owner, _emag.CheckFlag(ent.Owner, EmagType.Interaction) ? ent.Comp.EmagIncidentMultiplier : 0);
        if (severity == null || threatLevel == null)
            return;
        var incidentEnt = GetIncident(ent.Owner, threatLevel.Value, target);
        if (incidentEnt != EntityUid.Invalid)
            DoIncident(ent.Owner, incidentEnt, severity.Value, threatLevel.Value, target);
    }

    /// <summary>
    /// Adds the emag flag to the Teleframe, makes the Teleframe more dangerous, cumulative with any other effect that does that.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnIncidentEmagged(Entity<TeleframeIncidentLiableComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction))
            return;

        if (_emag.CheckFlag(ent, EmagType.Interaction))
            return;

        args.Handled = true;
    }

    /// <summary>
    /// Decide incident severity and threat level
    /// If severity does not exceed any threat level, no incident occurs
    /// </summary>
    /// <param name="ent"></param>
    /// <param name="severity"></param>
    /// <returns></returns>
    public (float?, ThreatLevel?) RollSeverity(Entity<AnomalousEffectManagerComponent?> ent, float bonusMultiplier = 0)
    {
        if (!Resolve(ent, ref ent.Comp, true))
            return (null, null);

        var rand = new RobustRandom(); //generate a new RobustRandom object with its own seed the Client and Server can agree on
        rand.SetSeed(SharedRandomExtensions.HashCodeCombine((int)_timing.CurTick.Value, GetNetEntity(ent.Owner).Id));

        var severity = rand.NextFloat() * (ent.Comp.SeverityMultiplier + bonusMultiplier);

        ThreatLevel? threatLevel = null;
        foreach (var threatMin in ent.Comp.SeverityThreatMinimum)
        {
            if (severity > threatMin.Value) // get the highest ThreatLevel our severity score exceeds
                threatLevel = threatMin.Key;
            else
                break;
        }

        return (severity, threatLevel);
    }

    /// <summary>
    /// Spawn teleport incident entity of a particular ThreatLevel and stuff it in a container
    /// </summary>
    /// <param name="ent">The master entity doing the initiating process (a teleframe or fracture)</param>
    /// <param name="incidentThreat">The incident ThreatLevel used for picking a random table</param>
    /// <param name="parent">The parent that has the container for the incident. If null the parent will be the master entity</param>
    private EntityUid GetIncident(Entity<AnomalousEffectManagerComponent?> ent, ThreatLevel incidentThreat, EntityUid? parent = null)
    {
        if (!Resolve(ent, ref ent.Comp, true))
            return EntityUid.Invalid;

        if (!ent.Comp.IncidentTable.TryGetValue(incidentThreat, out var incidentTableProto)) //get the incident table associated with that ThreatLevel
        {
            Log.Error($"{ent} failed to get incident EntityTablePrototype associated with ThreatLevel {incidentThreat} from {ent.Comp.IncidentTable}");
            return EntityUid.Invalid;
        }

        var incident = _table.GetFirstOrNull(_proto.Index(incidentTableProto)); //randomly shuffles and picks the first
        _proto.Resolve(incident, out var _);

        if (incident == null)
            return EntityUid.Invalid;

        _container.EnsureContainer<Container>(parent ?? ent.Owner, ent.Comp.IncidentContainer); //create a container in the teleportal and stuff the incident entity in there.
        var incidentEnt = PredictedSpawnInContainerOrDrop(incident, parent ?? ent.Owner, ent.Comp.IncidentContainer); //These incident entities are intended to pull triple duty as working inside fractures, as arti effects, and here. They can't just delete themselves.
        //as the teleportal is queued for deletion almost immediately after this point, it cleans itself up.
        return incidentEnt;
    }

    /// <summary>
    /// Initiate the Incident
    /// </summary>
    /// <param name="ent">The master entity doing the initiating process (a teleframe or fracture)</param>
    /// <param name="incidentEnt">The incident entity that was spawned previously, now being intiated</param>
    /// <param name="severity">The severity of the incident (logging/event purposes)</param>
    /// <param name="incidentThreat">The threat level of the incident (logging/event purposes)</param>
    /// <param name="parent">The parent that has the container for the incident, either a teleportal or the master entity (logging/event purposes)</param>
    private void DoIncident(Entity<AnomalousEffectManagerComponent?> ent, EntityUid incidentEnt, float severity, ThreatLevel incidentThreat, EntityUid? parent = null)
    {
        if (!Resolve(ent, ref ent.Comp, true))
            return;

        _trigger.Trigger(incidentEnt, key: ent.Comp.TriggerKey); //trigger the incident effect

        var ev = new TeleframeIncidentEvent(MetaData(incidentEnt).EntityPrototype!.ID, parent ?? ent.Owner, severity, incidentThreat);
        RaiseLocalEvent(ent.Owner, ref ev);

        _adminLogger.Add(LogType.Anomaly, GetThreatLevelImpact(incidentThreat), $"{ToPrettyString(ent.Owner)} has spawned a {incidentThreat} anomalous incident ({ToPrettyString(incidentEnt)}) at {Transform(parent ?? ent.Owner).Coordinates}");
    }

    /// <summary>
    /// Get the adminlog impact related to each threat level
    /// </summary>
    /// <exception cref="IndexOutOfRangeException">Unrecognised Threat Level</exception>
    public LogImpact GetThreatLevelImpact(ThreatLevel threat)
    {
        var impact = threat switch
        {
            ThreatLevel.Minor or ThreatLevel.Moderate => LogImpact.Medium,
            ThreatLevel.Major => LogImpact.High,
            ThreatLevel.Malefic => LogImpact.Extreme,
            _ => throw new IndexOutOfRangeException(nameof(threat))
        };

        return impact;
    }
}
