using UnityEngine;

public sealed partial class PantryGameplay
{
    private const string ProfileNameKey = "Pantry.Profile.Name";
    private const string ProfileAvatarKey = "Pantry.Profile.Avatar";
    private const string ProfileNameControl = "ProfileDisplayName";
    private const int ProfileNameLimit = 20;
    private const int GeneratedPilotIdLength = 7;

    // The saved avatar is a zero-based slot in this order.
    private static readonly string[] ProfileAvatars = { "Yellow", "Pink", "Blue", "Green", "Orange", "Purple", "Indigo", "Red" };
    private static readonly Texture2D[] ProfilePortraits = new Texture2D[ProfileAvatars.Length];
    private static Texture2D profileTray;
    private static Texture2D profilePencil;
    private static int SavedProfileAvatar =>
        Mathf.Clamp(PlayerPrefs.GetInt(ProfileAvatarKey, 0), 0, ProfileAvatars.Length - 1);
    private static string SavedProfileName => PlayerPrefs.GetString(ProfileNameKey);

    private static void InitializeProfileName()
    {
        var saved = SavedProfileName;
        if (!string.IsNullOrWhiteSpace(saved))
        {
            // Existing generated names used twelve random characters. Keep custom
            // names intact while shortening those legacy pilot labels by five.
            var prefix = "Pilot-";
            if (saved.StartsWith(prefix, System.StringComparison.Ordinal) &&
                saved.Length > prefix.Length + GeneratedPilotIdLength)
            {
                PlayerPrefs.SetString(ProfileNameKey, saved.Substring(0, prefix.Length + GeneratedPilotIdLength));
                PlayerPrefs.Save();
            }
            InitializeProfileAvatar(saved);
            return;
        }

        var pilotId = System.Guid.NewGuid().ToString("N").Substring(0, GeneratedPilotIdLength).ToUpperInvariant();
        var generatedName = "Pilot-" + pilotId;
        PlayerPrefs.SetString(ProfileNameKey, generatedName);
        InitializeProfileAvatar(generatedName);
        PlayerPrefs.Save();
    }

    private static void InitializeProfileAvatar(string seed)
    {
        if (PlayerPrefs.HasKey(ProfileAvatarKey))
            return;

        unchecked
        {
            uint hash = 2166136261u;
            foreach (var character in seed)
            {
                hash ^= character;
                hash *= 16777619u;
            }
            PlayerPrefs.SetInt(ProfileAvatarKey, (int)(hash % (uint)ProfileAvatars.Length));
        }
    }

    private bool profileOpen;
    private bool editingProfile;
    private bool focusProfileName;
    private int profileAvatarDraft;
    private string profileNameDraft;
    private TouchScreenKeyboard profileKeyboard;
    private bool previousHideInput;
    private static readonly Rect ProfileNamePill = new Rect(174, 222, 164, 48);
    private GUIStyle profileNameStyle;

    private void OpenPlayerInfo()
    {
        profileNameDraft = SavedProfileName;
        profileAvatarDraft = SavedProfileAvatar;
        profileOpen = true;
    }

    private void DrawPlayerInfo()
    {
        var input = Event.current;
        if (profileKeyboard != null)
        {
            profileNameDraft = profileKeyboard.text;
            if (profileKeyboard.status != TouchScreenKeyboard.Status.Visible)
                FinishProfileEditing();
        }
        if (editingProfile && input.type == EventType.MouseDown && !ProfileNamePill.Contains(input.mousePosition))
            FinishProfileEditing();
        if (editingProfile && input.type == EventType.KeyDown &&
            (input.keyCode == KeyCode.Return || input.keyCode == KeyCode.KeypadEnter))
        {
            FinishProfileEditing();
            input.Use();
        }
        if (Event.current.type == EventType.Repaint)
            Fill(screenBounds, new Color(0, 0, 0, .66f));
        DrawPopupSurface(new Rect(32, 159, 336, 450), sideInset: 15f, bottomInset: 27f);
        DrawPopupTitleBanner(new Rect(66, 110, 268, 78), "Profile", 44);
        if (ArtButton(new Rect(321, 140, 51, 51), "close", "Close profile"))
        {
            BackFromPlayerInfo();
            return;
        }

        DrawProfileAvatar(new Rect(68, 189, 94, 95), profileAvatarDraft);
        DrawProfileName();
        if (Event.current.type == EventType.Repaint)
            GUI.DrawTexture(new Rect(60, 297, 278, 263), profileTray ??= BuildProfileTray());

        for (var index = 0; index < ProfileAvatars.Length; index++)
        {
            var tile = new Rect(68 + index % 3 * 93, 307 + index / 3 * 84, 75, 75);
            var tooltip = "Select " + ProfileAvatars[index] + " pilot avatar";
            DrawProfileAvatar(PressedButtonArt(tile, tooltip, tile), index, index == profileAvatarDraft);
            if (AudioButton(tile, tooltip))
                profileAvatarDraft = index;
        }

        var interactive = GUI.enabled;
        GUI.enabled = interactive && profileKeyboard == null && !string.IsNullOrWhiteSpace(profileNameDraft);
        if (ArtButton(new Rect(133, 566, 134, 49), "green", "Save profile", "Save", 34, fitLabel: false) && SavePlayerInfo())
            BackFromPlayerInfo();
        GUI.enabled = interactive;
    }

    private void DrawProfileName()
    {
        var pill = ProfileNamePill;
        var nameField = new Rect(190, 222, 105, 44);
        var pencilButton = new Rect(296, 222, 42, 47);
        PaintArt(pill, "pill");
        profileNameStyle ??= MakeStyle(32, new Color32(135, 69, 14, 255), TextAnchor.MiddleLeft);
        profileNameStyle.clipping = TextClipping.Clip;
        var name = string.IsNullOrWhiteSpace(profileNameDraft) ? "Enter name" : profileNameDraft;
        profileNameStyle.fontSize = 32;
        var textWidth = profileNameStyle.CalcSize(new GUIContent(name)).x;
        if (textWidth > nameField.width)
            profileNameStyle.fontSize = Mathf.Max(9, Mathf.FloorToInt(32 * nameField.width / textWidth));
        if (profileKeyboard != null)
        {
            var cursor = profileKeyboard.canGetSelection ? profileKeyboard.selection.start : profileNameDraft.Length;
            cursor = Mathf.Clamp(cursor, 0, profileNameDraft.Length);
            var caretX = profileNameStyle.CalcSize(new GUIContent(profileNameDraft.Substring(0, cursor))).x;
            var offset = Mathf.Max(0, caretX + 2 - nameField.width);
            GUI.BeginGroup(nameField);
            GUI.Label(new Rect(-offset, 0, Mathf.Max(textWidth + 4, nameField.width), nameField.height), profileNameDraft, profileNameStyle);
            if (Event.current.type == EventType.Repaint && Mathf.Repeat(Time.unscaledTime, 1f) < .6f)
                Fill(new Rect(caretX - offset, (nameField.height - profileNameStyle.fontSize) / 2, 1.5f, profileNameStyle.fontSize), Color.black);
            GUI.EndGroup();
        }
        else if (editingProfile)
        {
            GUI.SetNextControlName(ProfileNameControl);
            var previousCursor = GUI.skin.settings.cursorColor;
            GUI.skin.settings.cursorColor = Color.black;
            profileNameDraft = GUI.TextField(nameField, profileNameDraft, ProfileNameLimit, profileNameStyle);
            GUI.skin.settings.cursorColor = previousCursor;
            if (focusProfileName && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl(ProfileNameControl);
                focusProfileName = false;
            }
        }
        else
        {
            GUI.Label(nameField, name, profileNameStyle);
        }

        var editTarget = editingProfile ? pencilButton : pill;
        const string tooltip = "Edit display name";
        var pencil = PressedButtonArt(editTarget, tooltip, new Rect(300, 229, 29, 29));
        if (Event.current.type == EventType.Repaint)
            GUI.DrawTexture(pencil, profilePencil ??= BuildProfilePencil());
        if (!AudioButton(editTarget, tooltip))
            return;

        if (editingProfile)
        {
            FinishProfileEditing();
            return;
        }
        if (TouchScreenKeyboard.isSupported)
        {
            previousHideInput = TouchScreenKeyboard.hideInput;
            TouchScreenKeyboard.hideInput = true;
            profileKeyboard = TouchScreenKeyboard.Open(profileNameDraft, TouchScreenKeyboardType.Default,
                false, false, false, false, "Display name", ProfileNameLimit);
            if (profileKeyboard == null)
                TouchScreenKeyboard.hideInput = previousHideInput;
        }
        editingProfile = true;
        focusProfileName = profileKeyboard == null;
    }

    private bool SavePlayerInfo()
    {
        var name = profileNameDraft.Trim();
        if (name.Length == 0 || name.Length > ProfileNameLimit)
            return false;

        PlayerPrefs.SetString(ProfileNameKey, name);
        PlayerPrefs.SetInt(ProfileAvatarKey, profileAvatarDraft);
        PlayerPrefs.Save();
        SyncLeaderboard();
        return true;
    }

    private void BackFromPlayerInfo()
    {
        FinishProfileEditing();
        profileOpen = false;
    }

    private void FinishProfileEditing()
    {
        if (profileKeyboard != null)
        {
            profileNameDraft = profileKeyboard.text;
            profileKeyboard.active = false;
            profileKeyboard = null;
            TouchScreenKeyboard.hideInput = previousHideInput;
        }
        editingProfile = false;
        focusProfileName = false;
        if (Event.current != null)
            GUI.FocusControl(null);
    }

    private static void DrawProfileAvatar(Rect bounds, int index, bool selected = false)
    {
        if (Event.current.type != EventType.Repaint)
            return;

        if (selected)
        {
            var ring = Rect.MinMaxRect(bounds.xMin - 2, bounds.yMin - 2, bounds.xMax + 2, bounds.yMax + 2);
            PaintPopupLayer(ring, new Color32(116, 255, 0, 255), 21f);
        }
        var portrait = ProfilePortraits[index] ??= Resources.Load<Texture2D>("PantryUI/Avatars/" + ProfileAvatars[index]);
        if (portrait != null)
            GUI.DrawTexture(bounds, portrait, ScaleMode.ScaleToFit, true);
    }

    private static Texture2D BuildProfileTray()
    {
        const int width = 278, height = 263;
        var pixels = new Color32[width * height];
        var edgeColor = new Color32(155, 105, 62, 255);
        var faceColor = new Color32(202, 145, 84, 255);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var dx = x + .5f - width * .5f;
            var dy = y + .5f - height * .5f;
            var edge = RoundedBrickDistance(dx, dy, width * .5f, height * .5f, 21);
            var inset = RoundedBrickDistance(dx, dy - 10f, width * .5f, height * .5f + 4f, 21);
            var color = Color.Lerp(edgeColor, faceColor, Mathf.SmoothStep(0f, 1f, (.5f - inset) / 10f));
            color.a = Mathf.Clamp01(.5f - edge);
            pixels[(height - 1 - y) * width + x] = color;
        }
        return MakeUiTexture("Profile avatar tray", width, height, pixels);
    }

    private static Texture2D BuildProfilePencil()
    {
        const int size = 64;
        var pixels = new Color32[size * size];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var page = Mathf.Abs(RoundedBrickDistance(x - 27, y - 36, 24, 24, 4)) - 1.7f;
            if (x > 38 && y < 25) page = size;
            var line1 = RoundedBrickDistance(x - 21, y - 29, 11, 1.7f, 1);
            var line2 = RoundedBrickDistance(x - 17, y - 36, 7, 1.7f, 1);

            // Along the pencil, the point is at zero and the cap is at the far end.
            var along = ((x - 28) - (y - 41)) * .7071f;
            var across = ((x - 28) + (y - 41)) * .7071f;
            var barrel = RoundedBrickDistance(along - 22, across, 15, 5, .6f);
            var cap = RoundedBrickDistance(along - 43, across, 4, 5, 2);
            var tip = Mathf.Max(-along, Mathf.Max(along - 7, Mathf.Abs(across) - along * .7f));
            var distance = Mathf.Min(Mathf.Min(page, Mathf.Min(line1, line2)), Mathf.Min(tip, Mathf.Min(barrel, cap)));
            pixels[(size - 1 - y) * size + x] = new Color32(147, 80, 27,
                (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(.5f - distance)));
        }
        return MakeUiTexture("Profile edit pencil", size, size, pixels);
    }
}
