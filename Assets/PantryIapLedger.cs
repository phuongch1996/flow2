using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Store receipts are validated before reaching this local fulfillment ledger.
// Keep the grant marker and balance in the same PlayerPrefs.Save before acknowledging.
internal static class PantryIapLedger
{
    internal const string NoAdsKey = "Pantry.IAP.NoAds";
    internal const string TransactionsKey = "Pantry.IAP.Transactions.v1";
    internal const string OrbitPassStateKey = "Pantry.BattlePass.v1";
    private const string GoldKey = "Pantry.Gold";
    private const string OrbitPassCreditsKey = "Pantry.IAP.OrbitPass.Credits";
    private const string OrbitPassSeasonKey = "Pantry.IAP.OrbitPass.Season";

    [Serializable]
    private sealed class Transactions
    {
        public List<string> fulfilled = new List<string>();
    }

    internal static bool NoAds => PlayerPrefs.GetInt(NoAdsKey, 0) == 1;
    internal static int OrbitPassCredits => PlayerPrefs.GetInt(OrbitPassCreditsKey, 0);
    internal static string OrbitPassSeason(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM", CultureInfo.InvariantCulture);
    internal static bool OwnsOrbitPass(string season) => season == PlayerPrefs.GetString(OrbitPassSeasonKey, "");

    // The caller saves the entitlement, redeemed credit and season state together.
    internal static bool ActivateOrbitPass(string season)
    {
        int credits = OrbitPassCredits;
        if (credits <= 0 || string.CompareOrdinal(season, PlayerPrefs.GetString(OrbitPassSeasonKey, "")) <= 0)
            return false;
        PlayerPrefs.SetInt(OrbitPassCreditsKey, credits - 1);
        PlayerPrefs.SetString(OrbitPassSeasonKey, season);
        return true;
    }

    internal static bool Grant(string productId, string transactionId, int quantity)
    {
        if (!PantryIap.SupportsProduct(productId) ||
            string.IsNullOrWhiteSpace(transactionId) || quantity != 1)
            throw new InvalidOperationException("Unsupported or incomplete IAP order.");

        var ledger = Read();
        string key;
        using (var hash = SHA256.Create())
            key = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(productId + "\n" + transactionId)));
        bool duplicate = ledger.fulfilled.Contains(key);
        if (productId == PantryIap.NoAdsId)
            PlayerPrefs.SetInt(NoAdsKey, 1);
        if (!duplicate)
        {
            if (productId == PantryIap.Gold1000Id)
                PlayerPrefs.SetInt(GoldKey, checked(PlayerPrefs.GetInt(GoldKey, 0) + 1000));
            else if (productId == PantryIap.OrbitPassId)
                PlayerPrefs.SetInt(OrbitPassCreditsKey, checked(OrbitPassCredits + 1));
            ledger.fulfilled.Add(key);
            PlayerPrefs.SetString(TransactionsKey, JsonUtility.ToJson(ledger));
        }
        PlayerPrefs.Save();
        return !duplicate;
    }

    internal static void SetNoAds(bool owned)
    {
        PlayerPrefs.SetInt(NoAdsKey, owned ? 1 : 0);
        PlayerPrefs.Save();
    }

    internal static void ClearProgress()
    {
        // A progress reset must not erase paid ownership or allow an order to grant twice.
        bool hasTransactions = PlayerPrefs.HasKey(TransactionsKey);
        string transactions = PlayerPrefs.GetString(TransactionsKey, "");
        bool owned = NoAds;
        int credits = OrbitPassCredits;
        string passSeason = PlayerPrefs.GetString(OrbitPassSeasonKey, "");
        string seasonProgress = string.CompareOrdinal(passSeason, OrbitPassSeason(DateTime.UtcNow)) >= 0
            ? PlayerPrefs.GetString(OrbitPassStateKey, "") : "";
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt(NoAdsKey, owned ? 1 : 0);
        if (hasTransactions)
            PlayerPrefs.SetString(TransactionsKey, transactions);
        if (credits > 0) PlayerPrefs.SetInt(OrbitPassCreditsKey, credits);
        if (passSeason.Length > 0) PlayerPrefs.SetString(OrbitPassSeasonKey, passSeason);
        if (seasonProgress.Length > 0) PlayerPrefs.SetString(OrbitPassStateKey, seasonProgress);
        PlayerPrefs.Save();
    }

    private static Transactions Read()
    {
        if (!PlayerPrefs.HasKey(TransactionsKey))
            return new Transactions();
        // JsonUtility converts a null List into an empty one; never silently forget
        // paid transactions when storage is malformed.
        var json = JObject.Parse(PlayerPrefs.GetString(TransactionsKey));
        if (!(json["fulfilled"] is JArray entries))
            throw new InvalidOperationException("Cannot read the IAP fulfillment ledger.");
        var ledger = new Transactions();
        foreach (var entry in entries)
        {
            if (entry.Type != JTokenType.String || string.IsNullOrEmpty((string)entry))
                throw new InvalidOperationException("Invalid IAP transaction marker.");
            ledger.fulfilled.Add((string)entry);
        }
        return ledger;
    }
}
