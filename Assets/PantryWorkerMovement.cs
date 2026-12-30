using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const float TrayTransferDuration = 0.36f;
    private const float FirstDepartureDelay = 0.09f;
    private const float RobotJumpDuration = 0.45f;
    private const float RobotShotInterval = 0.4f;
    private const float ProjectileDuration = 0.18f;
    private const float RobotExitDuration = 0.9f;
    private const float AircraftExitClearance = 64f;
    private const float FlightMinX = 44f;
    private const float FlightMaxX = 356f;

    private sealed class WorkerTrip
    {
        public readonly int Bay;
        public readonly int Color;
        public readonly BlockRule Rule;
        public readonly int Design;
        public bool HasFired;
        public bool TakeoffSoundPlayed;
        public readonly Vector2 Tray;
        public readonly Vector2 QueueOrigin;
        public float TransferStart;
        public float TransferEnd;
        public readonly Vector2[] FlightPath;
        public readonly float[] FlightLegEnds;
        public Vector2 ShotOrigin;
        public Vector2 ExitOrigin;
        public Vector2 ExitHeading;
        public float ShotAt;
        public float ExitStart;
        public int Target = Empty;
        public bool ArmorShot;
        public bool PiercingShot;
        public Vector2 TargetPoint;
        public bool Exiting;
        public float Start;
        public float Ready;
        public float NextShot;
        public float Hit;
        public float ExitEnd;

        public WorkerTrip(int bay, int color, BlockRule rule, int design, Vector2? queueOrigin, Vector2 tray,
            Vector2[] flightPath, float flightSpeed, float now, float scale)
        {
            Bay = bay;
            Color = color;
            Rule = rule;
            Design = design;
            var ability = AircraftDesigns[design].Ability;
            Tray = tray;
            QueueOrigin = queueOrigin ?? tray;
            TransferStart = now;
            var transferDuration = ability == AircraftAbility.QuickTransfer ? TrayTransferDuration * .70f : TrayTransferDuration;
            TransferEnd = now + (queueOrigin.HasValue ? transferDuration * scale : 0f);
            FlightPath = flightPath;
            FlightLegEnds = new float[flightPath.Length + 1];
            for (var leg = 0; leg < flightPath.Length; leg++)
            {
                var next = (leg + 1) % flightPath.Length;
                var travel = Vector2.Distance(flightPath[leg], flightPath[next]) / flightSpeed;
                FlightLegEnds[leg + 1] = FlightLegEnds[leg] + Mathf.Max(0.46f, travel);
            }
            Start = TransferEnd + (ability == AircraftAbility.QuickStart ? 0f : FirstDepartureDelay * scale);
            Ready = Start + RobotJumpDuration * (ability == AircraftAbility.FastTakeoff ? .75f : 1f) * scale;
            NextShot = Ready;
        }
    }

    private readonly System.Random flightRandom = new System.Random();
    private readonly List<WorkerTrip> workerTrips = new List<WorkerTrip>();
    private readonly bool[] noReachableTarget = new bool[BayCount + 1 + ReviveBays];
    private int[] routeParent;
    private int[] routeDistance;
    private int[] routeFlood;
    private int[] routeApproach;
    private int RouteWidth => Size + 2;
    private float MovementTimeScale => 1f / GameplaySpeed;

    private void PlaceWorkerBlock(AntBlock block) => LaunchPendingAircraft(block, null);

    private void LaunchPendingAircraft(AntBlock block, Vector2? queueOrigin)
    {
        var bay = FindOpenBay();
        queue[bay] = block;
        noReachableTarget[bay] = false;
        var startOnLeft = flightRandom.Next(2) == 0;
        var sideX = startOnLeft ? FlightMinX : FlightMaxX;
        var otherX = startOnLeft ? FlightMaxX : FlightMinX;
        var flightPath = new[]
        {
            new Vector2(FlightBetween(MapArea.center.x - 58f, MapArea.center.x + 58f),
                FlightBetween(MapArea.yMax - 47f, MapArea.yMax - 20f)),
            new Vector2(sideX, FlightBetween(MapArea.center.y + 28f, MapArea.yMax - 35f)),
            new Vector2(FlightBetween(Mathf.Min(sideX, MapArea.center.x), Mathf.Max(sideX, MapArea.center.x)),
                FlightBetween(MapArea.yMin + 19f, MapArea.yMin + 55f)),
            new Vector2(FlightBetween(MapArea.center.x - 60f, MapArea.center.x + 60f),
                FlightBetween(MapArea.center.y - 58f, MapArea.center.y + 5f)),
            new Vector2(otherX, FlightBetween(MapArea.yMin + 30f, MapArea.center.y)),
            new Vector2(FlightBetween(Mathf.Min(otherX, MapArea.center.x), Mathf.Max(otherX, MapArea.center.x)),
                FlightBetween(MapArea.center.y + 42f, MapArea.yMax - 25f))
        };
        var design = aircraftByColor[block.Color];
        var flightSpeed = AircraftDesigns[design].FlightSpeed + FlightBetween(-9f, 9f);
        workerTrips.Add(new WorkerTrip(bay, block.Color, block.Rule, design, queueOrigin, WorkerStart(bay),
            flightPath, flightSpeed, Time.unscaledTime, MovementTimeScale));
    }

    private float FlightBetween(float min, float max) => Mathf.Lerp(min, max, (float)flightRandom.NextDouble());

    private Vector2 WorkerFlightDirection(WorkerTrip trip, float now) =>
        WorkerFlightPosition(trip, now + .08f) - WorkerFlightPosition(trip, now - .08f);

    private static float WorkerHeading(Vector2 direction) => direction.sqrMagnitude > .0001f
        ? Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg : 0f;

    private Vector2 WorkerFlightPosition(WorkerTrip trip, float now)
    {
        if (now < trip.TransferEnd)
        {
            var transfer = Mathf.InverseLerp(trip.TransferStart, trip.TransferEnd, now);
            var origin = trip.QueueOrigin;
            var tray = trip.Tray;
            return CubicFlight(origin, origin + new Vector2(0f, -42f),
                tray + new Vector2(0f, 32f), tray, Mathf.SmoothStep(0f, 1f, transfer));
        }

        var path = trip.FlightPath;
        if (now <= trip.Ready)
        {
            var takeoff = Mathf.InverseLerp(trip.Start, trip.Ready, now);
            var arrival = (path[1] - path[path.Length - 1]).normalized;
            return CubicFlight(trip.Tray, trip.Tray + Vector2.up * -28f,
                path[0] - arrival * 18f, path[0], takeoff);
        }

        var legEnds = trip.FlightLegEnds;
        var routeTime = Mathf.Repeat((now - trip.Ready) / MovementTimeScale, legEnds[path.Length]);
        var leg = 0;
        while (leg < path.Length - 1 && routeTime >= legEnds[leg + 1])
            leg++;
        var progress = Mathf.InverseLerp(legEnds[leg], legEnds[leg + 1], routeTime);
        var next = (leg + 1) % path.Length;
        var start = path[leg];
        var end = path[next];
        var startControl = start + (end - path[(leg + path.Length - 1) % path.Length]) * 0.15f;
        var endControl = end - (path[(next + 1) % path.Length] - start) * 0.15f;
        var position = CubicFlight(start, startControl, endControl, end, progress);
        return new Vector2(Mathf.Clamp(position.x, FlightMinX, FlightMaxX),
            Mathf.Clamp(position.y, MapArea.yMin + 17f, MapArea.yMax - 12f));
    }

    private static Vector2 CubicFlight(Vector2 start, Vector2 controlA, Vector2 controlB, Vector2 end, float t)
    {
        var left = Vector2.Lerp(start, controlA, t);
        var middle = Vector2.Lerp(controlA, controlB, t);
        var right = Vector2.Lerp(controlB, end, t);
        return Vector2.Lerp(Vector2.Lerp(left, middle, t), Vector2.Lerp(middle, right, t), t);
    }

    private Vector2 WorkerExitPosition(WorkerTrip trip, float time)
    {
        var exitDirection = trip.ExitOrigin.x < MapArea.center.x ? Vector2.left : Vector2.right;
        var edge = exitDirection.x < 0f ? screenBounds.xMin : screenBounds.xMax;
        var end = new Vector2(edge + exitDirection.x * AircraftExitClearance, trip.ExitOrigin.y);
        var turn = Vector2.Distance(trip.ExitOrigin, end) * 0.30f;
        var lead = trip.ExitOrigin + trip.ExitHeading * Mathf.Min(25f, turn);
        lead.x = Mathf.Clamp(lead.x, FlightMinX, FlightMaxX);
        lead.y = Mathf.Clamp(lead.y, MapArea.yMin + 17f, MapArea.yMax - 12f);
        var progress = Mathf.Clamp01(time);
        var acceleratingProgress = progress * Mathf.Lerp(0.45f, 1f, progress);
        return CubicFlight(trip.ExitOrigin, lead, end - exitDirection * turn, end, acceleratingProgress);
    }

    private void BeginWorkerExit(WorkerTrip trip, float now)
    {
        trip.ExitOrigin = WorkerFlightPosition(trip, now);
        trip.ExitHeading = (WorkerFlightPosition(trip, now + 0.09f) -
            WorkerFlightPosition(trip, now - 0.09f)).normalized;
        trip.ExitStart = now;
        var duration = AircraftDesigns[trip.Design].Ability == AircraftAbility.FastExit ? .70f : 1f;
        trip.ExitEnd = now + RobotExitDuration * duration * MovementTimeScale;
        trip.Exiting = true;
    }

    private void ResetWorkerTrips()
    {
        workerTrips.Clear();
        Array.Clear(reservedHits, 0, reservedHits.Length);
        hasTargets = false;
    }

    private void ShiftWorkerTimers(float anchor, float scale, float offset)
    {
        foreach (var trip in workerTrips)
        {
            trip.TransferStart = anchor + (trip.TransferStart - anchor) * scale + offset;
            trip.TransferEnd = anchor + (trip.TransferEnd - anchor) * scale + offset;
            trip.Start = anchor + (trip.Start - anchor) * scale + offset;
            trip.Ready = anchor + (trip.Ready - anchor) * scale + offset;
            trip.NextShot = anchor + (trip.NextShot - anchor) * scale + offset;
            trip.ShotAt = anchor + (trip.ShotAt - anchor) * scale + offset;
            trip.Hit = anchor + (trip.Hit - anchor) * scale + offset;
            trip.ExitStart = anchor + (trip.ExitStart - anchor) * scale + offset;
            trip.ExitEnd = anchor + (trip.ExitEnd - anchor) * scale + offset;
        }
    }

    private void RefreshOutside()
    {
        OpenReadyIceCovers();
        OpenReadyCaves();
        OpenReadySuperCaves();
        OpenReadyVineSections();
        RefreshFortressLock();
        boardTextureDirty = true;
        Array.Clear(noReachableTarget, 0, noReachableTarget.Length);
        var width = RouteWidth;
        var cells = width * width;
        if (routeParent == null || routeParent.Length != cells)
        {
            routeParent = new int[cells];
            routeDistance = new int[cells];
            routeFlood = new int[cells];
            routeApproach = new int[board.Length];
        }

        Array.Fill(routeDistance, Empty);
        var origin = cells - width + width / 2;
        routeParent[origin] = Empty;
        routeDistance[origin] = 0;
        routeFlood[0] = origin;
        var end = 1;
        for (var start = 0; start < end; start++)
        {
            var node = routeFlood[start];
            var x = node % width;
            var y = node / width;
            if (x > 0) VisitRoute(node - 1, node, ref end);
            if (x < width - 1) VisitRoute(node + 1, node, ref end);
            if (y > 0) VisitRoute(node - width, node, ref end);
            if (y < width - 1) VisitRoute(node + width, node, ref end);
        }

        for (var cell = 0; cell < board.Length; cell++)
        {
            var node = (cell / Size + 1) * width + cell % Size + 1;
            var approach = BestApproach(node + width, node - 1);
            approach = BestApproach(approach, node + 1);
            routeApproach[cell] = BestApproach(approach, node - width);
        }
        RevealHiddenKeys();
        PresentHiddenPixelReveals();
    }

    private int BestApproach(int current, int candidate)
    {
        if (routeDistance[candidate] < 0)
            return current;
        return routeDistance[current] < 0 || routeDistance[candidate] < routeDistance[current] ? candidate : current;
    }

    private void VisitRoute(int node, int parent, ref int end)
    {
        if (routeDistance[node] >= 0)
            return;
        var width = RouteWidth;
        var x = node % width;
        var y = node / width;
        if (x > 0 && x < width - 1 && y > 0 && y < width - 1)
        {
            var cell = (y - 1) * Size + x - 1;
            if (board[cell] != Empty || pixelRules[cell] == PixelRule.Lake || IsWoodCovered(cell) || IsCaveCovered(cell))
                return;
        }
        routeParent[node] = parent;
        routeDistance[node] = routeDistance[parent] + 1;
        routeFlood[end++] = node;
    }

    private bool IsExposed(int cell) => routeDistance[routeApproach[cell]] >= 0;

    private void CancelWaitingWorkers()
    {
        for (var index = workerTrips.Count - 1; index >= 0; index--)
        {
            var trip = workerTrips[index];
            if (trip.Target == Empty)
                continue;
            reservedHits[PixelOwner(trip.Target)]--;
            if (trip.ArmorShot)
            {
                armorAmmoRemaining[trip.Color]++;
                trip.ArmorShot = false;
            }
            trip.Target = Empty;
            if (trip.Exiting)
            {
                // A refunded shot has no old tray slot or launch partners. Keep
                // only targeting rules so the shot can still hit its own channel.
                var rule = trip.Rule;
                if (rule != BlockRule.Fire && rule != BlockRule.Archer && rule != BlockRule.Rescue &&
                    rule != BlockRule.Piercing)
                    rule = BlockRule.Normal;
                pending[0].Insert(0, new AntBlock(trip.Color, 1, rule) { CollectorChecked = true });
                workerTrips.RemoveAt(index);
            }
            else
                queue[trip.Bay].Remaining++;
        }
    }

}
