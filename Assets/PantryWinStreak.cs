using UnityEngine;

public sealed partial class PantryGameplay
{
    private const int StreakUnlockLevel = 31;
    private const string StreakUnlockSeenKey = "Pantry.WinStreak.UnlockSeen";
    private const string StreakPendingKey = "Pantry.WinStreak.PendingPrizes";
    private const string StreakCountKey = "Pantry.WinStreak.Count";
    private const string StreakBestKey = "Pantry.WinStreak.Best";
    private const string StreakLastLevelKey = "Pantry.WinStreak.LastLevel";
    private const string StreakAttemptKey = "Pantry.WinStreak.Attempt";
    private enum PendingAttempt { None, Playing, Failed }

    // Each first crossing unlocks a chest. Only new, unclaimed chests set a bit,
    // so saves from the old automatic grants cannot pay out a second time.
    private static readonly (int Wins, (PassReward Kind, int Amount)[] Items)[] StreakPrizes =
    {
        (1, new[] { (PassReward.Coins, 50) }),
        (3, new[] { (PassReward.ExtraSlot, 1) }),
        (5, new[] { (PassReward.DoubleSpeed, 10) }),
        (7, new[] { (PassReward.CherryPick, 1), (PassReward.Coins, 100) }),
        (10, new[] { (PassReward.StarBlaster, 1), (PassReward.Coins, 200) }),
        (15, new[] { (PassReward.SaucerBeam, 1), (PassReward.UnlimitedHearts, 15) }),
        (20, new[] { (PassReward.ExtraSlot, 2), (PassReward.StarBlaster, 2), (PassReward.Coins, 300) }),
        (25, new[] { (PassReward.CherryPick, 2), (PassReward.SaucerBeam, 2), (PassReward.DoubleSpeed, 30) }),
        (30, new[] { (PassReward.Coins, 500), (PassReward.StarBlaster, 3), (PassReward.UnlimitedHearts, 30) }),
        (40, new[] { (PassReward.Coins, 750), (PassReward.SaucerBeam, 3), (PassReward.DoubleSpeed, 60) }),
        (50, new[] { (PassReward.Coins, 1000), (PassReward.StarBlaster, 5), (PassReward.SaucerBeam, 5) })
    };

    private static bool WinStreakUnlocked => PlayerPrefs.GetInt(CampaignProgressKey, 1) >= StreakUnlockLevel;
    private static bool StreakUnlockDue => PlayerPrefs.GetInt(CampaignProgressKey, 1) == StreakUnlockLevel &&
        PlayerPrefs.GetInt(StreakUnlockSeenKey) == 0;
    private static int WinStreak => PlayerPrefs.GetInt(StreakCountKey);
    private static int BestWinStreak => PlayerPrefs.GetInt(StreakBestKey);
    private bool NewCampaignAttempt => !practice && !IsMechanicPreview &&
        level >= PlayerPrefs.GetInt(CampaignProgressKey, 1) && level > PlayerPrefs.GetInt(StreakLastLevelKey);
    private bool StreakLevel => level >= StreakUnlockLevel && WinStreakUnlocked && NewCampaignAttempt;
    private bool StreakAtRisk => attemptActive && !levelCleared && StreakLevel && WinStreak > 0;
    private int victoryStreak;
    private int victoryPrize = -1;

    private static int StreakPrizeIndex(int wins)
    {
        for (int i = 0; i < StreakPrizes.Length; i++)
            if (StreakPrizes[i].Wins == wins) return i;
        return -1;
    }

    private void RecordStreakWin()
    {
        if (!attemptActive || !NewCampaignAttempt) return;
        PlayerPrefs.DeleteKey(StreakAttemptKey);
        if (!StreakLevel) return;
        PlayerPrefs.SetInt(StreakLastLevelKey, level);
        victoryStreak = WinStreak + 1;
        PlayerPrefs.SetInt(StreakCountKey, victoryStreak);
        if (victoryStreak <= BestWinStreak) return;
        PlayerPrefs.SetInt(StreakBestKey, victoryStreak);
        victoryPrize = StreakPrizeIndex(victoryStreak);
        if (victoryPrize >= 0)
            PlayerPrefs.SetInt(StreakPendingKey, PendingStreakPrizes | (1 << victoryPrize));
        // AwardWin persists the pending chests along with the normal level reward.
    }

    private static int PendingStreakPrizes => WinStreakUnlocked ? PlayerPrefs.GetInt(StreakPendingKey) : 0;

    private static int FirstPendingStreakPrize()
    {
        int pending = PendingStreakPrizes;
        for (int i = 0; i < StreakPrizes.Length; i++)
            if ((pending & (1 << i)) != 0) return i;
        return -1;
    }

    private bool ClaimStreakPrize(int index)
    {
        int pending = PendingStreakPrizes;
        if (index < 0 || index >= StreakPrizes.Length || (pending & (1 << index)) == 0 ||
            BestWinStreak < StreakPrizes[index].Wins)
            return false;
        PlayerPrefs.SetInt(StreakPendingKey, pending & ~(1 << index));
        GrantBattlePassRewards(StreakPrizes[index].Items);
        SaveEconomy();
        return true;
    }

    // A background/resume (including a rewarded ad) keeps the live attempt.
    // Only a cold start can turn an unresolved attempt into an abandonment.
    private void SavePendingAttempt()
    {
        if (!attemptActive || levelCleared || !NewCampaignAttempt) return;
        var pending = lost && WouldSpendHeart ? PendingAttempt.Failed :
            StreakAtRisk ? PendingAttempt.Playing : PendingAttempt.None;
        if ((int)pending == PlayerPrefs.GetInt(StreakAttemptKey)) return;
        PlayerPrefs.SetInt(StreakAttemptKey, (int)pending);
        SaveEconomy();
    }

    private void RecoverAbandonedAttempt()
    {
        var pending = (PendingAttempt)PlayerPrefs.GetInt(StreakAttemptKey);
        // Retire an active pre-unlock streak from an older save, keeping its paid rewards.
        if (pending == PendingAttempt.None && (WinStreak == 0 || PlayerPrefs.GetInt(StreakLastLevelKey) >= StreakUnlockLevel))
            return;
        PlayerPrefs.DeleteKey(StreakAttemptKey);
        PlayerPrefs.SetInt(StreakCountKey, 0);
        if (pending == PendingAttempt.Failed && HeartsUnlocked)
            SpendAttemptHeart();
        SaveEconomy();
    }

    private void AbandonAttempt(bool replay)
    {
        if (!attemptActive || levelCleared) return;
        if (NewCampaignAttempt)
        {
            PlayerPrefs.DeleteKey(StreakAttemptKey);
            PlayerPrefs.SetInt(StreakCountKey, 0);
            SaveEconomy();
        }
        if (replay || lost || playerDispatchedBlock)
            ChargeAttempt();
    }
}
