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
    private const float RankingRowPitch = 47f;
    private const float RankingRowHeight = 42f;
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
            name: PlayerPrefs.GetString(ProfileNameKey, DefaultProfileName), avatar: SavedProfileAvatar);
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

    private void DrawLeaderboard()
    {
        DimScreen();
        var panel = new Rect(25, 91, 350, 530);
        DrawRaisedPopup(panel, "Leaderboard", 32);
        if (PopupCloseButton(panel, "Close leaderboard"))
        {
            CloseLeaderboard();
            return;
        }

        PaintPopupLayer(new Rect(50, 139, 300, 37), new Color32(250, 218, 156, 255), 10);
        var myRank = leaderboardPlayerRank.HasValue ? "#" + leaderboardPlayerRank.Value : "—";
        ArtText(new Rect(52, 141, 144, 32), "Your rank  " + myRank, 16, Cocoa);
        ArtText(new Rect(198, 141, 148, 32), "Level cleared  " + RankedCampaignLevel, 16, Cocoa);

        ArtText(new Rect(51, 182, 57, 22), "Rank", 14, Cocoa);
        ArtText(new Rect(112, 182, 66, 22), "Player", 14, Cocoa);
        ArtText(new Rect(292, 182, 51, 22), "Level", 14, Cocoa);

        if (leaderboardRows.Count == 0)
        {
            var status = leaderboardLoading ? "Loading rankings…" : leaderboardError ?? "No scores yet.";
            ArtText(new Rect(47, 345, 306, 36), status, 15, Cocoa);
        }
        else
            DrawLeaderboardList(new Rect(50, 207, 300, 339));

        var interactive = GUI.enabled;
        GUI.enabled = interactive && !leaderboardLoading;
        var retry = leaderboardError != null;
        if (ArtButton(new Rect(146, 553, 108, 40), "green", "Refresh rankings", retry ? "Retry" : "Refresh", 16))
            _ = UpdateLeaderboardAsync(retry ? leaderboardRetryOffset : 0);
        GUI.enabled = interactive;
    }

    private void DrawLeaderboardList(Rect viewport)
    {
        var hasMore = leaderboardNextOffset < leaderboardTotal;
        var rowsHeight = leaderboardRows.Count * RankingRowPitch;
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
        var last = Mathf.Min(leaderboardRows.Count, Mathf.CeilToInt((leaderboardScroll + viewport.height) / RankingRowPitch));
        GUI.BeginGroup(viewport);
        for (var index = first; index < last; index++)
            DrawRankedPilot(leaderboardRows[index], new Rect(0, 2f + index * RankingRowPitch - leaderboardScroll,
                viewport.width - 8f, RankingRowHeight));
        if (hasMore && (leaderboardLoading || leaderboardError != null))
            ArtText(new Rect(0, rowsHeight - leaderboardScroll, viewport.width - 8f, 28f),
                leaderboardError == null ? "Loading more…" : "Could not load more ranks.", 14, Cocoa);
        GUI.EndGroup();

        if (maxScroll > 0f)
        {
            var thumbHeight = Mathf.Clamp(viewport.height * viewport.height / contentHeight, 24f, viewport.height);
            var thumbTop = viewport.y + (viewport.height - thumbHeight) * (leaderboardScroll / maxScroll);
            PaintPopupLayer(new Rect(viewport.xMax - 4, viewport.y, 4, viewport.height), new Color32(147, 99, 65, 75), 2);
            PaintPopupLayer(new Rect(viewport.xMax - 4, thumbTop, 4, thumbHeight), new Color32(147, 99, 65, 230), 2);
        }

        if (hasMore && last >= leaderboardRows.Count - 3 && !leaderboardLoading && leaderboardError == null)
            _ = UpdateLeaderboardAsync(leaderboardNextOffset);
    }

    private void DrawRankedPilot(RankedPilot pilot, Rect row)
    {
        if (Event.current.type != EventType.Repaint)
            return;
        if (pilot.Rank >= 1 && pilot.Rank <= RankingMedals.Length)
            DrawRankMedal(row, pilot.Rank);
        else
        {
            var background = pilot.IsLocalPlayer ? new Color32(255, 211, 118, 255) : new Color32(255, 245, 219, 255);
            PaintPopupLayer(row, background, 8);
            ArtText(new Rect(row.x + 1, row.y, 57, row.height), "#" + pilot.Rank, 16, Cocoa);
        }
        if (pilot.IsLocalPlayer && pilot.Rank >= 1 && pilot.Rank <= RankingMedals.Length)
            PaintPopupLayer(new Rect(row.x + 3, row.y + 10, 3, row.height - 20), new Color32(72, 151, 62, 255), 2);
        var avatar = Mathf.Clamp(pilot.Profile?.avatar ?? 0, 0, ProfileAvatars.Length - 1);
        DrawProfileAvatar(new Rect(row.x + 60, row.center.y - 16, 32, 32), avatar);
        rankedPilotNameStyle ??= MakeStyle(16, Cocoa, TextAnchor.MiddleLeft);
        rankedPilotNameStyle.clipping = TextClipping.Clip;
        rankedPilotNameStyle.richText = false;
        var name = pilot.Profile?.name;
        GUI.Label(new Rect(row.x + 98, row.y, 145, row.height),
            string.IsNullOrWhiteSpace(name) ? "Player" : name, rankedPilotNameStyle);
        ArtText(new Rect(row.xMax - 51, row.y, 49, row.height), pilot.Level.ToString(), 17, Cocoa);
    }

    private void DrawRankMedal(Rect row, int rank)
    {
        var style = RankingMedals[rank - 1];
        var time = Time.unscaledTime * 2.8f + rank * 1.6f;
        var glow = .5f + .5f * Mathf.Sin(time);
        PaintPopupLayer(row, style.Rim, 9);
        PaintPopupLayer(new Rect(row.x + 2, row.y + 2, row.width - 4, row.height - 4), style.Face, 7);
        var reflection = Color.white;
        reflection.a = Mathf.Lerp(.26f, .63f, glow);
        PaintPopupLayer(new Rect(row.x + 11, row.y + 3, row.width - 22, 2), reflection, 1);

        var center = new Vector2(row.x + 29, row.center.y - 2 + Mathf.Sin(time) * 1.1f);
        PaintPopupLayer(new Rect(center.x - 8, center.y + 8, 6, 11), style.Ribbon, 2);
        PaintPopupLayer(new Rect(center.x + 2, center.y + 8, 6, 11), style.Ribbon, 2);

        var medal = new Rect(center.x - 14, center.y - 14, 28, 28);
        PaintPopupLayer(medal, style.Rim, 14);
        PaintPopupLayer(new Rect(medal.x + 2, medal.y + 2, 24, 24), style.Medal, 12);
        PaintPopupLayer(new Rect(center.x - 7, center.y - 9, 14, 2), reflection, 1);
        ArtText(medal, rank.ToString(), 15, Cocoa);
        DrawRankingSparkle(center + new Vector2(16, -9), Mathf.Lerp(2f, 5f, glow), reflection);
        DrawRankingSparkle(center + new Vector2(-15, 7), Mathf.Lerp(4f, 1.5f, glow), reflection);
    }

    private static void DrawRankingSparkle(Vector2 point, float size, Color color)
    {
        PaintPopupLayer(new Rect(point.x - size, point.y - 1, size * 2, 2), color, 1);
        PaintPopupLayer(new Rect(point.x - 1, point.y - size, 2, size * 2), color, 1);
    }
}
