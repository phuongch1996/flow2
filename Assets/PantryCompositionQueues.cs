using System;
using System.Collections.Generic;
using System.IO;

// Schedule the authored aircraft inventory for the new full-frame art
// using a constructive clear: at most four unfinished aircraft occupy the tray.
internal static class PantryCompositionQueues
{
    private sealed class Flight
    {
        internal int Color, Capacity, Remaining;
        internal Flight(int color, int capacity) { Color = color; Capacity = Remaining = capacity; }
    }
    internal static void Arrange(PantryLevelCatalog.Level level)
    {
        int size = level.Size;
        var pixels = (int[])level.Pixels.Clone();
        var hp = (int[])level.PixelPoints.Clone();
        var pending = new List<Flight>();
        foreach (var lane in level.Lanes)
            foreach (var plane in lane) pending.Add(new Flight(plane.Color, plane.Capacity));
        var active = new List<Flight>();
        var launches = new List<Flight>();
        bool[] Exposed()
        {
            var visited = new bool[pixels.Length];
            var exposed = new bool[pixels.Length];
            var air = new Queue<int>();
            void Visit(int i)
            {
                if (visited[i]) return;
                visited[i] = true;
                if (pixels[i] < 0) air.Enqueue(i); else exposed[i] = true;
            }
            for (int i = 0; i < size; i++) { Visit(i); Visit(size * (size - 1) + i); Visit(i * size); Visit(i * size + size - 1); }
            while (air.Count > 0)
            {
                int i = air.Dequeue();
                if (i % size > 0) Visit(i - 1);
                if (i % size + 1 < size) Visit(i + 1);
                if (i >= size) Visit(i - size);
                if (i + size < pixels.Length) Visit(i + size);
            }
            return exposed;
        }
        bool Drain(Flight flight)
        {
            bool changed = false;
            while (flight.Remaining > 0)
            {
                var exposed = Exposed();
                int cell = -1;
                for (int i = 0; i < pixels.Length; i++)
                    if (exposed[i] && pixels[i] == flight.Color) { cell = i; break; }
                if (cell < 0) break;
                int shots = Math.Min(hp[cell], flight.Remaining);
                hp[cell] -= shots; flight.Remaining -= shots; changed = true;
                if (hp[cell] == 0) pixels[cell] = -1;
            }
            return changed;
        }
        while (pending.Count > 0 || active.Count > 0)
        {
            bool progress = false;
            foreach (var flight in active) progress |= Drain(flight);
            active.RemoveAll(f => f.Remaining == 0);
            if (pending.Count == 0)
            {
                if (!progress && active.Count > 0) throw new InvalidDataException("Full-frame aircraft cannot reach remaining targets.");
                continue;
            }
            var exposed = Exposed();
            var available = new int[level.Counts.Length];
            for (int i = 0; i < pixels.Length; i++)
                if (exposed[i] && pixels[i] >= 0) available[pixels[i]] += hp[i];
            Flight best = null;
            foreach (var flight in pending)
            {
                if (available[flight.Color] == 0) continue;
                if (best == null || Math.Min(available[flight.Color], flight.Capacity) > Math.Min(available[best.Color], best.Capacity)) best = flight;
            }
            if (best == null || active.Count >= 4)
                throw new InvalidDataException("Full-frame composition exceeds the aircraft tray budget.");
            pending.Remove(best); launches.Add(best); active.Add(best);
        }
        if (Array.Exists(pixels, c => c >= 0)) throw new InvalidDataException("Full-frame targets exceed aircraft supply.");
        foreach (var lane in level.Lanes) lane.Clear();
        for (int i = 0; i < launches.Count; i++)
            level.Lanes[i % level.Lanes.Length].Add((launches[i].Color, launches[i].Capacity));
    }
}
