using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const float FirstDepartureDelay = 0.09f;
    private const float NextDepartureDelay = 0.4f;
    private const float NestDiveDuration = 0.24f;

    private sealed class WorkerTrip
    {
        public readonly Vector2[] Path;
        public readonly float[] Distances;
        public readonly float PickupDistance;
        public readonly int Bay;
        public readonly int Target;
        public readonly int Color;
        public bool Departed;
        public bool PickedUp;
        public float Length => Distances[Distances.Length - 1];
        public float Departure;
        public float ReachedNest;
        public float Arrival;
        public float PickupTime => Mathf.Lerp(Departure, ReachedNest, PickupDistance / Length);

        public WorkerTrip(int bay, int target, int color, Vector2[] path, int pickup)
        {
            Bay = bay;
            Target = target;
            Color = color;
            Path = path;
            Distances = new float[path.Length];
            for (var index = 1; index < path.Length; index++)
                Distances[index] = Distances[index - 1] + Vector2.Distance(path[index - 1], path[index]);
            PickupDistance = Distances[pickup];
        }

        public Vector2 Position(float progress)
        {
            var distance = Mathf.Clamp01(progress) * Length;
            var next = Array.BinarySearch(Distances, distance);
            if (next >= 0)
                return Path[next];
            next = ~next;
            return Vector2.Lerp(Path[next - 1], Path[next],
                Mathf.InverseLerp(Distances[next - 1], Distances[next], distance));
        }
    }

    private readonly List<WorkerTrip> workerTrips = new List<WorkerTrip>();
    private readonly int[] workersPerBay = new int[BayCount + 1 + ReviveBays];
    private readonly bool[] noReachableTarget = new bool[BayCount + 1 + ReviveBays];
    private readonly float[] nextWorkerDeparture = new float[BayCount + 1 + ReviveBays];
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
        nextWorkerDeparture[bay] = Time.unscaledTime + FirstDepartureDelay * MovementTimeScale;
    }

    private void ResetWorkerTrips()
    {
        workerTrips.Clear();
        Array.Clear(workersPerBay, 0, workersPerBay.Length);
        Array.Clear(reservedHits, 0, reservedHits.Length);
        hasTargets = false;
    }

    private void ShiftWorkerTimers(float anchor, float scale, float offset)
    {
        for (var bay = 0; bay < nextWorkerDeparture.Length; bay++)
            if (nextWorkerDeparture[bay] > anchor)
                nextWorkerDeparture[bay] = anchor + (nextWorkerDeparture[bay] - anchor) * scale + offset;
        foreach (var trip in workerTrips)
        {
            trip.Departure = anchor + (trip.Departure - anchor) * scale + offset;
            trip.ReachedNest = anchor + (trip.ReachedNest - anchor) * scale + offset;
            trip.Arrival = anchor + (trip.Arrival - anchor) * scale + offset;
        }
    }

    private void RefreshOutside()
    {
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
            if (board[cell] != Empty || pixelRules[cell] == PixelRule.Lake)
                return;
        }
        routeParent[node] = parent;
        routeDistance[node] = routeDistance[parent] + 1;
        routeFlood[end++] = node;
    }

    private bool IsExposed(int cell) => routeDistance[routeApproach[cell]] >= 0;

    private WorkerTrip BuildWorkerTrip(int bay, int cell)
    {
        var path = new List<Vector2> { WorkerDestination(cell) };
        for (var node = routeApproach[cell]; node != Empty; node = routeParent[node])
        {
            var x = node % RouteWidth - 1;
            var y = node / RouteWidth - 1;
            path.Add(CellPosition(0) + new Vector2(x + 0.5f, y + 0.5f) * CellPitch);
        }
        var tray = WorkerStart(bay);
        var entryIndex = path.Count - 1;
        var entry = path[entryIndex];
        var crossing = Vector2.Lerp(tray, entry, Mathf.InverseLerp(tray.y, entry.y, NestPosition.y));
        if (Mathf.Abs(crossing.x - NestPosition.x) < 26f)
        {
            var side = tray.x < NestPosition.x ? -1f : 1f;
            path.Add(NestPosition + new Vector2(side * 30f, -12f));
            path.Add(NestPosition + new Vector2(side * 30f, 12f));
        }
        path.Add(tray);
        path.Reverse();
        var pickup = path.Count - 1;
        var firstBoardWaypoint = pickup - entryIndex;
        for (var index = pickup - 1; index >= firstBoardWaypoint; index--)
            path.Add(path[index]);
        path.Add(NestPosition);
        return new WorkerTrip(bay, cell, queue[bay].Color, path.ToArray(), pickup);
    }

    private void CancelWaitingWorkers()
    {
        for (var index = workerTrips.Count - 1; index >= 0; index--)
        {
            var trip = workerTrips[index];
            if (trip.Departed)
                continue;
            workersPerBay[trip.Bay]--;
            reservedHits[PixelOwner(trip.Target)]--;
            workerTrips.RemoveAt(index);
        }
    }

    private bool UseWorkerCargo(int owner)
    {
        for (var index = workerTrips.Count - 1; index >= 0; index--)
        {
            var trip = workerTrips[index];
            if (trip.PickedUp || PixelOwner(trip.Target) != owner)
                continue;
            reservedHits[owner]--;
            workerTrips.RemoveAt(index);
            return true;
        }
        return false;
    }
}
