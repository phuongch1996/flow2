using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay : MonoBehaviour
{
    private const int BayCount = 5;
    private const int ReviveBays = 3;
    private const float BaseBiteSpeed = 0.33f;
    private const float MinimumRoundTrip = 1.2f;
    private const int Empty = -1;
    private const string PracticeProgressKey = "Pantry.Mechanics.CurrentLevel";
    private const string CampaignProgressKey = "Pantry.Campaign.CurrentLevel";

    private static readonly Color Ink = new Color32(32, 46, 43, 255);
    private static readonly Color Paper = new Color32(248, 244, 216, 255);
    private static readonly Color Soil = new Color32(56, 42, 65, 255);
    private static readonly Color Sand = new Color32(225, 217, 182, 255);
    private static readonly Color[] Palette =
    {
        new Color32(164, 104, 201, 255), new Color32(245, 193, 96, 255),
        new Color32(226, 105, 141, 255), new Color32(159, 57, 100, 255),
        new Color32(255, 234, 199, 255), new Color32(87, 166, 98, 255),
        new Color32(73, 151, 210, 255), new Color32(235, 113, 59, 255),
        new Color32(67, 195, 177, 255), new Color32(116, 121, 221, 255)
    };
    private static readonly string[] Colors =
        { "Plum", "Gold", "Pink", "Jam", "Cream", "Leaf", "Sky", "Orange", "Mint", "Iris" };

    private enum Booster
    {
        None,
        AddSlot,
        CherryPick,
        Gun,
        Ufo
    }

    private struct AntBlock
    {
        public readonly int Color;
        public int Remaining;
        public BlockRule Rule;

        public AntBlock(int color, int remaining, BlockRule rule = BlockRule.Normal)
        {
            Color = color;
            Remaining = remaining;
            Rule = rule;
        }
    }

    private int[] board;
    private readonly AntBlock[] queue = new AntBlock[BayCount + 1 + ReviveBays];
    private readonly bool[] boosterUsed = new bool[5];
    private readonly List<AntBlock>[] pending = new List<AntBlock>[PantryLevelCatalog.BlockColumns];
    private int[] counts;
    private int Size { get; set; }
    private int level = 1;
    private string levelEntry = "1";

    private GUIStyle titleStyle;
    private GUIStyle leftStyle;
    private GUIStyle centerStyle;
    private GUIStyle buttonStyle;
    private GUIStyle statusStyle;
    private GUIStyle counterStyle;
    private int total;
    private int remaining;
    private bool levelCleared;
    private float victoryPopupAt;
    private int levelColorCount;
    private int[] reservedHits;
    private bool hasTargets;
    private bool doubleSpeed;
    private bool revived;
    private bool reviewingLoss;
    private PantryAds ads;
    private bool rewardUnavailable;
    private float BiteInterval => Mathf.Max(MinimumRoundTrip,
        2f * Mathf.Clamp(27f / total, 0.008f, 0.085f) / BaseBiteSpeed) / (doubleSpeed ? 2f : 1f);
    private bool lost;
    private Booster booster;
    private int OpenBayCount => BayCount + (boosterUsed[(int)Booster.AddSlot] ? 1 : 0) +
        (revived ? ReviveBays : 0);

    private void Awake()
    {
        ads = gameObject.AddComponent<PantryAds>();
        var camera = Camera.main;
        if (camera != null)
        {
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Ink;
        }
        OpenSavedLevel();
        ReturnHome();
    }

    private void OpenLevel(int number)
    {
        level = number;
        levelEntry = number.ToString();
        part = 0;
        showReference = false;
        ConfigureLevelParts();
        Restart();
    }

    private void Restart()
    {
        lesson = parts[part];
        var data = IsReferenceBoard ? PantryCampaignBoard.Create(level, referenceProfile) :
            practice ? PantryLevelCatalog.Create(level) : PantryLevelCatalog.CreateCampaign(level, part);
        Size = data.Size;
        board = data.Pixels;
        counts = data.Counts;
        total = 0;
        foreach (var count in counts)
            total += count;
        for (var lane = 0; lane < pending.Length; lane++)
        {
            pending[lane] = new List<AntBlock>(data.Lanes[lane].Count);
            foreach (var block in data.Lanes[lane])
                pending[lane].Add(new AntBlock(block.Color, block.Capacity));
        }

        reservedHits = new int[board.Length];
        levelColorCount = 0;
        foreach (var count in counts)
            if (count > 0)
                levelColorCount++;
        Array.Clear(queue, 0, queue.Length);
        remaining = total;
        levelCleared = false;
        victoryPopupAt = float.PositiveInfinity;
        ResetWorkerTrips();
        Array.Clear(nextWorkerDeparture, 0, nextWorkerDeparture.Length);
        lost = false;
        revived = false;
        reviewingLoss = false;
        rewardUnavailable = false;
        Array.Clear(boosterUsed, 0, boosterUsed.Length);
        booster = Booster.None;
        InitializeLesson();
        if (IsReferenceBoard)
        {
            pixelHp = data.PixelPoints;
            total = referenceProfile.Cells;
            remaining = total;
            levelColorCount = referenceProfile.MapColors;
            ApplyReferenceTargets();
        }
        RefreshOutside();
    }

    private void SendBlock(int lane, int index)
    {
        if (!CanSendBlock(lane, index))
            return;
        var rule = pending[lane][index].Rule;
        DispatchBlock(lane, index);
        if (booster == Booster.CherryPick)
            ConsumeBooster(Booster.CherryPick);
        OnBlockDispatched(lane, rule);
        Array.Clear(noReachableTarget, 0, noReachableTarget.Length);
        TryDispatchAuto();
        FindNextBites();
    }

    private void SelectBooster(Booster option)
    {
        if (booster == option)
        {
            booster = Booster.None;
            return;
        }
        if (levelCleared || boosterUsed[(int)option] ||
            (option == Booster.CherryPick && !HasPlayableBlock(true)))
            return;
        if (option == Booster.AddSlot)
        {
            ConsumeBooster(option);
            lost = false;
            TryDispatchAuto();
            FindNextBites();
        }
        else
            booster = option;
    }

    private void ConsumeBooster(Booster option)
    {
        boosterUsed[(int)option] = true;
        booster = Booster.None;
    }

    private void UseOnBoard(int selected)
    {
        if ((booster != Booster.Gun && booster != Booster.Ufo) || board[selected] == Empty)
            return;
        CancelWaitingWorkers();
        var color = board[selected];
        for (var cell = 0; cell < board.Length; cell++)
        {
            if (board[cell] == Empty)
                continue;
            var matches = booster == Booster.Ufo ? board[cell] == color :
                Mathf.Abs(cell % Size - selected % Size) <= 1 &&
                Mathf.Abs(cell / Size - selected / Size) <= 1;
            if (!matches)
                continue;
            var owner = PixelOwner(cell);
            while (pixelHp[owner] > 0)
            {
                if (!UseWorkerCargo(owner))
                    SpendMatchingCapacity(board[cell]);
                DamagePixel(cell);
            }
        }
        ConsumeBooster(booster);
        CheckLevelClear();
        TryDispatchAuto();
        RefreshOutside();
        FindNextBites();
    }

    private void SpendMatchingCapacity(int color)
    {
        for (var bay = 0; bay < OpenBayCount; bay++)
        {
            if (queue[bay].Color != color || queue[bay].Remaining == 0)
                continue;
            queue[bay].Remaining--;
            return;
        }
        foreach (var lane in pending)
        {
            var index = lane.FindIndex(block => block.Color == color);
            if (index < 0)
                continue;
            var block = lane[index];
            block.Remaining--;
            if (block.Remaining == 0)
            {
                lane.RemoveAt(index);
                OnPendingBlockDepleted(block.Rule);
            }
            else
                lane[index] = block;
            return;
        }
    }

    private void Update()
    {
        if (atHome || settingsOpen)
            return;
        var now = Time.unscaledTime;
        if (!hasTargets)
            return;

        var removed = false;
        for (var index = workerTrips.Count - 1; index >= 0; index--)
        {
            var trip = workerTrips[index];
            if (!trip.Departed && now >= trip.Departure)
            {
                trip.Departed = true;
                workersPerBay[trip.Bay]--;
                if (--queue[trip.Bay].Remaining == 0)
                    queue[trip.Bay] = default;
            }
            if (!trip.PickedUp && now >= trip.PickupTime)
            {
                trip.PickedUp = true;
                reservedHits[PixelOwner(trip.Target)]--;
                removed |= DamagePixel(trip.Target);
            }
            if (now >= trip.Arrival)
                workerTrips.RemoveAt(index);
        }
        CheckLevelClear();
        if (removed)
            RefreshOutside();
        TryDispatchAuto();
        FindNextBites();
    }

    private void RecordCompletion()
    {
        if (IsMechanicPreview)
            return;
        var next = Mathf.Min(level + 1, LevelLimit);
        var saved = PlayerPrefs.GetInt(ProgressKey, 1);
        if (next <= saved)
            return;
        PlayerPrefs.SetInt(ProgressKey, next);
        PlayerPrefs.Save();
    }

    private void CheckLevelClear()
    {
        if (levelCleared || remaining > 0 || workerTrips.Count > 0)
            return;

        // Validate the live board before showing results or saving progress.
        remaining = 0;
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] != Empty && PixelOwner(cell) == cell)
                remaining++;
        boardTextureDirty = true;
        if (remaining > 0)
            return;

        levelCleared = true;
        RecordCompletion();
    }

    private bool CanShowVictory(float now) =>
        levelCleared && workerTrips.Count == 0 && !boardTextureDirty && now >= victoryPopupAt;

    private void FindNextBites()
    {
        var wasLost = lost;
        var now = Time.unscaledTime;
        lost = false;
        for (var bay = 0; bay < OpenBayCount; bay++)
        {
            var block = queue[bay];
            if (block.Remaining == 0 || workersPerBay[bay] > 0 || noReachableTarget[bay])
                continue;
            var closest = Empty;
            var nearestDistance = int.MaxValue;
            for (var cell = 0; cell < board.Length; cell++)
            {
                if (board[cell] != block.Color || !CanEat(cell, block.Rule))
                    continue;
                var distance = routeDistance[routeApproach[cell]];
                if (distance < 0 || distance >= nearestDistance)
                    continue;
                var owner = PixelOwner(cell);
                if (reservedHits[owner] >= pixelHp[owner])
                    continue;
                closest = cell;
                nearestDistance = distance;
            }
            if (closest == Empty)
            {
                noReachableTarget[bay] = true;
                continue;
            }
            reservedHits[PixelOwner(closest)]++;
            var trip = BuildWorkerTrip(bay, closest);
            trip.Departure = Mathf.Max(now, nextWorkerDeparture[bay]);
            trip.ReachedNest = trip.Departure + TripDuration(trip.Length);
            trip.Arrival = trip.ReachedNest + NestDiveDuration * MovementTimeScale;
            workerTrips.Add(trip);
            workersPerBay[bay]++;
            nextWorkerDeparture[bay] = trip.Departure + NextDepartureDelay * MovementTimeScale;
        }
        hasTargets = workerTrips.Count > 0;
        lost = !levelCleared && !hasTargets && !HasPlayableBlock(false);
        if (!lost || !wasLost)
            reviewingLoss = false;
    }

    private const float WorkerTravelSpeed = 0.75f;
    private float TripDuration(float distance) => BiteInterval * (1f + distance / 420f) / WorkerTravelSpeed;

    private Vector2 WorkerStart(int bay) => new Vector2(TraySlotX(bay) + TraySlotWidth * 0.5f, 470);
    private Vector2 WorkerDestination(int cell) => CellPosition(cell) + Vector2.one * (CellPitch * 0.5f);

    private int FindOpenBay()
    {
        for (var bay = 0; bay < OpenBayCount; bay++)
            if (queue[bay].Remaining == 0)
                return bay;
        return Empty;
    }

    private void OnGUI()
    {
        if (titleStyle == null)
        {
            levelBadgeStyle = MakeStyle(25, Ink, TextAnchor.MiddleCenter);
            titleStyle = MakeStyle(36, Ink, TextAnchor.MiddleLeft);
            leftStyle = MakeStyle(13, Ink, TextAnchor.MiddleLeft);
            centerStyle = MakeStyle(13, Ink, TextAnchor.MiddleCenter);
            buttonStyle = MakeStyle(15, Paper, TextAnchor.MiddleCenter);
            statusStyle = MakeStyle(12, Ink, TextAnchor.MiddleLeft);
            statusStyle.wordWrap = true;
            counterStyle = MakeStyle(11, Ink, TextAnchor.MiddleCenter);
        }

        const float width = 400;
        const float height = 744;
        var safe = PantryAds.ContentArea(Screen.safeArea, Screen.height);
        var scale = Mathf.Min(safe.width / width, safe.height / height);
        if (scale <= 0)
            return;
        var previous = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(safe.x + (safe.width - width * scale) * 0.5f,
            Screen.height - safe.yMax + (safe.height - height * scale) * 0.5f), Quaternion.identity,
            new Vector3(scale, scale, 1));
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape && !atHome)
        {
            if (settingsOpen)
                CloseSettings();
            else
                ReturnHome();
            Event.current.Use();
        }
        if (atHome)
        {
            DrawHome();
            GUI.matrix = previous;
            return;
        }
        var previousEnabled = GUI.enabled;
        var showSettings = settingsOpen;
        var showResult = CanShowVictory(Time.unscaledTime) || (lost && !reviewingLoss);
        GUI.enabled = previousEnabled && !levelCleared && !showResult && !showSettings;

        DrawPantryWood(new Rect(0, 0, width, height));
        if (ResultButton(new Rect(22, 18, 82, 33), "Settings"))
            OpenSettings();
        GUI.Label(new Rect(108, 18, 184, 33), "Level " + level, levelBadgeStyle);
        if (ResultButton(new Rect(296, 18, 82, 33), doubleSpeed ? "Speed 2x" : "Speed 1x"))
            ToggleSpeed();
        DrawBoard();
        DrawNest();
        DrawQueue();
        DrawWorkerTrips();
        DrawLanes();
        DrawBoosters();
        if (Event.current.type == EventType.Repaint && levelCleared && workerTrips.Count == 0 &&
            !boardTextureDirty && float.IsPositiveInfinity(victoryPopupAt))
            victoryPopupAt = Time.unscaledTime + 0.20f;

        var nextLabel = HasNextPart ? "Next part" : IsMechanicPreview ? "Main board" :
            level < LevelLimit ? "Next level" : "Play again";
        GUI.enabled = previousEnabled;
        if (showSettings)
            DrawSettings();
        else if (showResult)
            DrawResultPopup(nextLabel);
        GUI.matrix = previous;
    }

    private void ToggleSpeed()
    {
        doubleSpeed = !doubleSpeed;
        ShiftWorkerTimers(Time.unscaledTime, doubleSpeed ? 0.5f : 2f, 0);
    }

    private void Revive()
    {
        if (!lost || revived)
            return;
        revived = true;
        reviewingLoss = false;
        TryDispatchAuto();
        FindNextBites();
    }

    private void DrawResultPopup(string nextLabel)
    {
        Fill(new Rect(0, 0, 400, 744), new Color(0, 0, 0, 0.65f));
        Fill(new Rect(35, 266, 330, 218), Paper);
        var won = levelCleared;
        GUI.Label(new Rect(56, 283, 290, 52), won ? "You win!" : "No moves left", titleStyle);
        GUI.Label(new Rect(56, 341, 288, 42), won ? "Every target cleared." :
            rewardUnavailable ? "Reward ad unavailable. Try again, use a booster, or restart." :
            (FindOpenBay() == Empty ? "The waiting tray is full." : "No playable front block."), statusStyle);

        if (won)
        {
            if (ResultButton(new Rect(56, 401, 288, 36), nextLabel))
                AdvanceLevel();
            if (ResultButton(new Rect(115, 442, 170, 29), "Home"))
                ReturnHome();
            return;
        }

        if (!revived && ResultButton(new Rect(56, 391, 288, 36),
                Application.isMobilePlatform ? "Watch ad  /  +3 slots" : "Revive  +3 slots"))
        {
            rewardUnavailable = false;
            if (ads == null || !ads.TryShowReward(Revive))
                rewardUnavailable = true;
        }
        if (ResultButton(new Rect(56, 437, 88, 31), "Try again"))
            Restart();
        if (ResultButton(new Rect(150, 437, 105, 31), "Try booster"))
            reviewingLoss = true;
        if (ResultButton(new Rect(261, 437, 83, 31), "Home"))
            ReturnHome();
    }

    private bool ResultButton(Rect bounds, string label)
    {
        Fill(bounds, Ink);
        return GUI.Button(bounds, label, buttonStyle);
    }

    private void DrawBoard()
    {
        var area = MapArea;
        Fill(new Rect(area.x - 9, area.y - 5, area.width + 22, area.height + 20), new Color(0.27f, 0.14f, 0.13f, 0.25f));
        Fill(new Rect(area.x - 8, area.y - 8, area.width + 16, area.height + 19), BoardRim);
        Fill(new Rect(area.x - 8, area.y - 8, area.width + 16, area.height + 16), new Color32(210, 169, 141, 255));
        Fill(new Rect(area.x - 7, area.y - 8, area.width + 14, 3), Paper);
        Fill(new Rect(area.x - 8, area.y - 5, 3, area.height + 12), Toast);
        Fill(new Rect(area.x - 4, area.y - 4, area.width + 8, area.height + 8), Ink);
        Fill(area, Soil);
        if (Event.current.type == EventType.Repaint)
            DrawBoardTexture(area);

        if (!showReference && (booster == Booster.Gun || booster == Booster.Ufo) &&
            GUI.Button(area, GUIContent.none, GUIStyle.none))
        {
            var pointer = Event.current.mousePosition - area.position;
            var x = Mathf.Clamp((int)(pointer.x / CellPitch), 0, Size - 1);
            var y = Mathf.Clamp((int)(pointer.y / CellPitch), 0, Size - 1);
            UseOnBoard(PixelOwner(y * Size + x));
        }
    }

    private void DrawWorkerTrips()
    {
        if (!hasTargets || Event.current.type != EventType.Repaint)
            return;
        var now = settingsOpen ? settingsOpenedAt : Time.unscaledTime;
        foreach (var trip in workerTrips)
        {
            if (now < trip.Departure || now >= trip.Arrival)
                continue;
            var progress = Mathf.InverseLerp(trip.Departure, trip.ReachedNest, now);
            var point = trip.Position(progress);
            var color = BlockColor(trip.Color);
            var antScale = Mathf.Clamp(0.9f + CellPitch / 32f, 1.1f, 1.55f);
            var dive = Mathf.InverseLerp(trip.ReachedNest, trip.Arrival, now);
            point.y -= Mathf.Sin(dive * Mathf.PI) * 9f;
            antScale *= 1f - dive;
            DrawAnt(point.x, point.y, color, antScale);
            if (trip.PickedUp)
            {
                Fill(new Rect(point.x + 3 * antScale, point.y - 8 * antScale, 8 * antScale, 8 * antScale), Ink);
                Fill(new Rect(point.x + 4 * antScale, point.y - 7 * antScale, 6 * antScale, 6 * antScale), color);
            }
        }
    }


    private static readonly Rect MapArea = new Rect(28, 69, 344, 344);
    private float CellPitch => MapArea.width / Size;

    private Vector2 CellPosition(int cell)
    {
        return MapArea.position + new Vector2(cell % Size, cell / Size) * CellPitch;
    }

    private static Color BlockColor(int color)
    {
        return color < Palette.Length ? Palette[color] :
            Color.HSVToRGB(Mathf.Repeat(0.11f + color * 0.61803399f, 1f), 0.55f, color % 2 == 0 ? 1f : 0.72f);
    }

    private void DrawQueue()
    {
        for (var bay = 0; bay < OpenBayCount; bay++)
        {
            var x = TraySlotX(bay);
            var rect = new Rect(x, 455, TraySlotWidth, 37);
            var block = queue[bay];
            Fill(rect, workersPerBay[bay] > 0 ? Palette[1] : Sand);
            Fill(new Rect(x + 2, 457, TraySlotWidth - 4, 33), Paper);
            if (block.Remaining > 0)
            {
                DrawAnt(x + TraySlotWidth * 0.5f, 466, BlockColor(block.Color), 1.05f);
                GUI.Label(new Rect(x, 472, TraySlotWidth, 18), block.Remaining.ToString(), counterStyle);
            }
        }
    }

    private float TraySlotWidth => 345f / OpenBayCount - 5;
    private float TraySlotX(int bay) => 30 + bay * (TraySlotWidth + 5);

    private void DrawLanes()
    {
        for (var lane = 0; lane < pending.Length; lane++)
        {
            var x = 22 + lane * 90;
            var blocks = pending[lane];
            for (var row = 0; row < PantryLevelCatalog.BlockRows; row++)
            {
                var bounds = new Rect(x + 3, 507 + row * 39, 80, 36);
                if (row >= blocks.Count)
                    continue;
                var block = blocks[row];
                var hidden = (block.Rule == BlockRule.Hidden || block.Rule == BlockRule.Pipe) && row > 0;
                var color = hidden ? Sand : BlockColor(block.Color);
                Fill(bounds, color);
                GUI.Label(bounds,
                    DescribeBlock(block, row), centerStyle);
                var canPick = booster == Booster.CherryPick || (booster == Booster.None && row == 0);
                if (canPick && GUI.Button(bounds, GUIContent.none, GUIStyle.none))
                {
                    SendBlock(lane, row);
                    break;
                }
            }
        }
    }

    private void DrawBoosters()
    {
        DrawBooster(0, Booster.AddSlot, "Add Slot", true);
        DrawBooster(1, Booster.CherryPick, "Cherry Pick", HasPlayableBlock(true));
        DrawBooster(2, Booster.Gun, "Gun", true);
        DrawBooster(3, Booster.Ufo, "UFO", true);
    }

    private void DrawBooster(int index, Booster option, string label, bool available)
    {
        var bounds = new Rect(22 + index * 90, 686, 86, 42);
        var used = boosterUsed[(int)option];
        var enabled = !used && available && !levelCleared;
        var selected = booster == option;
        Fill(bounds, selected ? Palette[3] : enabled ? Plum : Soil);
        GUI.Label(new Rect(bounds.x, bounds.y + 3, bounds.width, 15), label, buttonStyle);
        GUI.Label(new Rect(bounds.x, bounds.y + 17, bounds.width, 15), used ? "0" : "1", buttonStyle);
        if ((enabled || selected) && GUI.Button(bounds, GUIContent.none, GUIStyle.none))
            SelectBooster(option);
    }

    private static void DrawAnt(float x, float y, Color color, float scale)
    {
        for (var leg = -1; leg <= 1; leg++)
            Fill(new Rect(x - 7 * scale, y + leg * 4 * scale, 14 * scale, scale), Ink);
        Fill(new Rect(x - 4 * scale, y - 1 * scale, 8 * scale, 8 * scale), Ink);
        Fill(new Rect(x - 3 * scale, y - 1 * scale, 6 * scale, 6 * scale), color);
        Fill(new Rect(x - 3 * scale, y - 6 * scale, 6 * scale, 5 * scale), Ink);
        Fill(new Rect(x - 5 * scale, y - 8 * scale, 2 * scale, 3 * scale), Ink);
        Fill(new Rect(x + 3 * scale, y - 8 * scale, 2 * scale, 3 * scale), Ink);
    }

    private static GUIStyle MakeStyle(int size, Color color, TextAnchor anchor)
    {
        return new GUIStyle
        {
            font = GUI.skin.font,
            fontSize = size,
            fontStyle = FontStyle.Bold,
            alignment = anchor,
            normal = { textColor = color },
            hover = { textColor = color },
            active = { textColor = color }
        };
    }

    private static void Fill(Rect bounds, Color color)
    {
        var previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(bounds, Texture2D.whiteTexture);
        GUI.color = previous;
    }
}




