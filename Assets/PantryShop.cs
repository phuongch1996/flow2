using UnityEngine;

public sealed partial class PantryGameplay
{
    private bool goldShopOpen;
    private string shopMessage;

    private void OpenGoldShop()
    {
        GUI.FocusControl(null);
        shopMessage = null;
        goldShopOpen = true;
    }

    private void DrawGoldShop()
    {
        DimScreen();
        var panel = new Rect(24, 110, 352, 492);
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
        if (!string.IsNullOrEmpty(shopMessage))
            ArtText(new Rect(43, 544, 314, 40), shopMessage, 14, Cocoa);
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
            noAds ? "Remove banner ads\nReward videos stay optional" : "Add 1,000 gold", 14, Cocoa);
        if (ArtButton(new Rect(card.x + 127, card.y + 88, 163, 45), "green",
            noAds ? "Buy No Ads" : "Buy 1000 gold", "Coming soon", 19))
            shopMessage = "Purchases are not available yet.";
    }
}
