using System;
using System.Collections.Generic;
using System.IO;

// Refit colors inside an existing mechanic phase, without moving its footprint,
// owners, target budget or launch phase. Ordinary missions retain their old order.
internal static class PantryArtworkPhase
{
    internal static List<int> Order(int number, PantryReferenceStats.Profile profile,
        PantryLevelCatalog.Level level, List<int> cells, int[] sequence, int[] quotas)
    {
        if (!PantryLargeSpaceLevels.Contains(number) || cells.Count == 0)
            return cells;
        if (level.ArtworkPalette == null || level.ArtworkPalette.Length != quotas.Length)
            throw new InvalidDataException("Space artwork palette is missing before mechanic layout at level " + number);
        int count = 0;
        foreach (int quota in quotas)
        {
            if (quota < 0) throw new InvalidDataException("Negative artwork phase budget at level " + number);
            count += quota;
        }
        if (count != cells.Count)
            throw new InvalidDataException("Artwork phase footprint changed at level " + number);
        var shape = new bool[level.Pixels.Length];
        foreach (int cell in cells) shape[cell] = true;
        return new PantryPigments(number).PaintOrder(shape, level.Size, sequence, quotas,
            level.ArtworkPalette, profile.Cells);
    }
}
