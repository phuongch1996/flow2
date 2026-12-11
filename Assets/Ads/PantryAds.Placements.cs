using System;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

public sealed partial class PantryAds
{
    private PantryGameplay game;
    private AppOpenAd openAd;
    private InterstitialAd levelAd;
    private InterstitialAd breakAd;
    private BannerView mrec;
    private NativeOverlayAd native;
    private int generation, popupGeneration, launches;
    private float started, lastOpen = float.NegativeInfinity, lastInter, lastCollapse;
    private float nextOpen, nextLevel, nextBreak, openLoaded, openDeadline, appPausedAt;
    private bool showingFullscreen, launchPending, resumePending, suppressResume, collapsePending, popupAttempted;
    private bool popupVisible;
    private bool Online => Application.internetReachability != NetworkReachability.NotReachable;
    private bool Ready => !AutomaticAdsBlocked && initialized && Online && !showingFullscreen && !showingReward && ConsentInformation.CanRequestAds();
    internal bool WaitingForOpenAd => !AutomaticAdsBlocked && config != null && Online && launchPending &&
        config.AdMob("aoa") && config.Flag("aoa_show") && OpenEligible && Time.unscaledTime < openDeadline;
    private bool OpenEligible => launches >= config.Number("aoa_open_count") &&
        game.AdsLevel >= config.Number("aoa_start_level");

    private void RecordLaunch()
    {
        game = GetComponent<PantryGameplay>();
        const string key = "pantry_admob_launch_count";
        launches = PlayerPrefs.GetInt(key) + 1;
        PlayerPrefs.SetInt(key, launches);
        PlayerPrefs.Save();
        started = lastInter = lastCollapse = Time.unscaledTime;
        launchPending = true;
        openDeadline = started + 6f;
    }

    private void OnApplicationPause(bool paused)
    {
        if (config == null) return;
        if (paused)
        {
            appPausedAt = Time.unscaledTime;
            suppressResume = AutomaticAdsBlocked || showingReward || showingFullscreen || WaitingForOpenAd;
        }
        else if (appPausedAt > 0 && !suppressResume && !AutomaticAdsBlocked)
        {
            resumePending = true;
            openDeadline = Time.unscaledTime + 2f;
        }
    }

    private void UpdatePlacements()
    {
        if (!Ready) return;
        float now = Time.unscaledTime;
        if (now >= openDeadline) launchPending = resumePending = false;
        if (config.AdMob("aoa") && OpenEligible && (config.Flag("aoa_show") || config.Flag("aoa_resume_game_show")))
        {
            if (openAd != null && now - openLoaded >= 14400)
            {
                openAd.Destroy();
                openAd = null;
            }
            if (openAd == null && now >= nextOpen) LoadOpen();
            if (openAd?.CanShowAd() == true && now - lastOpen >= config.Number("aoa_duration") &&
                ((launchPending && config.Flag("aoa_show")) || (resumePending && config.Flag("aoa_resume_game_show"))))
            {
                var ad = openAd;
                openAd = null;
                launchPending = resumePending = false;
                lastOpen = now;
                ShowFullscreen(ad.Destroy, finish =>
                {
                    ad.OnAdFullScreenContentClosed += finish;
                    ad.OnAdFullScreenContentFailed += _ => finish();
                    ad.Show();
                });
                return;
            }
        }

        if (config.AdMob("inter") && game.AdsLevel >= config.Number("inter_start_level"))
        {
            if (config.Flag("inter_shown_on_level_end") && levelAd == null && now >= nextLevel) LoadInter(false);
            int interval = config.Number("inter_ad_break_time");
            if (interval > 0 && breakAd == null && now >= nextBreak) LoadInter(true);
            if (interval > 0 && game.AdsAtHome && now - lastInter >= interval && ShowInter(true)) return;
        }

        bool popup = game.AdsPopup || WaitingForOpenAd;
        if (popupVisible != popup)
        {
            ClearPopupAd();
            popupVisible = popup;
            QueueCollapse();
        }
        if (popup && !popupAttempted && (config.Flag("mrec_show") || config.Flag("native_show")))
            LoadPopup();
    }

    internal void LevelTransition(int level)
    {
        if (config == null || AutomaticAdsBlocked) return;
        QueueCollapse();
        int start = config.Number("inter_start_level");
        if (!Ready || !config.AdMob("inter") || level < start) return;
        int range = Mathf.Max(1, config.Number("inter_level_range"));
        if (config.Flag("inter_shown_on_level_end") && (level - start) % range == 0 && ShowInter(false)) return;
        int interval = config.Number("inter_ad_break_time");
        if (interval > 0 && Time.unscaledTime - lastInter >= interval) ShowInter(true);
    }

    private void QueueCollapse()
    {
        if (AutomaticAdsBlocked || !config.Flag("collapse_show") || game.AdsLevel < config.Number("collapse_start_level") ||
            Time.unscaledTime - lastCollapse < config.Number("collapse_duration")) return;
        collapsePending = true;
        nextBanner = 0;
        DestroyBanner();
    }

    private void LoadOpen()
    {
        if (AutomaticAdsBlocked) return;
        nextOpen = Time.unscaledTime + 30;
        string unit = config.Unit("aoa_id_admob");
        if (unit.Length == 0) return;
        int version = generation;
        AppOpenAd.Load(unit, new AdRequest(), (ad, error) => OnMain(() =>
        {
            if (this == null || AutomaticAdsBlocked || version != generation || error != null) { ad?.Destroy(); return; }
            openAd = ad;
            openLoaded = Time.unscaledTime;
        }));
    }

    private void LoadInter(bool adBreak)
    {
        if (AutomaticAdsBlocked) return;
        if (adBreak) nextBreak = Time.unscaledTime + 30;
        else nextLevel = Time.unscaledTime + 30;
        string unit = config.Unit(adBreak ? "inter_ad_break_id_admob" : "inter_id_admob");
        if (unit.Length == 0) return;
        int version = generation;
        InterstitialAd.Load(unit, new AdRequest(), (ad, error) => OnMain(() =>
        {
            if (this == null || AutomaticAdsBlocked || version != generation || error != null) { ad?.Destroy(); return; }
            if (adBreak) breakAd = ad;
            else levelAd = ad;
        }));
    }

    private bool ShowInter(bool adBreak)
    {
        if (!Ready) return false;
        float now = Time.unscaledTime;
        var ad = adBreak ? breakAd : levelAd;
        if (now - started < config.Number("inter_first_show") ||
            now - lastInter < config.Number("inter_duration") || ad?.CanShowAd() != true) return false;
        if (adBreak) breakAd = null;
        else levelAd = null;
        lastInter = now;
        ShowFullscreen(ad.Destroy, finish =>
        {
            ad.OnAdFullScreenContentClosed += finish;
            ad.OnAdFullScreenContentFailed += _ => finish();
            ad.Show();
        });
        return true;
    }

    private void ShowFullscreen(Action destroy, Action<Action> show)
    {
        if (AutomaticAdsBlocked)
        {
            destroy();
            return;
        }
        showingFullscreen = true;
        banner?.Hide();
        ClearPopupAd();
        bool finished = false;
        show(() => OnMain(() =>
        {
            if (finished) return;
            finished = true;
            destroy();
            if (this == null) return;
            showingFullscreen = resumePending = false;
            DestroyBanner();
            nextBanner = 0;
        }));
    }

    private float PopupHeight => 250 * Mathf.Max(1, MobileAds.Utils.GetDeviceScale());

    internal Rect ReservePopupAdSpace(Rect area)
    {
        if (AutomaticAdsBlocked) return area;
        float bottom = Mathf.Max(area.yMin, Screen.safeArea.yMin + bannerHeight);
        area.yMin = Mathf.Min(area.yMax, bottom);
        if (!popupVisible || (mrec == null && native == null)) return area;
        return Rect.MinMaxRect(area.xMin, area.yMin, area.xMax, Mathf.Max(area.yMin, area.yMax - PopupHeight));
    }

    private void LoadPopup()
    {
        if (!Ready) return;
        popupAttempted = true;
        if (MobileAds.Utils.GetDeviceSafeWidth() < 320 || Screen.safeArea.height - PopupHeight < Screen.height * .55f)
            return;
        string unit = config.Unit("mrec_id");
        if (!config.Flag("mrec_show") || unit.Length == 0)
        {
            LoadNative();
            return;
        }
        var ad = new BannerView(unit, AdSize.MediumRectangle, AdPosition.Top);
        mrec = ad;
        ad.Hide();
        ad.OnBannerAdLoaded += () => OnMain(() =>
        {
            if (this != null && mrec == ad && Ready && (game.AdsPopup || WaitingForOpenAd)) ad.Show();
        });
        ad.OnBannerAdLoadFailed += _ => OnMain(() =>
        {
            if (this == null || mrec != ad) return;
            ad.Destroy();
            mrec = null;
            LoadNative();
        });
        ad.LoadAd(new AdRequest());
    }

    private void LoadNative()
    {
        if (!Ready) return;
        string unit = config.Unit("native_id");
        if (!config.Flag("native_show") || unit.Length == 0) return;
        int version = popupGeneration;
        NativeOverlayAd.Load(unit, new AdRequest(), new NativeAdOptions(), (ad, error) => OnMain(() =>
        {
            if (this == null || version != popupGeneration || !Ready ||
                (!game.AdsPopup && !WaitingForOpenAd) || error != null || ad == null)
            {
                ad?.Destroy();
                return;
            }
            native = ad;
            native.RenderTemplate(new NativeTemplateStyle { TemplateId = NativeTemplateId.Medium },
                AdSize.MediumRectangle, AdPosition.Top);
            native.Show();
        }));
    }

    private void ClearPopupAd()
    {
        popupGeneration++;
        mrec?.Destroy();
        native?.Destroy();
        mrec = null;
        native = null;
        popupAttempted = false;
    }

    private void RefreshPlacements()
    {
        DestroyBanner();
        reward?.Destroy();
        reward = null;
        DisposePlacements();
        nextBanner = nextReward = nextOpen = nextLevel = nextBreak = 0;
        collapsePending = false;
    }

    private void DisposePlacements()
    {
        generation++;
        openAd?.Destroy();
        levelAd?.Destroy();
        breakAd?.Destroy();
        openAd = null;
        levelAd = breakAd = null;
        ClearPopupAd();
    }
}
