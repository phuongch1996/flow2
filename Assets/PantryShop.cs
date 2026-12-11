using UnityEngine;

public sealed partial class PantryGameplay
{
    private bool goldShopOpen;

    private void OpenGoldShop()
    {
        GUI.FocusControl(null);
        PantryIap.EnsureInitialized();
        goldShopOpen = true;
    }

    private void DrawGoldShop()
    {
        DimScreen();
        var panel = new Rect(24, 110, 352, 528);
        DrawPopupSurface(panel);
        PaintArt(new Rect(106, 91, 188, 64), "Shop/title", scaleMode: ScaleMode.ScaleToFit);
        if (PopupCloseButton(panel, "Close shop"))
        {
            goldShopOpen = false;
            return;
        }
        DrawGold(new Rect(141, 163, 118, 40));
        DrawShopOffer(new Rect(44, 220, 312, 145), true);
        DrawShopOffer(new Rect(44, 383, 312, 145), false);
        var store = PantryIap.Instance;
        var retry = store != null && store.CanRetry;
        var wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && store != null && store.Ready && !store.Busy;
        var restoreBounds = retry ? new Rect(44, 539, 190, 36) : new Rect(95, 539, 210, 36);
        if (ArtButton(restoreBounds, "green", "Restore previous purchases", "Restore", 16))
            store.RestorePurchases();
        GUI.enabled = wasEnabled && retry && !store.Busy;
        if (retry && ArtButton(new Rect(241, 539, 115, 36), "orange", "Reconnect to store", "Try Again", 16))
            store.RetryConnection();
        GUI.enabled = wasEnabled;
        ArtText(new Rect(43, 581, 314, 43), store?.Message ?? "Connecting to store...", 14, Cocoa);
    }

    private void DrawShopOffer(Rect card, bool noAds)
    {
        if (Event.current.type == EventType.Repaint)
        {
            PaintPopupLayer(card, new Color32(155, 105, 60, 255), 14);
            PaintPopupLayer(new Rect(card.x + 2, card.y + 2, card.width - 4, card.height - 5),
                new Color32(255, 237, 197, 255), 12);
        }
        PaintArt(new Rect(card.x + 9, card.y + 24, 104, 104),
            noAds ? "Shop/noAds" : "Shop/gold1000", scaleMode: ScaleMode.ScaleToFit);
        ArtText(new Rect(card.x + 117, card.y + 9, 183, 30), noAds ? "No Ads" : "1,000 Gold", 25, Cocoa);
        ArtText(new Rect(card.x + 117, card.y + 43, 183, 38),
            noAds ? "Remove automatic ads\nReward videos stay optional" : "Add 1,000 gold", 14, Cocoa);
        var store = PantryIap.Instance;
        var id = noAds ? PantryIap.NoAdsId : PantryIap.Gold1000Id;
        var owned = noAds && PantryIap.NoAds;
        var label = owned ? "Owned" : store?.PriceLabel(id) ?? "Loading...";
        var wasEnabled = GUI.enabled;
        GUI.enabled = wasEnabled && !owned && store != null && store.CanBuy(id);
        if (ArtButton(new Rect(card.x + 127, card.y + 88, 163, 45), "green",
            noAds ? "Buy No Ads" : "Buy 1000 gold", label, 19))
            store.Buy(id);
        GUI.enabled = wasEnabled;
    }
}
