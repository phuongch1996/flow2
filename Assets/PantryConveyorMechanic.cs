using UnityEngine;

public sealed partial class PantryGameplay
{
    private int[] conveyorLanes;
    private Vector2[] conveyorSlides;

    private void AdvanceConveyor()
    {
        if (conveyorLanes == null) return;

        // Read every slot before moving anything. A plane can move only one
        // slot and cannot enter a slot that was occupied when the belt started.
        var moves = new bool[conveyorLanes.Length - 1];
        for (var step = 0; step < moves.Length; step++)
        {
            var from = conveyorLanes[step];
            var to = conveyorLanes[step + 1];
            if (pending[from].Count == 0 || pending[to].Count != 0 || HasAdjacentCurseSource(to, 0))
                continue;
            var plane = pending[from][0];
            moves[step] = plane.Remaining > 0 && BlockMechanicCount(plane) == 0 && !plane.InPipe &&
                !HasAdjacentCurseSource(from, 0);
        }

        for (var step = 0; step < moves.Length; step++)
        {
            if (!moves[step]) continue;
            var from = conveyorLanes[step];
            var to = conveyorLanes[step + 1];
            var plane = pending[from][0];
            var horizontal = AircraftColumn(from) - AircraftColumn(to) + GetSlideOffset(conveyorSlides[from]);
            var vertical = LaneSlideOffset(from, 0);
            RemovePendingAircraft(from, 0);
            pending[to].Add(plane);
            conveyorSlides[to] = new Vector2(horizontal, aircraftAnimationTime);
            laneSlides[to, 0] = new Vector2(vertical, aircraftAnimationTime);
        }
    }

    private void DrawConveyor(float rowHeight)
    {
        if (conveyorLanes == null || Event.current.type != EventType.Repaint) return;
        var rail = new Color32(38, 66, 84, 255);
        var stripe = new Color32(120, 213, 211, 255);
        for (var step = 0; step < conveyorLanes.Length; step++)
        {
            var from = PendingAircraftBounds(conveyorLanes[step], 0, rowHeight, false);
            var previous = GUI.matrix;
            var next = step + 1 < conveyorLanes.Length ? step + 1 : step;
            var prior = step > 0 ? step - 1 : step;
            var forwards = AircraftColumn(conveyorLanes[next]) >= AircraftColumn(conveyorLanes[prior]);
            GUIUtility.RotateAroundPivot(forwards ? 90f : -90f, from.center);
            var radius = Mathf.Min(from.width, from.height) * .5f;
            PaintMechanic(new Rect(from.center.x - radius, from.center.y - radius, radius * 2, radius * 2), "28");
            GUI.matrix = previous;
            if (step + 1 == conveyorLanes.Length) continue;

            var to = PendingAircraftBounds(conveyorLanes[step + 1], 0, rowHeight, false);
            var start = Mathf.Min(from.xMax, to.xMax);
            var end = Mathf.Max(from.x, to.x);
            var right = to.x > from.x;
            Fill(new Rect(start, from.y, end - start, rowHeight), rail);
            var edge = right ? end - 2 : start;
            var center = from.center.y;
            Fill(new Rect(start + 2, center - 1, end - start - 4, 2), stripe);
            for (var dot = 0; dot < 3; dot++)
            {
                var x = edge + (right ? -dot : dot) * 2;
                Fill(new Rect(x, center - dot * 2 - 1, 2, 2), stripe);
                Fill(new Rect(x, center + dot * 2 - 1, 2, 2), stripe);
            }
        }
    }
}
