using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Artwork may change its silhouette and visible colors. Aircraft group order
// and merge capacities remain the campaign's pre-artwork planning decisions.
internal static class PantrySpaceLayoutPlan
{
    internal readonly struct Plan
    {
        internal readonly int OutlineColor, MergeSourceColor, MergeCapacity;
        internal readonly int[] WoodKeyCodes;
        internal readonly int[] WoodHpLimits;
        internal Plan(int outlineColor, int mergeSourceColor, int mergeCapacity, int[] woodKeyCodes, int[] woodHpLimits)
        {
            OutlineColor = outlineColor; MergeSourceColor = mergeSourceColor; MergeCapacity = mergeCapacity;
            WoodKeyCodes = woodKeyCodes;
            WoodHpLimits = woodHpLimits;
        }
    }
    private static Dictionary<int, Plan> plans;
    internal static Plan Get(int number)
    {
        if (plans == null)
        {
            var asset = Resources.Load<TextAsset>("PantrySpaceLayoutPlan");
            if (asset == null) throw new InvalidDataException("Missing space-art campaign layout plan.");
            var loaded = new Dictionary<int, Plan>();
            foreach (var row in asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = row.Split('|');
                if (fields.Length != 6 || !int.TryParse(fields[0], out int level) ||
                    !PantryLargeSpaceLevels.Contains(level) || !int.TryParse(fields[1], out int outline) || outline < -1 ||
                    !int.TryParse(fields[2], out int sourceColor) || sourceColor < -1 ||
                    !int.TryParse(fields[3], out int capacity) || capacity < 0 ||
                    (sourceColor == -1) != (capacity == 0) || (capacity > 0 && capacity < 3))
                    throw new InvalidDataException("Invalid space-art campaign layout plan.");
                var woodKeys = Array.ConvertAll(fields[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), value =>
                {
                    if (!int.TryParse(value, out int code) || code < 0)
                        throw new InvalidDataException("Invalid original wood/key allowance.");
                    return code;
                });
                int[] woodHp = null;
                if (fields[5].Length > 0)
                {
                    woodHp = new int[PantryReferenceStats.Rescue + 1];
                    var seen = new HashSet<int>();
                    foreach (var entry in fields[5].Split(','))
                    {
                        var values = entry.Split(':');
                        if (values.Length != 2 || !int.TryParse(values[0], out int color) ||
                            color < 0 || color >= woodHp.Length || !seen.Add(color) ||
                            !int.TryParse(values[1], out int hp) || hp < 0)
                            throw new InvalidDataException("Invalid original wood/color HP limit.");
                        woodHp[color] = hp;
                    }
                }
                if (!loaded.TryAdd(level, new Plan(outline, sourceColor, capacity, woodKeys, woodHp)))
                    throw new InvalidDataException("Duplicate space-art campaign layout plan.");
            }
            if (loaded.Count == 0) throw new InvalidDataException("Space-art campaign layout plan is empty.");
            plans = loaded;
        }
        if (!plans.TryGetValue(number, out var plan))
            throw new InvalidDataException("Missing space-art campaign layout plan for level " + number);
        return plan;
    }
}
