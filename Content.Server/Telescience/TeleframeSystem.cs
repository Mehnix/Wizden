using Content.Shared.Administration.Logs;
using Content.Shared.ChargeRecharge.Components;
using Content.Shared.Database;
using Content.Shared.Random.Helpers;
using Content.Shared.Telescience;
using Content.Shared.Telescience.Systems;
using Content.Shared.Telescience.Components;
using Content.Shared.Telescience.Events;
using Content.Shared.Physics;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;

namespace Content.Server.Telescience;

public sealed partial class TeleframeSystem : SharedTeleframeSystem
{
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    public override void Initialize()
    {
        base.Initialize();
    }

    /// <summary>
    /// The spawning of the teleportals
    /// Predictively spawn teleportals, if a target entity is known, spawn next to that
    /// </summary>
    /// <param name="ent">Teleframe Entity</param>
    /// <param name="args">Initiate event containing Activation message, containing coordinates, teleportation mode (send/receive), and optionally a targetable entity</param>
    /// <returns>true if succeeeding, false if failing</returns>
    [SubscribeLocalEvent]
    private void OnInitiate(Entity<TeleframeComponent> ent, ref TeleframeInitiateEvent args)
    {
        if (ent.Comp.ActiveTeleportInfo != null || ent.Comp.ReadyToTeleport != true || HasComp<ChargingComponent>(ent) || HasComp<RechargingComponent>(ent)) //nuh uh
            return;

        var sourceEffect = ent.Comp.TeleportModeEffects.GetValueOrDefault(args.Msg.Mode); //Get the effect associated with the teleportation mode at the source of teleportation (EG: Send -> From)
        var targetEffect = ent.Comp.TeleportModeEffects.GetValueOrDefault(args.Msg.Mode.GetOpposite()); //Get the other effect for the target

        var sourcePortal = EntityUid.Invalid;
        var targetPortal = EntityUid.Invalid;

        sourcePortal = SpawnNextToOrDrop(sourceEffect, ent.Owner); //put source teleportal at teleportation source (The Teleframe)
        if (GetEntity(args.Msg.TargetEnt) != EntityUid.Invalid) //if there's a known entity associated with the target, use that instead of just coordinates
            targetPortal = SpawnNextToOrDrop(targetEffect, GetEntity(args.Msg.TargetEnt));
        else
            targetPortal = Spawn(targetEffect, args.Msg.Coords); //put target teleportal on target Coords.

        if (ent.Comp.TeleportBeginEffect != null) //create start effects at teleportals
        {
            foreach (var effect in ent.Comp.TeleportBeginEffect)
            {
                SpawnNextToOrDrop(effect, sourcePortal); //flash start effect
                SpawnNextToOrDrop(effect, targetPortal);
            }
        }

        ent.Comp.ActiveTeleportInfo = args.Msg.Mode switch //store teleportal info into the teleframe for safe keeping
        {
            TeleframeActivationMode.Send => new TeleframeActiveTeleportInfo(args.Msg.Mode, GetNetEntity(targetPortal), GetNetEntity(sourcePortal), args.Msg.User),
            TeleframeActivationMode.Receive => new TeleframeActiveTeleportInfo(args.Msg.Mode, GetNetEntity(sourcePortal), GetNetEntity(targetPortal), args.Msg.User),
            _ => throw new NotImplementedException()
        };

        var sourceComp = EnsureComp<TeleframeTeleportalComponent>(sourcePortal); //make sure teleportal component is here to track interactions made with them
        sourceComp.Teleframe = ent.Owner;
        var targetComp = EnsureComp<TeleframeTeleportalComponent>(targetPortal);
        targetComp.Teleframe = ent.Owner;

        _adminLogger.Add(LogType.Teleport, LogImpact.Medium, $"{ToPrettyString(GetEntity(args.Msg.User))} initiated {ToPrettyString(ent.Owner)} from {ToPrettyString(targetPortal)} ({Xform.ToMapCoordinates(Transform(sourcePortal).Coordinates)}) targeting {ToPrettyString(targetPortal)} ({Xform.ToMapCoordinates(Transform(targetPortal).Coordinates)})");

        StartCharge(ent, args.Msg.User);
    }

    /// <summary>
    /// Function that handles actual teleportation:
    /// Get all entities in range, for each entity
    /// If it doesn't have physics, skip
    /// If it's anchored, skip
    /// If it's on blacklist, skip
    /// otherwise, teleport to target location, then scatter slightly
    /// also adminlog
    /// </summary>
    /// <param name="ent">TeleframeComponent Entity</param>
    [SubscribeLocalEvent]
    private void OnTeleport(Entity<TeleframeComponent> ent, ref TeleframeTeleportBeginEvent args)
    {
        var tpFrom = GetEntity(args.TeleportInfo.From);
        var tpTo = GetEntity(args.TeleportInfo.To);

        var rand = new RobustRandom(); //generate a new RobustRandom object with its own seed the Client and Server can agree on
        rand.SetSeed(SharedRandomExtensions.HashCodeCombine((int)Timing.CurTick.Value, GetNetEntity(ent).Id));

        var entities = _lookup.GetEntitiesInRange(tpFrom, ent.Comp.TeleportRadius, RangeFlags); //get everything in teleport radius range that isn't in a container
        //getting from inside a container would result in teleporting organs outside of the body, or machine parts outside of machines, this is not good.

        List<EntityUid> teleporting = new(entities.Count);
        foreach (var tp in entities) //for each entity in list of detected entities
        {
            var tpEnt = Transform(tp); //get transform

            if (tpEnt.Anchored) //if it's anchored, skip it. We don't want to be teleporting the Teleframe itself. Or the station's walls.
                continue;

            if (_whitelist.IsWhitelistPass(ent.Comp.Blacklist, tp)) //if it's on the blacklist, skip it. Don't teleport things like the singularity.
                continue;

            var tpAttemptEv = new TeleframeAttemptUserTeleportEvent(ent.Owner, args.TeleportInfo, args.Severity, args.Threat); //raise teleport event on teleported entity so it knows it was just teleported
            RaiseLocalEvent(tp, ref tpAttemptEv);

            if (tpAttemptEv.Cancelled) //if the user cancels their own teleportation through some other method
                continue;

            var scatterpos = new EntityCoordinates(tpTo, //make coords at target, scattered by X and Y values +/- scatter range.
            2 * rand.NextFloat() * ent.Comp.TeleportScatterRange - ent.Comp.TeleportScatterRange,
            2 * rand.NextFloat() * ent.Comp.TeleportScatterRange - ent.Comp.TeleportScatterRange);

            Xform.SetCoordinates(tp, scatterpos); //set final position after scatter
            Xform.AttachToGridOrMap(tp, tpEnt); //in case we swap grids

            teleporting.Add(tp); //add entity to list of teleported entities

            var tpEv = new TeleframeUserTeleportedEvent(ent.Owner, args.TeleportInfo, args.Severity, args.Threat); //raise teleport event on teleported entity so it knows it was just teleported
            RaiseLocalEvent(tp, ref tpEv);
        }

        var frameFinishEv = new TeleframeTeleportedAllEvent(teleporting, args.TeleportInfo, args.Severity, args.Threat); //Raised on the teleframe just after everything is teleported
        RaiseLocalEvent(ent.Owner, ref frameFinishEv);

        if (ent.Comp.TeleportFinishEffect != null)
        {
            foreach (var effect in ent.Comp.TeleportFinishEffect)
            {
                SpawnNextToOrDrop(effect, tpTo); //finish effects
                SpawnNextToOrDrop(effect, tpFrom);
            }
        }

        //clean up
        _adminLogger.Add(LogType.Teleport, LogImpact.Medium, $"{ToPrettyString(ent.Owner)} has teleported {teleporting.Count} entities to {ToPrettyString(tpTo)} ({Xform.ToMapCoordinates(Transform(tpTo).Coordinates)}) to {ToPrettyString(tpFrom)} ({Xform.ToMapCoordinates(Transform(tpFrom).Coordinates)}).");
        TeleportCleanup(ent);
    }

    // these checks require information the client potentially doesn't know.
    /// <summary>
    /// Prevent teleportation if receive teleportal is not on a grid or inside a wall, send teleportal is allowed to be off grid so you can teleport from empty space but not to.
    /// </summary>
    /// <param name="teleportal">teleportal entity</param>
    /// <returns></returns>
    public override (bool, string?) CheckTeleportal(EntityUid teleportal, bool allowCollision = false, bool allowGridless = false)
    {
        if (!Exists(teleportal) || Transform(teleportal).MapID == MapId.Nullspace) //does this entity exist and is not in nullspace
            return (false, "teleport-fail-nolink");

        if (!HasComp<TeleframeTeleportalComponent>(teleportal)) //does the teleportal have its tracking component
            return (false, "teleport-fail-nolink");

        if (Xform.GetGrid(teleportal) == null && allowGridless == false) //prevent portals off grids unless permitted
            return (false, "teleport-fail-nogrid");

        if (_physics.GetEntitiesIntersectingBody(teleportal, (int)CollisionGroup.Impassable).Count > 0 && allowCollision == false) //prevent collision with impassible objects unless permitted
            return (false, "teleport-fail-collision");

        return (true, null);
    }

    /// <summary>
    /// Check teleframe has done its book-keeping and that it knows where it wants to go.
    /// Then check teleportals to see if they're valid.
    /// </summary>
    /// <param name="ent">The teleframe</param>
    /// <returns>validity , fail reason if there is one</returns>
    public override (bool, string?) CheckTeleportation(Entity<TeleframeComponent> ent)
    {
        if (ent.Comp.ActiveTeleportInfo == null || ent.Comp.ActiveTeleportInfo is not { } teleInfo || !Exists(GetEntity(teleInfo.From)) || !Exists(GetEntity(teleInfo.To))) //is active teleport info null, is the teleport info empty, do either teleport entity not exist
            return (false, "teleport-fail-nolink");
        //check From teleportal
        var (teleportSuccess, failReason) = CheckTeleportal(GetEntity(teleInfo.From), ent.Comp.AllowCollision, ent.Comp.AllowGridless ?? true);
        if (teleportSuccess == false)
            return (teleportSuccess, failReason);
        //check To teleportal
        (teleportSuccess, failReason) = CheckTeleportal(GetEntity(teleInfo.To), ent.Comp.AllowCollision, ent.Comp.AllowGridless ?? false);
        if (teleportSuccess == false)
            return (teleportSuccess, failReason);

        return (true, null);
    }
}
