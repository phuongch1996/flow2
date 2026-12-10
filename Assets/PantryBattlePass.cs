using System;
using System.Globalization;
using UnityEngine;

// Local season state. A store adapter must validate purchases before granting Premium.
public sealed partial class PantryGameplay
{
    // Temporarily disabled until Food Pass is ready for release.
    private static bool BattlePassEnabled => false;
    private const string BattlePassKey = "Pantry.BattlePass.v1";
    internal const int BattlePassUnlockLevel = 36;
    internal const int BattlePassTierCount = 30;
    internal const int BattlePassApplesPerWin = 10;
    internal const int BattlePassApplesPerTier = 10;
    internal const int BattlePassBankLimit = 5000;
    [Serializable] internal sealed class BattlePassState
    {
        public string season;
        public int apples;
        public int lastCompletedLevel;
        public int freeClaims;
        public int premiumClaims;
        public bool premium;
        public int bank;
        public bool bankClaimed;
    }
    private BattlePassState battlePass;
    private bool battlePassOpen;
    private Vector2 battlePassScroll;
    private string battlePassViewedSeason;
    private static bool BattlePassUnlocked => PlayerPrefs.GetInt(CampaignProgressKey, 1) >= BattlePassUnlockLevel;
    private static string BattlePassSeason(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM", CultureInfo.InvariantCulture);
    private static int BattlePassReward(int tier, bool premium) => premium ? 200 + tier * 25 : 50 + tier * 10;

    private void SaveBattlePass()
    {
        PlayerPrefs.SetString(BattlePassKey, JsonUtility.ToJson(battlePass));
        PlayerPrefs.Save();
    }
    private void EnsureBattlePass(DateTime utc)
    {
        var season = BattlePassSeason(utc);
        if (battlePass == null)
        {
            try { battlePass = JsonUtility.FromJson<BattlePassState>(PlayerPrefs.GetString(BattlePassKey, "")); }
            catch (ArgumentException) { battlePass = null; }
            battlePass ??= new BattlePassState { season = season };
            battlePass.apples = Mathf.Clamp(battlePass.apples, 0, BattlePassTierCount * BattlePassApplesPerTier);
            battlePass.bank = Mathf.Clamp(battlePass.bank, 0, BattlePassBankLimit);
        }
        // Do not rewind a persisted season if the local clock moves backwards.
        if (string.CompareOrdinal(season, battlePass.season) <= 0) return;
        var carry = BattlePassUnclaimedCoins();
        if (battlePass.premium && !battlePass.bankClaimed) carry += battlePass.bank;
        if (carry > 0) PlayerPrefs.SetInt(GoldKey, Gold + carry);
        var last = battlePass.lastCompletedLevel;
        battlePass = new BattlePassState { season = season, lastCompletedLevel = last };
        SaveBattlePass();
    }
    private int BattlePassUnclaimedCoins()
    {
        var coins = 0;
        for (var tier = 1; tier <= BattlePassTierCount; tier++)
        {
            if (battlePass.apples < tier * BattlePassApplesPerTier) break;
            var bit = 1 << (tier - 1);
            if ((battlePass.freeClaims & bit) == 0) coins += BattlePassReward(tier, false);
            if (battlePass.premium && (battlePass.premiumClaims & bit) == 0) coins += BattlePassReward(tier, true);
        }
        return coins;
    }
    private void RecordBattlePassWin()
    {
        if (!BattlePassEnabled) return;
        if (practice || IsMechanicPreview || level < BattlePassUnlockLevel) return;
        EnsureBattlePass(DateTime.UtcNow);
        // Only a newly completed campaign level earns points; replay and duplicate callbacks do not.
        if (level <= battlePass.lastCompletedLevel || level < PlayerPrefs.GetInt(CampaignProgressKey, 1)) return;
        battlePass.lastCompletedLevel = level;
        if (battlePass.apples >= BattlePassTierCount * BattlePassApplesPerTier)
            battlePass.bank = Mathf.Min(BattlePassBankLimit, battlePass.bank + 100);
        else
            battlePass.apples = Mathf.Min(BattlePassTierCount * BattlePassApplesPerTier, battlePass.apples + BattlePassApplesPerWin);
        SaveBattlePass();
    }
    private bool ClaimBattlePassReward(int tier, bool premium, string expectedSeason)
    {
        if (!BattlePassEnabled) return false;
        EnsureBattlePass(DateTime.UtcNow);
        if (!BattlePassUnlocked || expectedSeason != battlePass.season || tier < 1 || tier > BattlePassTierCount ||
            battlePass.apples < tier * BattlePassApplesPerTier || (premium && !battlePass.premium)) return false;
        var bit = 1 << (tier - 1);
        if (((premium ? battlePass.premiumClaims : battlePass.freeClaims) & bit) != 0) return false;
        if (premium) battlePass.premiumClaims |= bit; else battlePass.freeClaims |= bit;
        PlayerPrefs.SetInt(GoldKey, Gold + BattlePassReward(tier, premium));
        SaveBattlePass();
        return true;
    }
    // Call only after the billing adapter verifies a purchase/restore for this season.
    // No UI action grants Premium for free.
    public bool GrantVerifiedBattlePassPremium(string purchasedSeason)
    {
        if (!BattlePassEnabled) return false;
        EnsureBattlePass(DateTime.UtcNow);
        if (!BattlePassUnlocked || purchasedSeason != battlePass.season || battlePass.premium) return false;
        battlePass.premium = true;
        SaveBattlePass();
        return true;
    }
    private bool ClaimBattlePassBank(string expectedSeason)
    {
        if (!BattlePassEnabled) return false;
        EnsureBattlePass(DateTime.UtcNow);
        if (!BattlePassUnlocked || expectedSeason != battlePass.season || !battlePass.premium || battlePass.bankClaimed ||
            battlePass.bank < BattlePassBankLimit) return false;
        PlayerPrefs.SetInt(GoldKey, Gold + battlePass.bank);
        battlePass.bankClaimed = true;
        SaveBattlePass();
        return true;
    }
    private void DrawHomeBattlePass()
    {
        if (!BattlePassEnabled) { battlePassOpen = false; return; }
        EnsureBattlePass(DateTime.UtcNow);
        var target = new Rect(317, 335, 72, 81);
        const string tooltip = "Open Battle Pass";
        var plate = PressedButtonArt(target, tooltip, new Rect(318, 335, 69, 69));
        PaintArt(plate, "BattlePass/plate");
        var icon = new Rect(plate.x + 15, plate.y + 10, 39, 42);
        // Animate the apple only. The plate and caption remain stationary.
        if (BattlePassUnlocked) icon.y += 2f * Mathf.Sin(HomeAnimationTime * 2f);
        PaintArt(icon, BattlePassUnlocked ? "BattlePass/apple" : "BattlePass/appleLocked", scaleMode: ScaleMode.ScaleToFit);
        var caption = new Rect(317, 390, 72, 24);
        PaintArt(caption, "pill");
        ArtText(caption, BattlePassUnlocked ? "Food Pass" : "Lv. 36", 14, Cocoa);
        if (BattlePassUnlocked && BattlePassUnclaimedCoins() > 0) DrawHomeRewardDot(new Rect(371, 333, 18, 18));
        if (AudioButton(target, tooltip))
        {
            GUI.FocusControl(null);
            battlePassOpen = true;
            battlePassViewedSeason = battlePass.season;
            battlePassScroll = new Vector2(0, Mathf.Max(0, battlePass.apples / BattlePassApplesPerTier - 1) * 80);
        }
    }
    private void DrawBattlePass()
    {
        if (!BattlePassEnabled) { battlePassOpen = false; return; }
        EnsureBattlePass(DateTime.UtcNow);
        DimScreen();
        var panel = new Rect(24, 88, 352, 558);
        DrawRaisedPopup(panel, "Food Pass", 32);
        if (PopupCloseButton(panel, "Close Battle Pass")) { battlePassOpen = false; return; }
        if (!BattlePassUnlocked)
        {
            PaintArt(new Rect(154, 204, 92, 94), "BattlePass/appleLocked", scaleMode: ScaleMode.ScaleToFit);
            ArtText(new Rect(48, 330, 304, 68), "Unlocks at Level 36\nWin new levels to earn apples!", 22, Cocoa);
            return;
        }
        if (battlePassViewedSeason != battlePass.season)
        {
            battlePassViewedSeason = battlePass.season;
            battlePassScroll = Vector2.zero;
        }
        var now = DateTime.UtcNow;
        var end = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
        ArtText(new Rect(44, 137, 312, 26), $"Season {battlePass.season}  ·  {(end - now).Days}d {(end - now).Hours}h", 16, Cocoa);
        PaintArt(new Rect(55, 172, 28, 29), "BattlePass/apple", scaleMode: ScaleMode.ScaleToFit);
        ArtText(new Rect(86, 171, 255, 29), $"{battlePass.apples} / {BattlePassTierCount * BattlePassApplesPerTier} apples", 20, Cocoa);
        PaintPopupLayer(new Rect(49, 207, 302, 9), new Color32(115, 83, 50, 255), 4);
        var fill = 302f * battlePass.apples / (BattlePassTierCount * BattlePassApplesPerTier);
        if (fill > 0) PaintPopupLayer(new Rect(49, 207, fill, 9), new Color32(114, 196, 47, 255), 4);
        ArtText(new Rect(74, 224, 126, 25), "FREE", 18, Cocoa);
        ArtText(new Rect(214, 224, 126, 25), battlePass.premium ? "PREMIUM ✓" : "PREMIUM", 18, Cocoa);
        battlePassScroll = GUI.BeginScrollView(new Rect(39, 253, 322, 278), battlePassScroll,
            new Rect(0, 0, 302, BattlePassTierCount * 80), false, true);
        for (var tier = 1; tier <= BattlePassTierCount; tier++)
        {
            var y = (tier - 1) * 80;
            ArtText(new Rect(0, y + 21, 26, 31), tier.ToString(), 17, Cocoa);
            DrawBattlePassReward(new Rect(31, y + 3, 126, 70), tier, false);
            DrawBattlePassReward(new Rect(167, y + 3, 126, 70), tier, true);
        }
        GUI.EndScrollView();
        if (battlePass.premium)
        {
            ArtText(new Rect(48, 538, 304, 26), $"Bonus Bank: {battlePass.bank}/{BattlePassBankLimit}", 17, Cocoa);
            if (battlePass.bank >= BattlePassBankLimit && !battlePass.bankClaimed &&
                ArtButton(new Rect(112, 574, 176, 43), "green", "Claim Bonus Bank", "Claim Bank", 19))
                ClaimBattlePassBank(battlePassViewedSeason);
            else ArtText(new Rect(45, 575, 310, 41), battlePass.bankClaimed ? "Bank collected" : "Fill the bank after all 30 tiers", 15, Cocoa);
        }
        else
        {
            ArtText(new Rect(44, 539, 312, 25), "Premium rewards require a Season Pass", 15, Cocoa);
            ArtText(new Rect(44, 573, 312, 42), "Premium purchases are coming soon", 16, Cocoa);
        }
    }
    private void DrawBattlePassReward(Rect row, int tier, bool premium)
    {
        var earned = battlePass.apples >= tier * BattlePassApplesPerTier;
        var claimed = ((premium ? battlePass.premiumClaims : battlePass.freeClaims) & (1 << (tier - 1))) != 0;
        PaintPopupLayer(row, premium ? new Color32(255, 219, 128, 255) : new Color32(237, 247, 216, 255), 9);
        PaintCoin(new Rect(row.x + 8, row.y + 7, 25, 25));
        ArtText(new Rect(row.x + 36, row.y + 6, 83, 28), BattlePassReward(tier, premium).ToString(), 19, Cocoa);
        if (claimed) ArtText(new Rect(row.x, row.y + 36, row.width, 26), "Claimed ✓", 15, Cocoa);
        else if (earned && (!premium || battlePass.premium))
        {
            if (ArtButton(new Rect(row.x + 13, row.y + 35, row.width - 26, 30), "green",
                $"Claim {(premium ? "Premium" : "Free")} tier {tier}", "Claim", 15))
                ClaimBattlePassReward(tier, premium, battlePassViewedSeason);
        }
        else ArtText(new Rect(row.x, row.y + 36, row.width, 26), earned ? "Premium locked" : $"{tier * BattlePassApplesPerTier} apples", 14, Cocoa);
    }
}
