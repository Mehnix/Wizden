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
using Content.Shared.Database;

namespace Content.Shared.Telescience.Systems;

public abstract partial class SharedTeleframeIncidentSystem : EntitySystem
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

        var (severity, threatLevel) = RollSeverity(ent);
        args.Severity = severity;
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

        if (roll < ent.Comp.IncidentTarget) //choose whether incident occurs at target or source
        {
            var target = _teleframe.GetTeleportalTarget(args.TeleportInfo);
            if (target != EntityUid.Invalid)
                DoIncident(ent, target, args.Severity, args.Threat.Value);
        }
        else
        {
            var source = _teleframe.GetTeleportalSource(args.TeleportInfo);
            if (source != EntityUid.Invalid)
                DoIncident(ent, source, args.Severity, args.Threat.Value);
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
        if (target != EntityUid.Invalid)
        {
            var (severity, threatLevel) = RollSeverity(ent);
            if (threatLevel == null)
                return;
            DoIncident(ent, target, severity, threatLevel.Value);
        }
    }

    /// <summary>
    /// Spawn teleport incident entity
    /// </summary>
    private bool DoIncident(Entity<TeleframeIncidentLiableComponent> ent, EntityUid teleportal, float severity, ThreatLevel incidentThreat)
    {
        if (!ent.Comp.IncidentTable.TryGetValue(incidentThreat, out var incidentTableProto)) //get the incident table associated with that ThreatLevel
        {
            Log.Error($"{ToPrettyString(ent)} tried to create incident at {ToPrettyString(teleportal)} but did not contain incident EntityTable associated with ThreatLevel {incidentThreat}");
            return false;
        }

        var incident = _table.GetFirstOrNull(_proto.Index(incidentTableProto)); //randomly shuffles and picks the first
        _proto.Resolve(incident, out var incidentProto);

        if (incidentProto == null || incident == null)
            return false;

        _container.EnsureContainer<Container>(teleportal, ent.Comp.IncidentContainer); //create a container in the teleportal and stuff the incident entity in there.
        var incidentEnt = PredictedSpawnInContainerOrDrop(incident, teleportal, ent.Comp.IncidentContainer); //These incident entities are intended to pull triple duty as working inside fractures, as arti effects, and here. They can't just delete themselves.
        //as the teleportal is queued for deletion almost immediately after this point, it cleans itself up.

        _trigger.Trigger(incidentEnt, key: ent.Comp.TriggerKey); //trigger the incident effect

        var ev = new TeleframeIncidentEvent(incident.Value, teleportal, severity, incidentThreat);
        RaiseLocalEvent(ent.Owner, ref ev);

        _adminLogger.Add(LogType.Anomaly, GetThreatLevelImpact(incidentThreat), $"{ToPrettyString(ent.Owner)} has spawned a {incidentThreat} teleport incident ({ToPrettyString(incidentEnt)}) at {Transform(teleportal).Coordinates}");

        return true;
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
    public (float, ThreatLevel?) RollSeverity(Entity<TeleframeIncidentLiableComponent> ent)
    {
        var rand = new RobustRandom(); //generate a new RobustRandom object with its own seed the Client and Server can agree on
        rand.SetSeed(SharedRandomExtensions.HashCodeCombine((int)_timing.CurTick.Value, GetNetEntity(ent.Owner).Id));

        var multiplier = _emag.CheckFlag(ent.Owner, EmagType.Interaction) ? ent.Comp.EmagIncidentMultiplier + ent.Comp.IncidentMultiplier : ent.Comp.IncidentMultiplier;

        var severity = rand.NextFloat() * multiplier;

        ThreatLevel? threatLevel = null;
        foreach (var incidentSeverity in ent.Comp.IncidentSeverityMinimum)
        {
            if (severity > incidentSeverity.Value) // get the highest ThreatLevel our severity score exceeds
                threatLevel = incidentSeverity.Key;
            else
                break;
        }

        return (severity, threatLevel);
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
