using UnityEngine;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using GoogleMobileAds.Ump.Api;

public sealed class PantryAds : MonoBehaviour
{
    internal const float BottomFraction = 0.11f;
#if UNITY_IOS
    private const string AdaptiveId = "ca-app-pub-3940256099942544/2435281174";
    private const string FixedId = "ca-app-pub-3940256099942544/2934735716";
    private const string RewardId = "ca-app-pub-3940256099942544/1712485313";
#else
    private const string AdaptiveId = "ca-app-pub-3940256099942544/9214589741";
    private const string FixedId = "ca-app-pub-3940256099942544/6300978111";
    private const string RewardId = "ca-app-pub-3940256099942544/5224354917";
#endif

    private BannerView banner;
    private RewardedAd reward;
    private bool initialized;
    private bool showingReward;
    private float nextBanner;
    private float nextReward;
    private Vector2Int bannerScreen;
    private Rect bannerSafeArea;

    internal static Rect ContentArea(Rect safeArea, int screenHeight)
    {
        var bottom = Mathf.Max(safeArea.yMin, Mathf.Ceil(screenHeight * BottomFraction));
        return Rect.MinMaxRect(safeArea.xMin, Mathf.Min(bottom, safeArea.yMax), safeArea.xMax, safeArea.yMax);
    }

    private void Start()
    {
        if (!Application.isMobilePlatform)
            return;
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
        if (!initialized || showingReward)
            return;
        if (!ConsentInformation.CanRequestAds())
        {
            DestroyBanner();
            return;
        }

        var screen = new Vector2Int(Screen.width, Screen.height);
        if (screen != bannerScreen || Screen.safeArea != bannerSafeArea)
        {
            DestroyBanner();
            bannerScreen = screen;
            bannerSafeArea = Screen.safeArea;
            nextBanner = 0;
        }
        if (banner == null && Time.unscaledTime >= nextBanner)
            LoadBanner();
        if (reward == null && Time.unscaledTime >= nextReward)
            LoadReward();
    }

    private void LoadBanner()
    {
        nextBanner = Time.unscaledTime + 30f;
        var width = MobileAds.Utils.GetDeviceSafeWidth();
        if (width < 320)
            return;
        var scale = Mathf.Max(1, MobileAds.Utils.GetDeviceScale());
        var available = ContentArea(Screen.safeArea, Screen.height).yMin - Screen.safeArea.yMin;
        var size = AdSize.GetCurrentOrientationAnchoredAdaptiveBannerAdSizeWithWidth(width);
        var adaptive = size != null && size.Height > 0 && size.Height * scale <= available;
        if (!adaptive)
            size = AdSize.Banner;
        if (size.Height * scale > available)
            return;

        var ad = new BannerView(adaptive ? AdaptiveId : FixedId, size, AdPosition.Bottom);
        banner = ad;
        ad.Hide();
        ad.OnBannerAdLoaded += () => OnMain(() =>
        {
            if (this != null && banner == ad && !showingReward && ConsentInformation.CanRequestAds())
                ad.Show();
        });
        ad.OnBannerAdLoadFailed += error => OnMain(() =>
        {
            if (this == null || banner != ad)
                return;
            Debug.LogWarning("AdMob test banner: " + error);
            DestroyBanner();
        });
        ad.LoadAd(new AdRequest());
    }

    private void LoadReward()
    {
        nextReward = Time.unscaledTime + 30f;
        RewardedAd.Load(RewardId, new AdRequest(), (ad, error) => OnMain(() =>
        {
            if (this == null || !ConsentInformation.CanRequestAds())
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
        if (!Application.isMobilePlatform)
        {
            earned();
            return true;
        }
        if (showingReward || !ConsentInformation.CanRequestAds() || reward?.CanShowAd() != true)
            return false;
        var ad = reward;
        reward = null;
        showingReward = true;
        banner?.Hide();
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

    private void DestroyBanner()
    {
        banner?.Destroy();
        banner = null;
    }

    private void OnDestroy()
    {
        DestroyBanner();
        reward?.Destroy();
    }
}
