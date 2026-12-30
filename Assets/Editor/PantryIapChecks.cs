using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Purchasing;

// Run only through Tools/test-iap.py: the reset check intentionally deletes test preferences.
public static class PantryIapChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string GoldKey = "Pantry.Gold";
    private const string NoAdsKey = "Pantry.IAP.NoAds";
    private const string TransactionsKey = "Pantry.IAP.Transactions.v1";
    private static readonly Type Ledger = typeof(PantryAds).Assembly.GetType("PantryIapLedger", true);
    private static readonly Type Iap = typeof(PantryAds).Assembly.GetType("PantryIap", true);
    private static string GoldId => (string)Iap.GetField("Gold1000Id", Members).GetValue(null);
    private static string NoAdsId => (string)Iap.GetField("NoAdsId", Members).GetValue(null);
    private static string OrbitPassId => (string)Iap.GetField("OrbitPassId", Members).GetValue(null);
    private static int OrbitPassCredits => (int)Ledger.GetProperty("OrbitPassCredits", Members).GetValue(null);
    private static int assertions;

    public static void Run()
    {
        if (!Application.productName.StartsWith("OrbitHuntIapChecks_", StringComparison.Ordinal) ||
            !Environment.GetCommandLineArgs().Contains("-iapIsolatedChecks"))
        {
            Debug.LogError("IAP_CHECK refused: use Tools/test-iap.py with an isolated test project.");
            EditorApplication.Exit(2);
            return;
        }

        int code = 0;
        GameObject host = null;
        try
        {
            DuplicateAndDistinctOrders();
            RejectInvalidOrders();
            RejectOverflow();
            OwnershipAndReset();
            OrbitPassPurchasesAndReset();
            RejectCorruptLedger();
            host = new GameObject("IAP ad gate checks");
            host.SetActive(false); // Never run Start or connect to an ad/store SDK.
            var ads = host.AddComponent<PantryAds>();
            AdEntitlementGates(ads);
            CheckoutAdGates(ads);
            ServiceLifecycle(host);
            Debug.Log("IAP_CHECK PASS: " + assertions + " assertions; deduplication, invalid orders, overflow, reset, corrupt ledger, ad gates, checkout lifecycle and restore.");
        }
        catch (Exception error)
        {
            code = 1;
            Debug.LogError("IAP_CHECK FAIL: " + error);
        }
        finally
        {
            PlayerPrefs.DeleteAll();
            PlayerPrefs.Save();
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static object Invoke(Type type, object target, string name, params object[] args)
    {
        try { return type.GetMethod(name, Members).Invoke(target, args); }
        catch (TargetInvocationException error) { throw error.InnerException ?? error; }
    }

    private static object Call(PantryAds ads, string name, params object[] args) => Invoke(typeof(PantryAds), ads, name, args);
    private static object Get(PantryAds ads, string name) => typeof(PantryAds).GetProperty(name, Members)?.GetValue(ads)
        ?? typeof(PantryAds).GetField(name, Members).GetValue(ads);
    private static void Set(PantryAds ads, string name, object value) => typeof(PantryAds).GetField(name, Members).SetValue(ads, value);
    private static bool Grant(string product, string transaction, int quantity = 1) => (bool)Invoke(Ledger, null, "Grant", product, transaction, quantity);
    private static bool Owned => (bool)Ledger.GetProperty("NoAds", Members).GetValue(null);
    private static void Require(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }

    private static void Throws<T>(Action action, string message) where T : Exception
    {
        assertions++;
        try { action(); }
        catch (T) { return; }
        throw new Exception(message);
    }

    private static void Reset()
    {
        PlayerPrefs.DeleteAll();
        PlayerPrefs.SetInt(GoldKey, 500);
        PlayerPrefs.Save();
    }

    private static void DuplicateAndDistinctOrders()
    {
        Reset();
        Require(Grant(GoldId, "order-1"), "First gold order was not fulfilled");
        Require(PlayerPrefs.GetInt(GoldKey) == 1500, "First purchase must grant exactly 1,000 gold");
        string ledger = PlayerPrefs.GetString(TransactionsKey);
        Require(!Grant(GoldId, "order-1"), "Repeated pending callback was treated as a new purchase");
        Require(PlayerPrefs.GetInt(GoldKey) == 1500 && PlayerPrefs.GetString(TransactionsKey) == ledger,
            "Repeated callback changed balance or ledger");
        Require(Grant(GoldId, "order-2") && PlayerPrefs.GetInt(GoldKey) == 2500,
            "A second transaction did not grant another 1,000 gold");
        Require(Grant(NoAdsId, "order-1") && Owned,
            "Different products sharing a transaction ID were incorrectly deduplicated");
    }

    private static void RejectInvalidOrders()
    {
        Reset();
        foreach (string transaction in new[] { null, "", " \t" })
            Throws<InvalidOperationException>(() => Grant(GoldId, transaction), "Missing transaction ID was fulfilled");
        foreach (string product in new[] { null, "", "unknown-product" })
            Throws<InvalidOperationException>(() => Grant(product, "invalid-product"), "Unknown product was fulfilled");
        foreach (int quantity in new[] { -1, 0, 2, int.MaxValue })
            Throws<InvalidOperationException>(() => Grant(GoldId, "invalid-quantity", quantity), "Unsupported quantity was fulfilled");
        Require(PlayerPrefs.GetInt(GoldKey) == 500 && !Owned && !PlayerPrefs.HasKey(TransactionsKey),
            "Rejected order changed purchase state");
    }

    private static void RejectOverflow()
    {
        Reset();
        PlayerPrefs.SetInt(GoldKey, int.MaxValue - 999);
        Throws<OverflowException>(() => Grant(GoldId, "overflow"), "Gold overflow was silently accepted");
        Require(PlayerPrefs.GetInt(GoldKey) == int.MaxValue - 999 && !PlayerPrefs.HasKey(TransactionsKey),
            "Overflow wrote a grant marker or changed gold");
        PlayerPrefs.SetInt(GoldKey, int.MaxValue - 1000);
        Require(Grant(GoldId, "overflow") && PlayerPrefs.GetInt(GoldKey) == int.MaxValue,
            "Previously failed order could not be retried at the safe boundary");
        Require(!Grant(GoldId, "overflow") && PlayerPrefs.GetInt(GoldKey) == int.MaxValue,
            "Duplicate at maximum balance overflowed or granted twice");
    }

    private static void OwnershipAndReset()
    {
        Reset();
        Require(!Owned, "Fresh install incorrectly owns No Ads");
        Require(Grant(NoAdsId, "no-ads-1") && Owned, "No Ads purchase did not persist ownership");
        Require(!Grant(NoAdsId, "no-ads-1") && Owned, "Repeated No Ads order lost ownership");
        Invoke(Ledger, null, "SetNoAds", false);
        Require(!Owned, "Store reconciliation did not revoke absent No Ads entitlement");
        Invoke(Ledger, null, "SetNoAds", true);
        Require(Owned, "Store reconciliation did not restore No Ads entitlement");
        Grant(GoldId, "before-reset");
        string ledger = PlayerPrefs.GetString(TransactionsKey);
        PlayerPrefs.SetInt("Pantry.Campaign.CurrentLevel", 42);
        Invoke(Ledger, null, "ClearProgress");
        Require(Owned && PlayerPrefs.GetString(TransactionsKey) == ledger, "Progress reset erased paid ownership or transaction history");
        Require(!PlayerPrefs.HasKey(GoldKey) && !PlayerPrefs.HasKey("Pantry.Campaign.CurrentLevel"),
            "Progress reset did not clear gameplay progress");
        PlayerPrefs.SetInt(GoldKey, 500); // Production InitializeGold after the scene reload.
        Require(!Grant(GoldId, "before-reset") && PlayerPrefs.GetInt(GoldKey) == 500,
            "Progress reset allowed a processed consumable to grant again");
        Require(Grant(GoldId, "after-reset") && PlayerPrefs.GetInt(GoldKey) == 1500,
            "New purchases stopped working after progress reset");
    }

    private static void RejectCorruptLedger()
    {
        foreach (string corrupt in new[] { "not json", "null", "", "{}", "[]", "{\"fulfilled\":null}" })
        {
            Reset();
            PlayerPrefs.SetString(TransactionsKey, corrupt);
            Throws<Exception>(() => Grant(GoldId, "must-not-grant"), "Corrupt ledger was silently reset: " + (corrupt.Length == 0 ? "<empty>" : corrupt));
            Require(PlayerPrefs.GetInt(GoldKey) == 500 && PlayerPrefs.GetString(TransactionsKey) == corrupt,
                "Corrupt ledger changed gold or overwrote transaction history");
            Invoke(Ledger, null, "ClearProgress");
            Require(PlayerPrefs.HasKey(TransactionsKey) && PlayerPrefs.GetString(TransactionsKey) == corrupt,
                "Progress reset erased a corrupt ledger: " + (corrupt.Length == 0 ? "<empty>" : corrupt));
            Throws<Exception>(() => Grant(GoldId, "must-not-grant-after-reset"), "Progress reset reopened fulfillment after ledger corruption");
        }
    }

    private static void OrbitPassPurchasesAndReset()
    {
        Reset();
        var now = DateTime.UtcNow;
        var season = (string)Invoke(Ledger, null, "OrbitPassSeason", now);
        var next = (string)Invoke(Ledger, null, "OrbitPassSeason", now.AddMonths(1));
        var stateKey = (string)Ledger.GetField("OrbitPassStateKey", Members).GetValue(null);
        Require(!(bool)Invoke(Ledger, null, "ActivateOrbitPass", season), "Premium activated without an order");
        Require(Grant(OrbitPassId, "first-pass") && OrbitPassCredits == 1, "A pass order did not deliver one credit");
        Require(!Grant(OrbitPassId, "first-pass") && OrbitPassCredits == 1, "Retry granted a duplicate pass credit");
        Require((bool)Invoke(Ledger, null, "ActivateOrbitPass", season) && OrbitPassCredits == 0,
            "The current season did not redeem the pass credit");
        Require(Grant(OrbitPassId, "second-pass") && !(bool)Invoke(Ledger, null, "ActivateOrbitPass", season) && OrbitPassCredits == 1,
            "Redeeming Premium twice in one season consumed the next credit");
        Require(PlayerPrefs.GetInt(GoldKey) == 500 && !Owned, "Pass purchase granted unrelated items");
        PlayerPrefs.SetString(stateKey, "Paid season progress");
        Invoke(Ledger, null, "ClearProgress");
        Require((bool)Invoke(Ledger, null, "OwnsOrbitPass", season) && OrbitPassCredits == 1 &&
            PlayerPrefs.GetString(stateKey) == "Paid season progress", "Reset erased paid Orbit Pass state");
        Require(!Grant(OrbitPassId, "first-pass") && OrbitPassCredits == 1, "Reset erased the receipt marker for a paid pass");
        Require((bool)Invoke(Ledger, null, "ActivateOrbitPass", next) && OrbitPassCredits == 0 &&
            !(bool)Invoke(Ledger, null, "OwnsOrbitPass", season), "Reserved credit did not activate in the next season");
    }

    private static void AdEntitlementGates(PantryAds ads)
    {
        Reset();
        var safe = new Rect(0, 10, 400, 790);
        var reserved = (Rect)Call(ads, "ContentArea", safe, 800);
        Require(reserved.yMin > safe.yMin, "Non-owner lost the normal banner reservation");
        Invoke(Ledger, null, "SetNoAds", true);
        Require((Rect)Call(ads, "ContentArea", safe, 800) == safe, "No Ads still reserves banner space");
        Require((bool)Get(ads, "AutomaticAdsBlocked") && !(bool)Get(ads, "WaitingForOpenAd"),
            "No Ads still allows automatic ads or blocks loading on an app-open ad");
        Require(!(bool)Get(ads, "Ready"), "Automatic placement readiness ignored No Ads");
        Set(ads, "launchPending", true);
        Set(ads, "resumePending", true);
        Set(ads, "collapsePending", true);
        Set(ads, "popupVisible", true);
        Set(ads, "bannerHeight", 80f);
        int generation = (int)Get(ads, "generation");
        Call(ads, "UpdatePurchaseSuppression");
        Require(!(bool)Get(ads, "launchPending") && !(bool)Get(ads, "resumePending") &&
            !(bool)Get(ads, "collapsePending") && !(bool)Get(ads, "popupVisible"), "No Ads retained a queued placement");
        Require((int)Get(ads, "generation") > generation && (float)Get(ads, "bannerHeight") == 0,
            "No Ads failed to invalidate late loads or clear banner layout");
        Require((Rect)Call(ads, "ReservePopupAdSpace", safe) == safe, "No Ads still reserves popup ad space");

        // These methods would touch missing SDK/config state if any gate let them through.
        foreach (string load in new[] { "LoadBanner", "LoadOpen", "LoadPopup", "LoadNative", "QueueCollapse" })
            Call(ads, load);
        Call(ads, "LoadInter", false);
        Call(ads, "LoadInter", true);
        Call(ads, "LevelTransition", 100);
        Require(!(bool)Call(ads, "ShowInter", false), "No Ads displayed an interstitial");
        bool disposed = false, showed = false;
        Call(ads, "ShowFullscreen", (Action)(() => disposed = true), (Action<Action>)(_ => showed = true));
        Require(disposed && !showed, "No Ads did not dispose an attempted fullscreen ad");
        int reward = 0;
        Require((bool)Call(ads, "TryShowReward", (Action)(() => reward++)) && reward == 1,
            "No Ads disabled the optional rewarded flow in the Editor");
        Invoke(Ledger, null, "SetNoAds", false);
        Call(ads, "UpdatePurchaseSuppression");
        Require(!(bool)Get(ads, "AutomaticAdsBlocked") && !(bool)Get(ads, "automaticAdsSuppressed"),
            "Revoking No Ads left automatic placements permanently suppressed");
    }

    private static void CheckoutAdGates(PantryAds ads)
    {
        Reset();
        var service = ads.gameObject.AddComponent(Iap);
        var instance = Iap.GetProperty("Instance", Members);
        Require(instance.GetValue(null) == null, "Inactive IAP component unexpectedly initialized a store");
        instance.SetValue(null, service);
        try
        {
            foreach (string operation in new[] { "purchasing", "restoring" })
            {
                Iap.GetField(operation, Members).SetValue(service, true);
                Require((bool)Iap.GetProperty("StoreBusy", Members).GetValue(null), "StoreBusy ignored " + operation);
                Require((bool)Get(ads, "AutomaticAdsBlocked") && !(bool)Get(ads, "WaitingForOpenAd"),
                    "Checkout allowed an automatic placement or app-open wait");
                int reward = 0;
                Require(!(bool)Call(ads, "TryShowReward", (Action)(() => reward++)) && reward == 0,
                    "Rewarded ad interrupted " + operation);
                Call(ads, "UpdatePurchaseSuppression");
                Require((bool)Get(ads, "automaticAdsSuppressed"), "Checkout did not dispose automatic placements");
                Iap.GetField(operation, Members).SetValue(service, false);
                Call(ads, "UpdatePurchaseSuppression");
            }
            Iap.GetField("suppressAdsUntil", Members).SetValue(service, float.MaxValue);
            Require((bool)Get(ads, "AutomaticAdsBlocked"), "Post-checkout cooldown allowed automatic ads");
            Iap.GetField("suppressAdsUntil", Members).SetValue(service, -1f);
            Require(!(bool)Get(ads, "AutomaticAdsBlocked"), "Checkout suppression never expired");
        }
        finally { instance.SetValue(null, null); }
    }

    private static Product ProductFor(string id)
    {
        var definition = new ProductDefinition(id, id == NoAdsId ? ProductType.NonConsumable : ProductType.Consumable);
        var metadata = id == OrbitPassId
            ? new ProductMetadata("$9.99", "Orbit Pass Premium", "Test item", "USD", 9.99m)
            : new ProductMetadata("$0.99", "Test item", "Test item", "USD", .99m);
        return (Product)Activator.CreateInstance(typeof(Product), Members, null,
            new object[] { definition, metadata, true }, null);
    }

    private static IOrderInfo InfoFor(string transaction)
    {
        var type = typeof(Order).Assembly.GetType("UnityEngine.Purchasing.OrderInfo", true);
        return (IOrderInfo)Activator.CreateInstance(type, Members, null, new object[] { "", transaction, "FakeStore", null }, null);
    }

    private static void ServiceLifecycle(GameObject host)
    {
        Reset();
        var service = host.AddComponent(Iap);
        var instance = Iap.GetProperty("Instance", Members);
        instance.SetValue(null, service);
        try
        {
            var goldProduct = ProductFor(GoldId);
            var noAdsProduct = ProductFor(NoAdsId);
            var passProduct = ProductFor(OrbitPassId);
            var gold = new Cart(new CartItem(goldProduct));
            var noAds = new Cart(new CartItem(noAdsProduct));
            var products = (Dictionary<string, Product>)Iap.GetField("products", Members).GetValue(service);
            products.Add(GoldId, goldProduct);
            products.Add(NoAdsId, noAdsProduct);
            products.Add(OrbitPassId, passProduct);
            var empty = new Orders(Array.Empty<ConfirmedOrder>(), Array.Empty<PendingOrder>(), Array.Empty<DeferredOrder>());
            void BeginGoldCheckout()
            {
                Iap.GetField("purchasing", Members).SetValue(service, true);
                Iap.GetField("activeProduct", Members).SetValue(service, GoldId);
                Iap.GetField("suppressAdsUntil", Members).SetValue(service, -1f);
            }
            bool Purchasing() => (bool)Iap.GetField("purchasing", Members).GetValue(service);

            BeginGoldCheckout();
            Invoke(Iap, service, "OnDeferred", new DeferredOrder(noAds, InfoFor("old-noads")));
            Require(Purchasing(), "An unrelated deferred No Ads order released gold checkout");
            Invoke(Iap, service, "OnFailed", new FailedOrder(noAds, PurchaseFailureReason.UserCancelled, "Test cancellation"));
            Require(Purchasing(), "An unrelated failed No Ads order released gold checkout");
            Invoke(Iap, service, "OnPurchasesFetched", empty);
            Require(Purchasing() && (bool)Iap.GetProperty("StoreBusy", Members).GetValue(null),
                "Background purchase fetching released an active checkout");
            Invoke(Iap, service, "OnDeferred", new DeferredOrder(gold, InfoFor("current-gold")));
            Require(!Purchasing(), "Matching deferred order left checkout locked");
            Require((bool)Iap.GetProperty("StoreBusy", Members).GetValue(null), "Matching deferred result skipped the ad cooldown");
            BeginGoldCheckout();
            Invoke(Iap, service, "OnFailed", new FailedOrder(gold, PurchaseFailureReason.UserCancelled, "Test cancellation"));
            Require(!Purchasing(), "Matching canceled purchase left checkout locked");
            Require(PlayerPrefs.GetInt(GoldKey) == 500 && !Owned, "Deferred or failed orders granted paid content");

            var restored = new Orders(new[] {
                new ConfirmedOrder(gold, InfoFor("consumed-gold")),
                new ConfirmedOrder(new Cart(new CartItem(passProduct)), InfoFor("consumed-orbit-pass")),
                new ConfirmedOrder(noAds, InfoFor("restored-noads")),
            }, Array.Empty<PendingOrder>(), Array.Empty<DeferredOrder>());
            Iap.GetField("restoring", Members).SetValue(service, true);
            Invoke(Iap, service, "OnPurchasesFetched", restored);
            Require(Owned && PlayerPrefs.GetInt(GoldKey) == 500, "Restore lost No Ads or regranted a confirmed consumable");
            Require(OrbitPassCredits == 0, "Restore regranted a confirmed Orbit Pass");
            Require(!(bool)Iap.GetField("restoring", Members).GetValue(service), "Completed restore remained locked");
            Invoke(Iap, service, "OnEntitlementRevoked", GoldId);
            Require(Owned, "An unrelated revocation removed No Ads ownership");
            Invoke(Iap, service, "OnEntitlementRevoked", NoAdsId);
            Require(!Owned, "Apple No Ads revocation did not remove cached ownership");
            Invoke(Ledger, null, "SetNoAds", true);
            Invoke(Iap, service, "OnPurchasesFetched", empty);
            Require(!Owned, "Complete store reconciliation did not clear an absent No Ads entitlement");
            Iap.GetField("connected", Members).SetValue(service, true);
            Iap.GetField("validationReady", Members).SetValue(service, true);
            Require((string)Invoke(Iap, service, "PriceLabel", OrbitPassId) == "$9.99" &&
                (bool)Invoke(Iap, service, "CanBuy", OrbitPassId), "Orbit Pass did not expose its store price and purchase option");
            Require(Grant(OrbitPassId, "purchase-gate") && !(bool)Invoke(Iap, service, "CanBuy", OrbitPassId),
                "An unused paid pass credit did not block another checkout");
            var season = (string)Invoke(Ledger, null, "OrbitPassSeason", DateTime.UtcNow);
            Require((bool)Invoke(Ledger, null, "ActivateOrbitPass", season) && !(bool)Invoke(Iap, service, "CanBuy", OrbitPassId),
                "An active Premium season did not block a second checkout");
        }
        finally { instance.SetValue(null, null); }
    }
}
