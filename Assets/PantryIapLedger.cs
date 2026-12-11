using System;
using System.Collections.Generic;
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
    private const string GoldKey = "Pantry.Gold";

    [Serializable]
    private sealed class Transactions
    {
        public List<string> fulfilled = new List<string>();
    }

    internal static bool NoAds => PlayerPrefs.GetInt(NoAdsKey, 0) == 1;

    internal static bool Grant(string productId, string transactionId, int quantity)
    {
        if ((productId != PantryIap.NoAdsId && productId != PantryIap.Gold1000Id) ||
            string.IsNullOrWhiteSpace(transactionId) || quantity != 1)
            throw new InvalidOperationException("Unsupported or incomplete IAP order.");

        var ledger = Read();
        string key;
        using (var hash = SHA256.Create())
            key = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(productId + "\n" + transactionId)));
        bool duplicate = ledger.fulfilled.Contains(key);
        if (productId == PantryIap.NoAdsId)
            PlayerPrefs.SetInt(NoAdsKey, 1);
        else if (!duplicate)
            PlayerPrefs.SetInt(GoldKey, checked(PlayerPrefs.GetInt(GoldKey, 0) + 1000));
        if (!duplicate)
        {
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
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt(NoAdsKey, owned ? 1 : 0);
        if (hasTransactions)
            PlayerPrefs.SetString(TransactionsKey, transactions);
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
