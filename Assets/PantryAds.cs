using UnityEngine;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using GoogleMobileAds.Ump.Api;

public sealed partial class PantryAds : MonoBehaviour
{
    internal const float BottomFraction = 0.11f;
    private PantryAdConfig config;

    private BannerView banner;
    private RewardedAd reward;
    private bool initialized;
    private bool showingReward;
    private float nextBanner;
    private float nextReward;
    private Vector2Int bannerScreen;
    private Rect bannerSafeArea;
    private float collapseExpires;
    private float bannerHeight;
    private bool automaticAdsSuppressed;
    private static bool AutomaticAdsBlocked => PantryIap.NoAds || PantryIap.StoreBusy;

    internal static Rect ContentArea(Rect safeArea, int screenHeight)
    {
        if (PantryIap.NoAds)
            return safeArea;
        var bottom = Mathf.Max(safeArea.yMin, Mathf.Ceil(screenHeight * BottomFraction));
        return Rect.MinMaxRect(safeArea.xMin, Mathf.Min(bottom, safeArea.yMax), safeArea.xMax, safeArea.yMax);
    }

    private void Start()
    {
        if (!Application.isMobilePlatform)
            return;
        config = new PantryAdConfig();
        RecordLaunch();
        _ = config.LoadAsync(() => { if (this != null) RefreshPlacements(); });
        MobileAdsEventExecutor.Initialize();
        ConsentInformation.Update(new ConsentRequestParameters(), error => OnMain(() =>
        {
            if (this == null)
                return;
            if (error != null)
            {
                Debug.LogWarning("AdMob consent update failed: " + error.Message);
                BeginAds();
                return;
            }
            ConsentForm.LoadAndShowConsentFormIfRequired(formError => OnMain(() =>
            {
                if (formError != null)
                    Debug.LogWarning("AdMob consent form: " + formError.Message);
                if (this != null)
                    BeginAds();
            }));
        }));
    }

#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern int TrailTrackingCheckAuthorization();
    private System.Collections.IEnumerator AuthorizeTracking()
    {
        while (TrailTrackingCheckAuthorization() == 0)
            yield return null;
        InitializeSdk();
    }
#endif

    private void BeginAds()
    {
        if (!ConsentInformation.CanRequestAds())
            return;
#if UNITY_IOS && !UNITY_EDITOR
        StartCoroutine(AuthorizeTracking());
#else
        InitializeSdk();
#endif
    }

    private void InitializeSdk()
    {
        MobileAds.Initialize(_ => OnMain(() =>
        {
            if (this != null)
                initialized = true;
        }));
    }

    internal bool NeedsPrivacyOptions => Application.isMobilePlatform &&
        ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;

    internal void ShowPrivacyOptions()
    {
        banner?.Hide();
        ClearPopupAd();
        ConsentForm.ShowPrivacyOptionsForm(_ => OnMain(() =>
        {
            if (this == null)
                return;
            DestroyBanner();
            reward?.Destroy();
            reward = null;
            if (!initialized)
                BeginAds();
        }));
    }

    private void Update()
    {
        UpdatePurchaseSuppression();
        if (!initialized || showingReward || showingFullscreen)
            return;
        if (!Online || !ConsentInformation.CanRequestAds())
        {
            DestroyBanner();
            ClearPopupAd();
            return;
        }

        UpdatePlacements();
        if (showingFullscreen)
            return;
        if (collapseExpires > 0 && Time.unscaledTime >= collapseExpires)
        {
            DestroyBanner();
            nextBanner = 0;
        }
        var screen = new Vector2Int(Screen.width, Screen.height);
        if (screen != bannerScreen || Screen.safeArea != bannerSafeArea)
        {
            DestroyBanner();
            bannerScreen = screen;
            bannerSafeArea = Screen.safeArea;
            nextBanner = 0;
        }
        if (!AutomaticAdsBlocked && banner == null && Time.unscaledTime >= nextBanner &&
            (collapsePending || (config.AdMob("banner") && config.Flag("banner_show"))))
            LoadBanner();
        if (reward == null && config.AdMob("reward") && Time.unscaledTime >= nextReward)
            LoadReward();
    }

    private void LoadBanner()
    {
        if (AutomaticAdsBlocked)
            return;
        nextBanner = Time.unscaledTime + 30f;
        var width = MobileAds.Utils.GetDeviceSafeWidth();
        if (width < 320)
            return;
        var scale = Mathf.Max(1, MobileAds.Utils.GetDeviceScale());
        var available = ContentArea(Screen.safeArea, Screen.height).yMin - Screen.safeArea.yMin;
        bool collapse = collapsePending;
        collapsePending = false;
        if (collapse)
            lastCollapse = Time.unscaledTime;
        bool large = !collapse && config.Number("banner_admob_type") == 2;
        var size = large ? AdSize.LargeBanner : AdSize.Banner;
        if (collapse)
        {
            var adaptive = AdSize.GetCurrentOrientationAnchoredAdaptiveBannerAdSizeWithWidth(width);
            if (adaptive != null && adaptive.Height > 0 && adaptive.Height * scale <= available)
                size = adaptive;
        }
        if (size.Height * scale > Mathf.Max(available, Screen.safeArea.height * .2f))
            return;

        string unit = config.Unit(collapse ? "collapse_id" : large ? "banner_id_admob" : "banner_fixed_id_admob");
        if (unit.Length == 0)
            return;
        var ad = new BannerView(unit, size, AdPosition.Bottom);
        banner = ad;
        bannerHeight = size.Height * scale;
        ad.Hide();
        ad.OnBannerAdLoaded += () => OnMain(() =>
        {
            if (this != null && banner == ad && Ready)
            {
                if (collapse)
                    collapseExpires = Time.unscaledTime + 20f;
                ad.Show();
            }
        });
        ad.OnBannerAdLoadFailed += error => OnMain(() =>
        {
            if (this == null || banner != ad)
                return;
            Debug.LogWarning("AdMob test banner: " + error);
            DestroyBanner();
        });
        var request = new AdRequest();
        if (collapse)
            request.Extras.Add("collapsible", "bottom");
        ad.LoadAd(request);
    }

    private void LoadReward()
    {
        nextReward = Time.unscaledTime + 30f;
        string unit = config.Unit("reward_id_admob");
        if (unit.Length == 0)
            return;
        RewardedAd.Load(unit, new AdRequest(), (ad, error) => OnMain(() =>
        {
            if (this == null || !ConsentInformation.CanRequestAds() || !config.AdMob("reward") ||
                config.Unit("reward_id_admob") != unit)
            {
                ad?.Destroy();
                return;
            }
            if (error != null || ad == null)
            {
                Debug.LogWarning("AdMob test reward: " + error);
                return;
            }
            reward = ad;
        }));
    }

    internal bool TryShowReward(System.Action earned)
    {
        if (PantryIap.StoreBusy)
            return false;
        if (!Application.isMobilePlatform)
        {
            earned();
            return true;
        }
        if (showingReward || showingFullscreen || !ConsentInformation.CanRequestAds() || reward?.CanShowAd() != true)
            return false;
        var ad = reward;
        reward = null;
        showingReward = true;
        banner?.Hide();
        ClearPopupAd();
        void Finish()
        {
            ad.Destroy();
            if (this == null)
                return;
            showingReward = false;
            DestroyBanner();
            nextBanner = nextReward = 0;
        }
        ad.OnAdFullScreenContentClosed += () => OnMain(Finish);
        ad.OnAdFullScreenContentFailed += _ => OnMain(Finish);
        ad.Show(_ => OnMain(() => { if (this != null && isActiveAndEnabled) earned(); }));
        return true;
    }

    private static void OnMain(System.Action action)
    {
        MobileAdsEventExecutor.ExecuteInUpdate(action);
    }

    private void UpdatePurchaseSuppression()
    {
        bool blocked = AutomaticAdsBlocked;
        if (automaticAdsSuppressed == blocked)
            return;
        automaticAdsSuppressed = blocked;
        DestroyBanner();
        DisposePlacements();
        launchPending = resumePending = collapsePending = popupVisible = false;
        // Returning from checkout must not immediately trigger an automatic ad.
        lastInter = lastOpen = Time.unscaledTime;
        nextBanner = nextOpen = nextLevel = nextBreak = 0;
    }

    private void DestroyBanner()
    {
        banner?.Destroy();
        banner = null;
        collapseExpires = 0;
        bannerHeight = 0;
    }

    private void OnDestroy()
    {
        DestroyBanner();
        reward?.Destroy();
        DisposePlacements();
    }
}
