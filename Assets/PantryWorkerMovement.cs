using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const float FirstDepartureDelay = 0.09f;
    private const float RobotJumpDuration = 0.45f;
    private const float RobotShotInterval = 0.4f;
    private const float ProjectileDuration = 0.18f;
    private const float RobotExitDuration = 0.7f;

    private sealed class WorkerTrip
    {
        public readonly int Bay;
        public readonly int Color;
        public readonly BlockRule Rule;
        public readonly Vector2 Tray;
        public readonly Vector2 FiringPoint;
        public int Target = Empty;
        public Vector2 TargetPoint;
        public bool Exiting;
        public float Start;
        public float Ready;
        public float NextShot;
        public float Hit;
        public float ExitEnd;

        public WorkerTrip(int bay, int color, BlockRule rule, Vector2 tray, float now, float scale)
        {
            Bay = bay;
            Color = color;
            Rule = rule;
            Tray = tray;
            FiringPoint = tray;
            Start = now + FirstDepartureDelay * scale;
            Ready = Start + RobotJumpDuration * scale;
            NextShot = Ready;
        }
    }

    private readonly List<WorkerTrip> workerTrips = new List<WorkerTrip>();
    private readonly bool[] noReachableTarget = new bool[BayCount + 1 + ReviveBays];
    private int[] routeParent;
    private int[] routeDistance;
    private int[] routeFlood;
    private int[] routeApproach;
    private int RouteWidth => Size + 2;
    private float MovementTimeScale => doubleSpeed ? 0.5f : 1f;

    private void PlaceWorkerBlock(AntBlock block)
    {
        var bay = FindOpenBay();
        queue[bay] = block;
        noReachableTarget[bay] = false;
        workerTrips.Add(new WorkerTrip(bay, block.Color, block.Rule, WorkerStart(bay), Time.unscaledTime, MovementTimeScale));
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
            trip.Start = anchor + (trip.Start - anchor) * scale + offset;
            trip.Ready = anchor + (trip.Ready - anchor) * scale + offset;
            trip.NextShot = anchor + (trip.NextShot - anchor) * scale + offset;
            trip.Hit = anchor + (trip.Hit - anchor) * scale + offset;
            trip.ExitEnd = anchor + (trip.ExitEnd - anchor) * scale + offset;
        }
    }

    private void RefreshOutside()
    {
        OpenReadyIceCovers();
        OpenReadyCaves();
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
            trip.Target = Empty;
            if (trip.Exiting)
            {
                // The final projectile no longer owns its old tray slot.
                pending[0].Insert(0, new AntBlock(trip.Color, 1, trip.Rule));
                workerTrips.RemoveAt(index);
            }
            else
                queue[trip.Bay].Remaining++;
        }
    }

}
