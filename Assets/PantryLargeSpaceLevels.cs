using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Art-only normalization scope. This is independent of the six native aircraft
// fixtures: all other campaign target/HP/aircraft/mechanic data stays unchanged.
internal static class PantryLargeSpaceLevels
{
    private static HashSet<int> levels;
    internal static bool Contains(int number)
    {
        if (levels == null)
        {
            var loaded = new HashSet<int>();
            var asset = Resources.Load<TextAsset>("PantryLargeSpaceLevels");
            if (asset == null) throw new InvalidDataException("Missing enlarged space-art mission scope.");
            foreach (var row in asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!int.TryParse(row, out int level) || level < 1 || level > PantryLevelCatalog.CampaignCount || !loaded.Add(level))
                    throw new InvalidDataException("Invalid enlarged space-art mission scope.");
            }
            if (loaded.Count == 0) throw new InvalidDataException("Enlarged space-art mission scope is empty.");
            levels = loaded;
        }
        return levels.Contains(number);
    }
}
