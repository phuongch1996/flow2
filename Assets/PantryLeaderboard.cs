using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Leaderboards;
using Unity.Services.Leaderboards.Exceptions;
using Unity.Services.Leaderboards.Models;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const string CampaignLeaderboardId = "pixel-pantry-campaign-all-time";
    private const string RankedCampaignLevelKey = "Pantry.Campaign.HighestRankedLevel";
    private const int RankingPageSize = 50;
    private const float RankingRowPitch = 59f;
    private const float RankingRowHeight = 54f;
    private static readonly SemaphoreSlim LeaderboardRequests = new SemaphoreSlim(1);
    private static readonly (Color32 Rim, Color32 Face, Color32 Medal, Color32 Ribbon)[] RankingMedals =
    {
        (new Color32(188, 119, 29, 255), new Color32(255, 231, 155, 255),
            new Color32(255, 204, 65, 255), new Color32(217, 81, 50, 255)),
        (new Color32(110, 127, 157, 255), new Color32(226, 235, 250, 255),
            new Color32(204, 220, 240, 255), new Color32(71, 111, 188, 255)),
        (new Color32(166, 87, 52, 255), new Color32(255, 219, 188, 255),
            new Color32(229, 151, 100, 255), new Color32(158, 79, 124, 255))
    };

    private bool leaderboardOpen;
    private bool leaderboardLoading;
    private string leaderboardError;
    private int leaderboardRetryOffset;
    private int leaderboardNextOffset;
    private int leaderboardTotal;
    private int? leaderboardPlayerRank;
    private readonly List<RankedPilot> leaderboardRows = new List<RankedPilot>();
    private readonly HashSet<string> rankedPlayerIds = new HashSet<string>();
    private float leaderboardScroll;
    private float leaderboardDragY;
    private int leaderboardDragControl;
    private (string playerId, int level, string name, int avatar) lastLeaderboardSubmission;
    private GUIStyle rankedPilotNameStyle;

    [Serializable]
    private sealed class RankedPilotProfile
    {
        public string name;
        public int avatar;
    }

    private readonly struct RankedPilot
    {
        public readonly int Rank;
        public readonly int Level;
        public readonly bool IsLocalPlayer;
        public readonly RankedPilotProfile Profile;

        public RankedPilot(LeaderboardEntry entry, string playerId)
        {
            Rank = entry.Rank + 1;
            Level = (int)entry.Score;
            IsLocalPlayer = entry.PlayerId == playerId;
            try
            {
                Profile = string.IsNullOrEmpty(entry.Metadata) ? null :
                    JsonUtility.FromJson<RankedPilotProfile>(entry.Metadata);
            }
            catch (ArgumentException)
            {
                Profile = null;
            }
        }
    }

    private static int RankedCampaignLevel => PlayerPrefs.GetInt(RankedCampaignLevelKey, 0);

    private void InitializeLeaderboard()
    {
        if (!PlayerPrefs.HasKey(RankedCampaignLevelKey))
        {
            // Older saves stored the next unlocked level.
            PlayerPrefs.SetInt(RankedCampaignLevelKey, SavedLevel(false) - 1);
            PlayerPrefs.Save();
        }
        SyncLeaderboard();
    }

    private bool RecordRankedCompletion()
    {
        // The test level picker can jump ahead of the player's Campaign progress.
        if (level != RankedCampaignLevel + 1)
            return false;
        PlayerPrefs.SetInt(RankedCampaignLevelKey, level);
        return true;
    }

    private void SyncLeaderboard()
    {
        if (Application.isPlaying && !string.IsNullOrEmpty(Application.cloudProjectId) && RankedCampaignLevel > 0)
            _ = UpdateLeaderboardAsync();
    }

    private void OpenLeaderboard()
    {
        leaderboardOpen = true;
        if (leaderboardLoading)
            return;
        leaderboardRows.Clear();
        rankedPlayerIds.Clear();
        leaderboardPlayerRank = null;
        leaderboardNextOffset = 0;
        leaderboardTotal = 0;
        leaderboardScroll = 0f;
        _ = UpdateLeaderboardAsync(0);
    }

    private void CloseLeaderboard()
    {
        leaderboardOpen = false;
        if (leaderboardDragControl != 0 && GUIUtility.hotControl == leaderboardDragControl)
            GUIUtility.hotControl = 0;
        leaderboardDragControl = 0;
    }

    private async Task UpdateLeaderboardAsync(int? offset = null)
    {
        if (offset.HasValue)
        {
            if (leaderboardLoading)
                return;
            leaderboardLoading = true;
            leaderboardError = null;
            leaderboardRetryOffset = offset.Value;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var cancellation = timeout.Token;
        var entered = false;
        try
        {
            if (string.IsNullOrEmpty(Application.cloudProjectId))
            {
                if (offset.HasValue) leaderboardError = "Online rankings are being set up.";
                return;
            }

            await LeaderboardRequests.WaitAsync(cancellation);
            entered = true;
            if (!this || ClearingLocalData)
                return;
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await AwaitLeaderboardRequest(UnityServices.InitializeAsync(), cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (!AuthenticationService.Instance.IsSignedIn)
                await AwaitLeaderboardRequest(AuthenticationService.Instance.SignInAnonymouslyAsync(), cancellation);
            if (!this || ClearingLocalData)
                return;

            var playerId = AuthenticationService.Instance.PlayerId;
            if (!offset.HasValue || offset.Value == 0)
            {
                try
                {
                    await SubmitCampaignScoreAsync(playerId, cancellation);
                }
                catch (Exception error) when (offset.HasValue && !cancellation.IsCancellationRequested)
                {
                    Debug.LogWarning("Campaign score could not sync. " + error.Message);
                }
            }

            if (!offset.HasValue || !this || ClearingLocalData)
                return;

            var page = await FetchRankingPageAsync(offset.Value, cancellation);

            var playerEntry = page.Results.Find(entry => entry.PlayerId == playerId);
            if (offset.Value == 0 && playerEntry == null)
            {
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    playerEntry = await AwaitLeaderboardRequest(
                        LeaderboardsService.Instance.GetPlayerScoreAsync(CampaignLeaderboardId), cancellation);
                }
                catch (LeaderboardsException error) when (error.Reason == LeaderboardsExceptionReason.EntryNotFound ||
                    error.Reason == LeaderboardsExceptionReason.ScoreSubmissionRequired)
                {
                    // A player can browse the rankings before submitting their first score.
                }
                catch (Exception error) when (!cancellation.IsCancellationRequested)
                {
                    Debug.LogWarning("Campaign player rank could not load. " + error.Message);
                }
            }

            if (!this || ClearingLocalData)
                return;
            ApplyRankingPage(page, playerId, playerEntry, replace: offset.Value == 0);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            if (this && offset.HasValue)
                leaderboardError = "Connection timed out. Tap Refresh to retry.";
        }
        catch (Exception error)
        {
            if (this && offset.HasValue)
                leaderboardError = "Could not load rankings. Tap Refresh to retry.";
            Debug.LogWarning("Campaign leaderboard. " + error.Message);
        }
        finally
        {
            timeout.Cancel();
            if (entered) LeaderboardRequests.Release();
            if (offset.HasValue) leaderboardLoading = false;
        }
    }

    private void ApplyRankingPage(LeaderboardScoresPage page, string playerId, LeaderboardEntry playerEntry, bool replace)
    {
        if (replace)
        {
            leaderboardRows.Clear();
            rankedPlayerIds.Clear();
            leaderboardPlayerRank = null;
            leaderboardScroll = 0f;
        }
        if (playerEntry != null)
            leaderboardPlayerRank = playerEntry.Rank + 1;

        foreach (var entry in page.Results)
            if (rankedPlayerIds.Add(entry.PlayerId))
                leaderboardRows.Add(new RankedPilot(entry, playerId));
        leaderboardTotal = page.Total;
        leaderboardNextOffset = page.Results.Count == 0 ? page.Total : page.Offset + page.Results.Count;
    }

    private async Task SubmitCampaignScoreAsync(string playerId, CancellationToken cancellation)
    {
        var snapshot = (playerId, level: RankedCampaignLevel,
            name: SavedProfileName, avatar: SavedProfileAvatar);
        if (snapshot.level <= 0 || snapshot == lastLeaderboardSubmission)
            return;
        cancellation.ThrowIfCancellationRequested();
        await AwaitLeaderboardRequest(LeaderboardsService.Instance.AddPlayerScoreAsync(CampaignLeaderboardId,
            snapshot.level, new AddPlayerScoreOptions
            {
                Metadata = new RankedPilotProfile { name = snapshot.name, avatar = snapshot.avatar }
            }), cancellation);
        lastLeaderboardSubmission = snapshot;
    }

    private static Task<LeaderboardScoresPage> FetchRankingPageAsync(int offset, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        return AwaitLeaderboardRequest(LeaderboardsService.Instance.GetScoresAsync(CampaignLeaderboardId,
            new GetScoresOptions { Offset = offset, Limit = RankingPageSize, IncludeMetadata = true }), cancellation);
    }

    private static async Task AwaitLeaderboardRequest(Task request, CancellationToken cancellation)
    {
        if (await Task.WhenAny(request, Task.Delay(Timeout.Infinite, cancellation)) != request)
        {
            // A request can still fault after the SDK call stops being awaited.
            _ = request.ContinueWith(failed => { _ = failed.Exception; }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            cancellation.ThrowIfCancellationRequested();
        }
        await request;
    }

    private static async Task<T> AwaitLeaderboardRequest<T>(Task<T> request, CancellationToken cancellation)
    {
        await AwaitLeaderboardRequest((Task)request, cancellation);
        return await request;
    }

    private static readonly Color RankInk = new Color32(29, 40, 99, 255);

    private void DrawLeaderboard()
    {
        DimScreen();
        var panel = new Rect(14, 49, 372, 610);
        if (Event.current.type == EventType.Repaint)
        {
            DrawArtShadow(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, 25);
            DrawPassGradient(panel, new Color32(169, 239, 255, 255), new Color32(76, 108, 224, 255), 25);
            PaintPopupLayer(new Rect(18, 53, 364, 601), new Color32(21, 26, 88, 255), 21);
            PaintArt(new Rect(20, 85, 360, 198), "homeSpace", uv: new Rect(0, .725f, 1, .275f));
            if (driftingStars == null) driftingStars = CreateDriftingStars();
            GUI.DrawTextureWithTexCoords(new Rect(20, 94, 360, 185), driftingStars, new Rect(0, 0, 1.5f, .77f));
            DrawPassGradient(new Rect(18, 53, 364, 50), new Color32(78, 161, 255, 255),
                new Color32(57, 63, 197, 255), 19);
            ArtText(new Rect(43, 56, 314, 43), "Leaderboard", 30, Color.white, RankInk);
            DrawRankingSparkle(new Vector2(61, 77), 6, PassGold);
            DrawRankingSparkle(new Vector2(339, 77), 6, PassGold);
            Fill(new Rect(20, 279, 360, 4), PassRim);
        }
        if (PopupCloseButton(panel, "Close leaderboard"))
        {
            CloseLeaderboard();
            return;
        }

        if (leaderboardRows.Count == 0)
        {
            var status = leaderboardLoading ? "Loading rankings..." : leaderboardError ?? "No scores yet.";
            ArtText(new Rect(28, 335, 344, 42), status, 15, Color.white);
        }
        else
        {
            int podium = 0;
            while (podium < leaderboardRows.Count && leaderboardRows[podium].Rank is >= 1 and <= 3)
            {
                DrawPodiumPilot(leaderboardRows[podium]);
                podium++;
            }
            DrawLeaderboardList(new Rect(26, 304, 348, 278), podium);
        }

        DrawPassGradient(new Rect(25, 590, 350, 56), new Color32(65, 93, 190, 255), RankInk, 15);
        var myRank = leaderboardPlayerRank.HasValue ? "#" + leaderboardPlayerRank.Value : "-";
        DrawProfileAvatar(new Rect(31, 595, 46, 46), SavedProfileAvatar);
        ArtText(new Rect(80, 592, 90, 22), "Your rank", 14, new Color32(233, 240, 255, 255));
        ArtText(new Rect(80, 611, 90, 30), myRank, 19, PassGold);
        ArtText(new Rect(171, 592, 88, 22), "Level", 14, new Color32(233, 240, 255, 255));
        ArtText(new Rect(171, 611, 88, 30), RankedCampaignLevel.ToString(), 19, Color.white);
        var interactive = GUI.enabled;
        GUI.enabled = interactive && !leaderboardLoading;
        var retry = leaderboardError != null;
        if (ArtButton(new Rect(264, 597, 104, 42), "green", "Refresh rankings", retry ? "Retry" : "Refresh", 16))
            _ = UpdateLeaderboardAsync(retry ? leaderboardRetryOffset : 0);
        GUI.enabled = interactive;
    }

    private void DrawLeaderboardList(Rect viewport, int podium)
    {
        var hasMore = leaderboardNextOffset < leaderboardTotal;
        var count = leaderboardRows.Count - podium;
        var rowsHeight = count * RankingRowPitch;
        var contentHeight = rowsHeight + (hasMore ? 30f : 0f);
        var maxScroll = Mathf.Max(0f, contentHeight - viewport.height);
        var input = Event.current;
        var control = GUIUtility.GetControlID(FocusType.Passive, viewport);
        switch (input.GetTypeForControl(control))
        {
            case EventType.MouseDown when GUI.enabled && maxScroll > 0f && input.button == 0 &&
                viewport.Contains(input.mousePosition):
                leaderboardDragControl = GUIUtility.hotControl = control;
                leaderboardDragY = input.mousePosition.y;
                input.Use();
                break;
            case EventType.MouseDrag when GUIUtility.hotControl == control:
                leaderboardScroll += leaderboardDragY - input.mousePosition.y;
                leaderboardDragY = input.mousePosition.y;
                input.Use();
                break;
            case EventType.MouseUp when GUIUtility.hotControl == control:
                leaderboardDragControl = GUIUtility.hotControl = 0;
                input.Use();
                break;
            case EventType.ScrollWheel when GUI.enabled && viewport.Contains(input.mousePosition):
                leaderboardScroll += input.delta.y * 22f;
                input.Use();
                break;
        }

        leaderboardScroll = Mathf.Clamp(leaderboardScroll, 0f, maxScroll);
        if (input.type != EventType.Repaint)
            return;
        var first = Mathf.FloorToInt(leaderboardScroll / RankingRowPitch);
        var last = Mathf.Min(count, Mathf.CeilToInt((leaderboardScroll + viewport.height) / RankingRowPitch));
        GUI.BeginGroup(viewport);
        for (var index = first; index < last; index++)
            DrawRankedPilot(leaderboardRows[index + podium], new Rect(0, 2f + index * RankingRowPitch - leaderboardScroll,
                viewport.width - (maxScroll > 0 ? 8f : 0f), RankingRowHeight));
        if (hasMore && (leaderboardLoading || leaderboardError != null))
            ArtText(new Rect(0, rowsHeight - leaderboardScroll, viewport.width - 8f, 28f),
                leaderboardError == null ? "Loading more..." : "Could not load more ranks.", 14, Color.white);
        GUI.EndGroup();

        if (maxScroll > 0f)
        {
            var thumbHeight = Mathf.Clamp(viewport.height * viewport.height / contentHeight, 24f, viewport.height);
            var thumbTop = viewport.y + (viewport.height - thumbHeight) * (leaderboardScroll / maxScroll);
            PaintPopupLayer(new Rect(viewport.xMax - 4, viewport.y, 4, viewport.height), RankInk, 2);
            PaintPopupLayer(new Rect(viewport.xMax - 4, thumbTop, 4, thumbHeight), new Color32(135, 218, 255, 255), 2);
        }

        if (hasMore && last >= count - 3 && !leaderboardLoading && leaderboardError == null)
            _ = UpdateLeaderboardAsync(leaderboardNextOffset);
    }

    private void DrawPilotName(RankedPilot pilot, Rect bounds, int size, TextAnchor alignment)
    {
        rankedPilotNameStyle ??= MakeStyle(size, RankInk, alignment);
        rankedPilotNameStyle.alignment = alignment;
        rankedPilotNameStyle.clipping = TextClipping.Clip;
        rankedPilotNameStyle.richText = false;
        rankedPilotNameStyle.fontSize = size;
        var name = pilot.Profile?.name;
        var label = new GUIContent(string.IsNullOrWhiteSpace(name) ? "Player" : name);
        float width = rankedPilotNameStyle.CalcSize(label).x;
        if (width > bounds.width)
            rankedPilotNameStyle.fontSize = Mathf.Max(11, Mathf.FloorToInt(size * bounds.width / width));
        GUI.Label(bounds, label, rankedPilotNameStyle);
    }

    private static int RankingAvatar(RankedPilot pilot) =>
        Mathf.Clamp(pilot.Profile?.avatar ?? 0, 0, ProfileAvatars.Length - 1);

    private void DrawPodiumPilot(RankedPilot pilot)
    {
        if (Event.current.type != EventType.Repaint) return;
        var rank = pilot.Rank;
        var style = RankingMedals[rank - 1];
        // Keep the three podium cards separated. The center card is taller and sits above the side cards.
        var card = rank == 1 ? new Rect(140, 116, 120, 169) :
            rank == 2 ? new Rect(24, 150, 110, 124) : new Rect(266, 154, 110, 120);
        var avatarSize = rank == 1 ? 62f : 52f;
        var avatar = new Rect(card.center.x - avatarSize * .5f, card.y + 17, avatarSize, avatarSize);
        var wave = Mathf.Sin(Time.unscaledTime * 2.8f + rank * 1.6f);

        DrawRankingCrown(new Rect(card.center.x - 27, card.y - 20, 54, 25), style.Medal);
        DrawPassGradient(card, style.Rim, style.Medal, 16);
        DrawPassGradient(new Rect(card.x + 2, card.y + 2, card.width - 4, card.height - 6), style.Face,
            new Color32(style.Face.r, style.Face.g, style.Face.b, 220), 14);
        DrawPassGradient(new Rect(avatar.x - 4, avatar.y - 4, avatar.width + 8, avatar.height + 8),
            Color.white, style.Rim, 16);
        DrawProfileAvatar(avatar, RankingAvatar(pilot));
        DrawRankingSparkle(new Vector2(avatar.xMax + 3, avatar.y + 4), 5 + wave, style.Medal);
        DrawRankingSparkle(new Vector2(avatar.x - 4, avatar.y + 12), 4, Color.white);

        DrawPilotName(pilot, new Rect(card.x + 7, card.y + 83, card.width - 14, 24), rank == 1 ? 18 : 16,
            TextAnchor.MiddleCenter);
        var levelPill = new Rect(card.x + 16, card.y + 108, card.width - 32, 24);
        DrawPassGradient(levelPill, style.Ribbon, style.Rim, 12);
        ArtText(levelPill, "Lv. " + pilot.Level, 14, Color.white, RankInk);

        var medal = new Rect(card.center.x - 19, card.yMax - 22, 38, 38);
        DrawPassGradient(new Rect(medal.x - 4, medal.y - 4, medal.width + 8, medal.height + 8), style.Rim, style.Medal, 20);
        DrawPassGradient(medal, style.Face, style.Medal, 18);
        ArtText(medal, rank.ToString(), 22, RankInk);
    }

    private static void DrawRankingCrown(Rect bounds, Color color)
    {
        var baseBand = new Rect(bounds.x + 5, bounds.y + 13, bounds.width - 10, 9);
        DrawPassGradient(baseBand, color, new Color32(190, 105, 20, 255), 4);
        PaintPopupLayer(new Rect(bounds.x + 8, bounds.y + 5, 10, 13), color, 5);
        PaintPopupLayer(new Rect(bounds.center.x - 5, bounds.y, 10, 18), color, 5);
        PaintPopupLayer(new Rect(bounds.xMax - 18, bounds.y + 5, 10, 13), color, 5);
        PaintPopupLayer(new Rect(bounds.center.x - 2, bounds.y + 9, 4, 4), PassGold, 2);
    }

    private void DrawRankedPilot(RankedPilot pilot, Rect row)
    {
        var local = pilot.IsLocalPlayer;
        var rim = local ? new Color32(39, 153, 81, 255) : new Color32(210, 194, 160, 255);
        var top = local ? new Color32(244, 255, 212, 255) : new Color32(255, 252, 238, 255);
        var bottom = local ? new Color32(211, 250, 173, 255) : new Color32(246, 234, 205, 255);
        PaintPopupLayer(new Rect(row.x, row.y + 2, row.width, row.height), new Color32(34, 27, 90, 150), 13);
        PaintPopupLayer(row, rim, 13);
        DrawPassGradient(new Rect(row.x + 2, row.y + 2, row.width - 4, row.height - 5), top, bottom, 11);
        var rank = pilot.Rank.ToString();
        ArtText(new Rect(row.x + 3, row.y, 43, row.height), rank, rank.Length > 3 ? 13 : 20, RankInk);
        DrawPassGradient(new Rect(row.x + 44, row.y + 3, 48, 48), Color.white,
            local ? new Color32(130, 227, 62, 255) : new Color32(246, 177, 40, 255), 13);
        DrawProfileAvatar(new Rect(row.x + 47, row.y + 6, 42, 42), RankingAvatar(pilot));
        DrawPilotName(pilot, new Rect(row.x + 100, row.y, row.width - 185, row.height), 19, TextAnchor.MiddleLeft);
        var level = new Rect(row.xMax - 76, row.y + 21, 66, 26);
        ArtText(new Rect(level.x, row.y + 1, level.width, 20), "Level", 13, RankInk);
        DrawPassGradient(level, local ? new Color32(39, 164, 58, 255) : new Color32(66, 101, 211, 255),
            local ? new Color32(94, 210, 55, 255) : new Color32(95, 143, 229, 255), 13);
        ArtText(level, pilot.Level.ToString(), 19, Color.white, RankInk);
    }

    private static void DrawRankingSparkle(Vector2 point, float size, Color color)
    {
        PaintPopupLayer(new Rect(point.x - size, point.y - 1, size * 2, 2), color, 1);
        PaintPopupLayer(new Rect(point.x - 1, point.y - size, 2, size * 2), color, 1);
    }
}



