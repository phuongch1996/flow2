using System;
using System.Globalization;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private enum PassReward
    {
        Coins,
        UnlimitedHearts,
        DoubleSpeed,
        ExtraSlot,
        CherryPick,
        StarBlaster,
        SaucerBeam
    }

    // Additional cores required for each tier. Tier zero is the welcome reward.
    private static readonly (int CoreCost, (PassReward Kind, int Amount)[] Free,
        (PassReward Kind, int Amount)[] Premium)[] BattlePassTiers =
    {
        (0, new[] { (PassReward.UnlimitedHearts, 15) },
            Array.Empty<(PassReward, int)>()),
        (1, new[] { (PassReward.Coins, 100) },
            new[] { (PassReward.Coins, 200) }),
        (2, new[] { (PassReward.DoubleSpeed, 10) },
            new[] { (PassReward.DoubleSpeed, 20) }),
        (3, new[] { (PassReward.ExtraSlot, 1) },
            new[] { (PassReward.ExtraSlot, 2) }),
        (4, new[] { (PassReward.UnlimitedHearts, 20) },
            new[] { (PassReward.UnlimitedHearts, 30) }),
        (5, new[] { (PassReward.Coins, 100), (PassReward.ExtraSlot, 1) },
            new[] { (PassReward.Coins, 200), (PassReward.ExtraSlot, 2), (PassReward.DoubleSpeed, 10) }),
        (6, new[] { (PassReward.Coins, 100) },
            new[] { (PassReward.Coins, 250) }),
        (7, new[] { (PassReward.DoubleSpeed, 10) },
            new[] { (PassReward.DoubleSpeed, 20) }),
        (8, new[] { (PassReward.CherryPick, 1) },
            new[] { (PassReward.CherryPick, 2) }),
        (9, new[] { (PassReward.UnlimitedHearts, 20) },
            new[] { (PassReward.UnlimitedHearts, 45) }),
        (10, new[] { (PassReward.Coins, 200), (PassReward.CherryPick, 1) },
            new[] { (PassReward.Coins, 400), (PassReward.ExtraSlot, 1), (PassReward.CherryPick, 1), (PassReward.DoubleSpeed, 20) }),
        (11, new[] { (PassReward.Coins, 150) },
            new[] { (PassReward.Coins, 300) }),
        (12, new[] { (PassReward.UnlimitedHearts, 30) },
            new[] { (PassReward.UnlimitedHearts, 45) }),
        (13, new[] { (PassReward.StarBlaster, 1) },
            new[] { (PassReward.StarBlaster, 2) }),
        (13, new[] { (PassReward.Coins, 200) },
            new[] { (PassReward.Coins, 400) }),
        (15, new[] { (PassReward.Coins, 200), (PassReward.StarBlaster, 1) },
            new[] { (PassReward.Coins, 400), (PassReward.CherryPick, 1), (PassReward.StarBlaster, 1), (PassReward.UnlimitedHearts, 30) }),
        (15, new[] { (PassReward.UnlimitedHearts, 30) },
            new[] { (PassReward.UnlimitedHearts, 60) }),
        (15, new[] { (PassReward.Coins, 150) },
            new[] { (PassReward.SaucerBeam, 1) }),
        (15, new[] { (PassReward.UnlimitedHearts, 30) },
            new[] { (PassReward.StarBlaster, 2) }),
        (15, new[] { (PassReward.Coins, 200) },
            new[] { (PassReward.DoubleSpeed, 30) }),
        (18, new[] { (PassReward.Coins, 200), (PassReward.ExtraSlot, 1), (PassReward.CherryPick, 1), (PassReward.DoubleSpeed, 5) },
            new[] { (PassReward.Coins, 400), (PassReward.ExtraSlot, 1), (PassReward.StarBlaster, 1), (PassReward.DoubleSpeed, 20) }),
        (18, new[] { (PassReward.StarBlaster, 1) },
            new[] { (PassReward.SaucerBeam, 1) }),
        (20, new[] { (PassReward.UnlimitedHearts, 45) },
            new[] { (PassReward.UnlimitedHearts, 60) }),
        (20, new[] { (PassReward.Coins, 200) },
            new[] { (PassReward.Coins, 350) }),
        (20, new[] { (PassReward.DoubleSpeed, 15) },
            new[] { (PassReward.CherryPick, 2) }),
        (20, new[] { (PassReward.Coins, 200), (PassReward.ExtraSlot, 1), (PassReward.CherryPick, 1), (PassReward.DoubleSpeed, 10) },
            new[] { (PassReward.Coins, 400), (PassReward.ExtraSlot, 1), (PassReward.CherryPick, 1), (PassReward.StarBlaster, 1) }),
        (20, new[] { (PassReward.UnlimitedHearts, 45) },
            new[] { (PassReward.DoubleSpeed, 40) }),
        (20, new[] { (PassReward.Coins, 200) },
            new[] { (PassReward.UnlimitedHearts, 60) }),
        (20, new[] { (PassReward.DoubleSpeed, 10) },
            new[] { (PassReward.CherryPick, 2) }),
        (20, new[] { (PassReward.UnlimitedHearts, 45) },
            new[] { (PassReward.StarBlaster, 1) }),
        (25, new[] { (PassReward.Coins, 300), (PassReward.ExtraSlot, 1), (PassReward.CherryPick, 1), (PassReward.StarBlaster, 1), (PassReward.DoubleSpeed, 15) },
            new[] { (PassReward.Coins, 1000), (PassReward.ExtraSlot, 2), (PassReward.StarBlaster, 2), (PassReward.SaucerBeam, 2), (PassReward.DoubleSpeed, 40) }),
    };

    private static readonly int[] BattlePassCoreThreshold = BuildBattlePassCoreThresholds();
    private static int BattlePassTierCount => BattlePassTiers.Length - 1;
    private static int BattlePassMaxCores => BattlePassCoreThreshold[BattlePassTierCount];

    private static int[] BuildBattlePassCoreThresholds()
    {
        var thresholds = new int[BattlePassTiers.Length];
        for (var tier = 1; tier < thresholds.Length; tier++)
            thresholds[tier] = thresholds[tier - 1] + BattlePassTiers[tier].CoreCost;
        return thresholds;
    }

    private static int ReachedBattlePassTier(int cores)
    {
        var tier = Array.BinarySearch(BattlePassCoreThreshold, cores);
        return tier >= 0 ? tier : Mathf.Max(0, ~tier - 1);
    }

    private static Booster BattlePassBooster(PassReward kind) => kind switch
    {
        PassReward.ExtraSlot => Booster.AddSlot,
        PassReward.CherryPick => Booster.CherryPick,
        PassReward.StarBlaster => Booster.Gun,
        PassReward.SaucerBeam => Booster.Ufo,
        _ => Booster.None
    };

    private void GrantBattlePassRewards((PassReward Kind, int Amount)[] rewards, bool animateGold = true)
    {
        foreach (var (kind, amount) in rewards)
        {
            switch (kind)
            {
                case PassReward.Coins:
                    AddGold(amount, animateGold);
                    break;
                case PassReward.UnlimitedHearts:
                    ExtendUnlimitedHearts(amount);
                    break;
                case PassReward.DoubleSpeed:
                    speed2Until = Math.Max(SpeedClock, speed2Until) + amount * 60L;
                    PlayerPrefs.SetString(Speed2UntilKey, speed2Until.ToString(CultureInfo.InvariantCulture));
                    break;
                default:
                    AddBoosterInventory(BattlePassBooster(kind), amount);
                    break;
            }
        }
    }
}
