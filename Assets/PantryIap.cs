using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Purchasing;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Purchasing.Security;
#endif

// One native store controller survives scene reloads, including Clear Data.
internal sealed class PantryIap : MonoBehaviour
{
    internal const string NoAdsId = "com.vik.orbithunt.no_ads";
    internal const string Gold1000Id = "com.vik.orbithunt.gold_1000";
    internal const string OrbitPassId = "com.vik.orbithunt.orbit_pass";
    internal static PantryIap Instance { get; private set; }
    internal static bool NoAds => PantryIapLedger.NoAds;
    internal static bool StoreBusy => Instance != null &&
        (Instance.purchasing || Instance.restoring || Time.unscaledTime < Instance.suppressAdsUntil);

    private StoreController store;
    private readonly Dictionary<string, Product> products = new Dictionary<string, Product>();
    private readonly HashSet<string> deferred = new HashSet<string>();
    private readonly HashSet<string> confirming = new HashSet<string>();
    private bool connected, connecting, fetchingProducts, fetchingPurchases, purchasesReady;
    private bool purchasing, restoring, validationReady, recoveryNeeded;
    private string activeProduct;
    private float suppressAdsUntil;
    private Coroutine resumeRefresh;
    internal bool Busy => connecting || fetchingProducts || fetchingPurchases || purchasing || restoring;
    internal bool Ready => connected && products.Count > 0 && purchasesReady && validationReady;
    internal bool CanRetry => Supported && validationReady && !Busy &&
        (!Ready || !products.ContainsKey(NoAdsId) || !products.ContainsKey(Gold1000Id) || recoveryNeeded);
    internal bool CanRetryProduct(string id) => Supported && validationReady && !Busy &&
        (!Ready || !products.ContainsKey(id) || recoveryNeeded);
    internal string Message { get; private set; } = "Connecting to store...";
    private static bool Supported => Application.isEditor || Application.isMobilePlatform;

    [Serializable] private sealed class Settings { public string googlePlayPublicKey; }
#if UNITY_ANDROID && !UNITY_EDITOR
    private CrossPlatformValidator validator;
#endif

    internal static PantryIap EnsureInitialized()
    {
        // Edit-mode checks must never open a store or create persistent objects.
        if (!Application.isPlaying)
            return null;
        if (Instance == null)
            new GameObject("Orbit Hunt Purchases").AddComponent<PantryIap>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        validationReady = ConfigureValidation();
        if (validationReady)
            RetryConnection();
    }

    private bool ConfigureValidation()
    {
        if (!Supported)
        {
            Message = "Purchases are available on Android and iOS.";
            return false;
        }
        try
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var asset = Resources.Load<TextAsset>("PantryIapSettings");
            var settings = asset == null ? null : JsonUtility.FromJson<Settings>(asset.text);
            if (string.IsNullOrWhiteSpace(settings?.googlePlayPublicKey))
                throw new InvalidOperationException("Set googlePlayPublicKey in Resources/PantryIapSettings.json before enabling Android IAP.");
            validator = new CrossPlatformValidator(Convert.FromBase64String(settings.googlePlayPublicKey.Trim()), Application.identifier);
#elif UNITY_IOS && !UNITY_EDITOR
            if (Purchasing.Utilities.StoreKitSelector.UseStoreKit1())
                throw new InvalidOperationException("Orbit Hunt purchases require StoreKit 2 (iOS 15 or later).");
#endif
            return true;
        }
        catch (Exception error)
        {
            Debug.LogError("IAP configuration: " + error.Message);
            Message = "Purchases are temporarily unavailable.";
            return false;
        }
    }

    internal static bool SupportsProduct(string id) => id == NoAdsId || id == Gold1000Id || id == OrbitPassId;

    internal bool CanBuy(string id) => Ready && !Busy && confirming.Count == 0 && !deferred.Contains(id) &&
        !(id == NoAdsId && NoAds) && !(id == OrbitPassId && (PantryIapLedger.OrbitPassCredits > 0 ||
            PantryIapLedger.OwnsOrbitPass(PantryIapLedger.OrbitPassSeason(DateTime.UtcNow)))) &&
        products.TryGetValue(id, out var product) && product.availableToPurchase;

    internal string PriceLabel(string id)
    {
        if (id == NoAdsId && NoAds) return "Owned";
        if (deferred.Contains(id)) return "Awaiting approval";
        return products.TryGetValue(id, out var product) && product.availableToPurchase &&
            !string.IsNullOrEmpty(product.metadata.localizedPriceString)
            ? product.metadata.localizedPriceString : "Unavailable";
    }

    internal async void RetryConnection()
    {
        if (Busy || !validationReady || !Supported) return;
        if (Application.internetReachability == NetworkReachability.NotReachable && !Application.isEditor)
        {
            Message = "Connect to the internet, then retry.";
            return;
        }
        try
        {
            if (store == null)
            {
                store = UnityIAPServices.StoreController();
                store.OnStoreConnected += OnConnected;
                store.OnStoreDisconnected += OnDisconnected;
                store.OnProductsFetched += OnProductsFetched;
                store.OnProductsFetchFailed += OnProductsFailed;
                store.OnPurchasePending += OnPending;
                store.OnPurchaseConfirmed += OnConfirmed;
                store.OnPurchaseFailed += OnFailed;
                store.OnPurchaseDeferred += OnDeferred;
                store.OnPurchasesFetched += OnPurchasesFetched;
                store.OnPurchasesFetchFailed += OnPurchasesFailed;
                if (store.AppleStoreExtendedPurchaseService != null)
                    store.AppleStoreExtendedPurchaseService.OnEntitlementRevoked += OnEntitlementRevoked;
                store.ProcessPendingOrdersOnPurchasesFetched(false);
            }
            recoveryNeeded = false;
            if (connected)
            {
                FetchProducts();
                return;
            }
            connecting = true;
            Message = "Connecting to store...";
            await store.Connect();
            if (this != null && !connected)
            {
                connecting = false;
                Message = "Store unavailable. Please retry.";
            }
        }
        catch (Exception error)
        {
            if (this == null) return;
            connecting = fetchingProducts = false;
            Report("Could not connect to the store. Please retry.", error);
        }
    }

    private void OnConnected()
    {
        connected = true;
        connecting = false;
        if (!fetchingProducts) FetchProducts();
    }

    private void FetchProducts()
    {
        fetchingProducts = true;
        purchasesReady = false;
        Message = "Loading store prices...";
        store.FetchProductsWithNoRetries(new List<ProductDefinition>
        {
            new ProductDefinition(NoAdsId, ProductType.NonConsumable),
            new ProductDefinition(Gold1000Id, ProductType.Consumable),
            new ProductDefinition(OrbitPassId, ProductType.Consumable)
        });
    }

    private void OnProductsFetched(List<Product> fetched)
    {
        fetchingProducts = false;
        products.Clear();
        foreach (var product in fetched)
            if (SupportsProduct(product.definition.id) && product.availableToPurchase)
                products[product.definition.id] = product;
        if (products.Count == 0)
        {
            Message = "No products available. Please retry later.";
            return;
        }
        FetchPurchases();
    }

    private void OnProductsFailed(ProductFetchFailed failure)
    {
        fetchingProducts = false;
        recoveryNeeded = true;
        Debug.LogWarning("IAP product fetch: " + failure.FailureReason);
        if (products.Count == 0)
            Message = "Store products unavailable. Please retry.";
    }

    private void FetchPurchases()
    {
        if (fetchingPurchases) return;
        fetchingPurchases = true;
        Message = restoring ? "Restoring purchases..." : "Checking purchases...";
        try { store.FetchPurchases(); }
        catch (Exception error)
        {
            fetchingPurchases = false;
            EndStoreOperation();
            Report("Could not check purchases. Please retry.", error);
        }
    }

    internal void Buy(string id)
    {
        if (!CanBuy(id)) return;
        purchasing = true;
        activeProduct = id;
        Message = "Waiting for the store...";
        try { store.PurchaseProduct(products[id]); }
        catch (Exception error)
        {
            EndStoreOperation();
            Report("Could not start the purchase. Please retry.", error);
        }
    }

    internal void RestorePurchases()
    {
        if (Busy) return;
        if (!Ready) { RetryConnection(); return; }
        restoring = true;
        Message = "Restoring purchases...";
        try
        {
            store.RestoreTransactions((success, error) =>
            {
                if (this == null) return;
                if (success) FetchPurchases();
                else
                {
                    EndStoreOperation();
                    recoveryNeeded = true;
                    Message = "Could not restore purchases. Please retry.";
                    Debug.LogWarning("IAP restore: " + error);
                }
            });
        }
        catch (Exception error)
        {
            EndStoreOperation();
            Report("Could not restore purchases. Please retry.", error);
        }
    }

    private void OnPurchasesFetched(Orders orders)
    {
        fetchingPurchases = false;
        bool wasRestoring = restoring;
        bool owned = false;
        bool valid = true;
        deferred.Clear();
        foreach (var order in orders.DeferredOrders)
            RememberDeferred(order);
        foreach (var order in orders.ConfirmedOrders)
        {
            // Confirmed consumables were fulfilled before confirmation.
            if (!Contains(order, NoAdsId)) continue;
            if (Validate(order, out _)) owned = true;
            else valid = false;
        }
        foreach (var order in orders.PendingOrders)
        {
            if (OnPendingOrder(order)) owned |= Contains(order, NoAdsId);
            else valid = false;
        }
        // An offline/failed fetch never clears cached ownership. A complete, validated
        // result may revoke it (refunds or a different store account).
        if (valid && products.ContainsKey(NoAdsId)) PantryIapLedger.SetNoAds(owned);
        purchasesReady = true;
        if (restoring) suppressAdsUntil = Time.unscaledTime + 2f;
        restoring = false;
        if (!valid)
        {
            recoveryNeeded = true;
            Message = "A purchase could not be verified. Please retry.";
        }
        else if (wasRestoring)
            Message = NoAds ? "No Ads restored." : "No restorable purchases found.";
        else if (deferred.Count > 0)
            Message = "A purchase is waiting for payment or approval.";
        else if (!recoveryNeeded)
            Message = Application.isEditor ? "Editor test store. No real charges." : "";
    }

    private void OnPending(PendingOrder order) => OnPendingOrder(order);

    private bool OnPendingOrder(PendingOrder order)
    {
        if (!Validate(order, out var item))
        {
            FinishOrder(order);
            recoveryNeeded = true;
            Message = "Purchase verification failed. Please restore to retry.";
            return false;
        }
        try
        {
            bool granted = PantryIapLedger.Grant(item.Product.definition.id, order.Info.TransactionID, item.Quantity);
            if (granted && item.Product.definition.id == Gold1000Id)
                PantryGameplay.NotifyGoldGranted(1000);
            deferred.Remove(item.Product.definition.id);
            Message = item.Product.definition.id switch
            {
                NoAdsId => "No Ads unlocked.",
                OrbitPassId when granted => "Orbit Pass purchased.",
                Gold1000Id when granted => "1,000 gold added!",
                _ => "Purchase already delivered."
            };
            if (confirming.Add(order.Info.TransactionID))
                store.ConfirmPurchase(order);
            FinishOrder(order);
            return true;
        }
        catch (Exception error)
        {
            confirming.Remove(order.Info.TransactionID);
            FinishOrder(order);
            Report("Purchase saved for retry. Please restore purchases.", error);
            return false;
        }
    }

    private bool Validate(Order order, out CartItem item)
    {
        item = null;
        try
        {
            var items = order?.CartOrdered?.Items();
            if (items == null || items.Count != 1 || items[0].Quantity != 1 ||
                string.IsNullOrWhiteSpace(order.Info?.TransactionID)) return false;
            item = items[0];
            string id = item.Product.definition.id;
            if (!SupportsProduct(id)) return false;
#if UNITY_EDITOR
            return true; // Unity's Editor Fake Store only; excluded from device builds.
#elif UNITY_ANDROID
            if (validator == null) return false;
            foreach (var receipt in validator.Validate(order.Info.Receipt))
                if (receipt is GooglePlayReceipt google && google.productID == id &&
                    google.packageName == Application.identifier && google.purchaseToken == order.Info.TransactionID &&
                    google.purchaseState == GooglePurchaseState.Purchased)
                    return true;
            return false;
#elif UNITY_IOS
            // IAP 5.6.2 only delivers transactions verified by StoreKit 2.
            return !Purchasing.Utilities.StoreKitSelector.UseStoreKit1() &&
                order.Info.Apple != null && !string.IsNullOrEmpty(order.Info.Apple.jwsRepresentation);
#else
            return false;
#endif
        }
        catch (Exception error)
        {
            Debug.LogWarning("IAP validation rejected an order: " + error.GetType().Name);
            return false;
        }
    }

    private void OnConfirmed(Order order)
    {
        confirming.Remove(order.Info.TransactionID);
        if (order is FailedOrder)
        {
            recoveryNeeded = true;
            Message = "Purchase delivered; store confirmation needs retry.";
        }
    }

    private void OnEntitlementRevoked(string productId)
    {
        if (productId != NoAdsId) return;
        PantryIapLedger.SetNoAds(false);
        Message = "The store removed No Ads ownership.";
    }

    private void OnFailed(FailedOrder order)
    {
        foreach (var item in order.CartOrdered.Items()) deferred.Remove(item.Product.definition.id);
        FinishOrder(order);
        Message = order.FailureReason == PurchaseFailureReason.UserCancelled ? "Purchase cancelled." :
            "Purchase failed. Please try again.";
        if (order.FailureReason != PurchaseFailureReason.UserCancelled)
            Debug.LogWarning("IAP purchase failed: " + order.FailureReason);
    }

    private void OnDeferred(DeferredOrder order)
    {
        RememberDeferred(order);
        FinishOrder(order);
        Message = "Waiting for payment or approval. Items arrive after confirmation.";
    }

    private void RememberDeferred(Order order)
    {
        foreach (var item in order.CartOrdered.Items()) deferred.Add(item.Product.definition.id);
    }

    private static bool Contains(Order order, string id)
    {
        foreach (var item in order.CartOrdered.Items()) if (item.Product.definition.id == id) return true;
        return false;
    }

    private void OnDisconnected(StoreConnectionFailureDescription failure)
    {
        connected = connecting = fetchingProducts = fetchingPurchases = purchasesReady = false;
        confirming.Clear();
        EndStoreOperation();
        recoveryNeeded = true;
        Message = "Store disconnected. Please retry.";
        Debug.LogWarning("IAP store disconnected: " + failure.Message);
    }

    private void OnPurchasesFailed(PurchasesFetchFailureDescription failure)
    {
        fetchingPurchases = false;
        EndStoreOperation();
        recoveryNeeded = true;
        Message = "Could not check purchases. Please retry.";
        Debug.LogWarning("IAP purchase fetch: " + failure.Message);
    }

    private void EndStoreOperation()
    {
        if (purchasing || restoring) suppressAdsUntil = Time.unscaledTime + 2f;
        purchasing = restoring = false;
        activeProduct = null;
    }

    private void FinishOrder(Order order)
    {
        // Approval for an older order may arrive during checkout of another product.
        if (!purchasing || !Contains(order, activeProduct)) return;
        purchasing = false;
        activeProduct = null;
        suppressAdsUntil = Time.unscaledTime + 2f;
    }

    private void Report(string message, Exception error)
    {
        recoveryNeeded = true;
        Message = message;
        Debug.LogWarning("IAP: " + error.GetType().Name + ": " + error.Message);
    }

    private void OnApplicationPause(bool paused)
    {
        if (!paused && connected && products.Count > 0 && !purchasing && !restoring && resumeRefresh == null)
            resumeRefresh = StartCoroutine(RefreshAfterResume());
    }

    private IEnumerator RefreshAfterResume()
    {
        yield return new WaitForSecondsRealtime(2f);
        resumeRefresh = null;
        if (connected && !fetchingProducts && !purchasing && !restoring) FetchPurchases();
    }

    internal static void PreservePurchasesAndClearProgress()
    {
        if (StoreBusy) return;
        PantryIapLedger.ClearProgress();
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        if (store == null) return;
        store.OnStoreConnected -= OnConnected;
        store.OnStoreDisconnected -= OnDisconnected;
        store.OnProductsFetched -= OnProductsFetched;
        store.OnProductsFetchFailed -= OnProductsFailed;
        store.OnPurchasePending -= OnPending;
        store.OnPurchaseConfirmed -= OnConfirmed;
        store.OnPurchaseFailed -= OnFailed;
        store.OnPurchaseDeferred -= OnDeferred;
        store.OnPurchasesFetched -= OnPurchasesFetched;
        store.OnPurchasesFetchFailed -= OnPurchasesFailed;
        if (store.AppleStoreExtendedPurchaseService != null)
            store.AppleStoreExtendedPurchaseService.OnEntitlementRevoked -= OnEntitlementRevoked;
    }
}
