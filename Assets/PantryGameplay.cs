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
        public int LinkGroup;
        public int MergeGroup;
        public int SwapGroup;
        public int SwapOrder;
        public bool InPipe;
        public int PipeGroup;
        public int PipeOrder;
        public int FrozenRemaining;
        public int LockColor;
        public int LockCount;
        public bool HasSwitch;
        public bool SwitchOpen;

        public AntBlock(int color, int remaining, BlockRule rule = BlockRule.Normal)
        {
            Color = color;
            Remaining = remaining;
            Rule = rule;
            LinkGroup = 0;
            MergeGroup = 0;
            SwapGroup = 0;
            SwapOrder = 0;
            InPipe = false;
            PipeGroup = 0;
            PipeOrder = 0;
            FrozenRemaining = 0;
            LockColor = -1;
            LockCount = 0;
            HasSwitch = false;
            SwitchOpen = false;
        }
    }

    private int[] board;
    private readonly AntBlock[] queue = new AntBlock[BayCount + 1 + ReviveBays];
    private readonly bool[] boosterUsed = new bool[5];
    private List<AntBlock>[] pending;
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
    private GUIStyle labelStyleForGold;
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
    private int lockedClampBays;
    private Rect ingameSafeBounds = new Rect(0, 0, 400, 704);
    private float aircraftAnimationTime;
    private Booster booster;
    private int DisplayedBayCount => BayCount + (boosterUsed[(int)Booster.AddSlot] ? 1 : 0) +
        (revived ? ReviveBays : 0);
    private int OpenBayCount => DisplayedBayCount - lockedClampBays;

    private void Awake()
    {
        ads = gameObject.AddComponent<PantryAds>();
        LoadBoosterInventory();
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
        PrepareTutorial();
    }

    private void Restart()
    {
        lesson = parts[part];
        var data = IsReferenceBoard ? PantryCampaignBoard.Create(level, referenceProfile) :
            IsFireIntroduction ? PantryCampaignBoard.CreateFireIntroduction() :
            practice ? PantryLevelCatalog.Create(level) : PantryLevelCatalog.CreateCampaign(level, part);
        Size = data.Size;
        board = data.Pixels;
        ResetWood();
        ResetCaves();
        ResetIceCovers();
        ResetHiddenKeys();
        counts = data.Counts;
        total = 0;
        foreach (var count in counts)
            total += count;
        pending = new List<AntBlock>[data.Lanes.Length];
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

        lost = false;
        revived = false;
        reviewingLoss = false;
        rewardUnavailable = false;
        winRewardGranted = false;
        purchaseBooster = Booster.None;
        insufficientGold = false;
        Array.Clear(boosterUsed, 0, boosterUsed.Length);
        booster = Booster.None;
        lockedClampBays = 0;
        InitializeLesson();
        if (IsReferenceBoard)
        {
            pixelHp = data.PixelPoints;
            pixelOwners = data.PixelOwners;
            bigWidths = data.BigWidths;
            bigHeights = data.BigHeights;
            if (bigWidths != null)
                for (var cell = 0; cell < bigWidths.Length; cell++)
                    if (bigWidths[cell] > 0) pixelRules[cell] = PixelRule.Big;
            if (level != 1)
            {
                if (level != 211 && level != 241 && level != 271 && level != 341 && level != 381 && level != 421 && level != 461 && level != 501)
                {
                    total = referenceProfile.Cells;
                    levelColorCount = referenceProfile.MapColors;
                }
                ApplyReferenceTargets();
                ApplyReferenceWoodHammer();
                ApplyReferenceCaves();
                ApplyReferenceIceCovers();
                ApplyReferenceLakes();
                ApplyReferenceMergeGroups();
                ApplyReferenceAutoPlanes();
                ApplyReferenceWrappedPlanes();
                ApplyReferenceHiddenKeys();
            }
            remaining = total;
        }
        if (IsFireIntroduction)
        {
            pixelHp = data.PixelPoints;
            total = 0;
            foreach (var color in board) if (color != Empty) total++;
            remaining = total;
            levelColorCount = 1;
        }
        UpdateBoardView();
        RefreshOutside();
    }

    private void SendBlock(int lane, int index)
    {
        if (!CanSendBlock(lane, index))
            return;
        var rule = pending[lane][index].Rule;
        if (rule == BlockRule.Hammer)
        {
            pending[lane].RemoveAt(index);
            if (booster == Booster.CherryPick) ConsumeBooster(Booster.CherryPick);
            HitWood();
            RefreshOutside();
            TryDispatchAuto();
            FindNextBites();
            return;
        }
        if (rule == BlockRule.Clamp)
        {
            pending[lane].RemoveAt(index);
            lockedClampBays--;
            lost = false;
            TryDispatchAuto();
            FindNextBites();
            return;
        }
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
        if (levelCleared || (option == Booster.AddSlot && boosterUsed[(int)option]) ||
            (option == Booster.CherryPick && !HasPlayableBlock(true)))
            return;
        if (boosterInventory[(int)option] == 0)
        {
            purchaseBooster = option;
            insufficientGold = false;
            return;
        }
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
        boosterInventory[(int)option]--;
        PlayerPrefs.SetInt(BoosterKey + (int)option, boosterInventory[(int)option]);
        SaveEconomy();
        booster = Booster.None;
    }

    private void UseOnBoard(int selected)
    {
        if ((booster != Booster.Gun && booster != Booster.Ufo) || board[selected] == Empty ||
            IsWoodCovered(selected) || IsCaveCovered(selected) || IsIceCovered(selected))
            return;
        CancelWaitingWorkers();
        var color = board[selected];
        for (var cell = 0; cell < board.Length; cell++)
        {
            if (board[cell] == Empty || IsWoodCovered(cell) || IsCaveCovered(cell) || IsIceCovered(cell))
                continue;
            var matches = booster == Booster.Ufo ? board[cell] == color :
                Mathf.Abs(cell % Size - selected % Size) <= 1 &&
                Mathf.Abs(cell / Size - selected / Size) <= 1;
            if (!matches)
                continue;
            var owner = PixelOwner(cell);
            while (pixelHp[owner] > 0)
            {
                SpendMatchingCapacity(board[cell]);
                DamagePixel(cell);
            }
        }
        ConsumeBooster(booster);
        RefreshOutside();
        CheckLevelClear();
        TryDispatchAuto();
        FindNextBites();
    }

    private void SpendMatchingCapacity(int color)
    {
        for (var bay = 0; bay < OpenBayCount; bay++)
        {
            if (queue[bay].Color != color || queue[bay].Remaining == 0)
                continue;
            queue[bay].Remaining--;
            if (queue[bay].Remaining == 0)
            {
                queue[bay] = default;
                foreach (var trip in workerTrips)
                    if (trip.Bay == bay && !trip.Exiting)
                    {
                        trip.Exiting = true;
                        trip.ExitEnd = Time.unscaledTime + RobotExitDuration * MovementTimeScale;
                        break;
                    }
            }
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
                ClearLinkedPartner(block.LinkGroup);
                ClearSwapPartner(block.SwapGroup);
                ClearMergeGroup(block.MergeGroup);
                OnPendingBlockDepleted(block.Rule);
            }
            else
                lane[index] = block;
            return;
        }
    }

    private void Update()
    {
        if (atHome || settingsOpen || tutorialOpen)
            return;
        aircraftAnimationTime += Time.unscaledDeltaTime;
        var now = Time.unscaledTime;
        TryDispatchAuto();
        if (!hasTargets)
            return;

        var removed = false;
        for (var index = workerTrips.Count - 1; index >= 0; index--)
        {
            var robot = workerTrips[index];
            if (robot.Exiting && robot.Target == Empty)
            {
                if (now >= robot.ExitEnd)
                    workerTrips.RemoveAt(index);
                continue;
            }
            if (robot.Target == Empty || now < robot.Hit)
                continue;
            reservedHits[PixelOwner(robot.Target)]--;
            removed |= DamagePixel(robot.Target);
            robot.Target = Empty;
            Array.Clear(noReachableTarget, 0, noReachableTarget.Length);
            if (!robot.Exiting && queue[robot.Bay].Remaining == 0)
            {
                queue[robot.Bay] = default;
                robot.Exiting = true;
                robot.ExitEnd = now + RobotExitDuration * MovementTimeScale;
            }
        }
        if (removed)
            RefreshOutside();
        CheckLevelClear();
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
        remaining = CaveStoredPixelCount;
        for (var cell = 0; cell < board.Length; cell++)
            if (board[cell] != Empty && PixelOwner(cell) == cell)
                remaining++;
        boardTextureDirty = true;
        if (remaining > 0)
            return;

        levelCleared = true;
        AwardWin();
        RecordCompletion();
    }

    private bool CanShowVictory(float now) =>
        levelCleared && workerTrips.Count == 0 && !boardTextureDirty && now >= victoryPopupAt;

    private void FindNextBites()
    {
        var wasLost = lost;
        var now = Time.unscaledTime;
        lost = false;
        foreach (var robot in workerTrips)
        {
            var bay = robot.Bay;
            if (robot.Exiting || robot.Target != Empty || now < robot.Ready || now < robot.NextShot)
                continue;
            var block = queue[bay];
            if (block.Remaining == 0 || noReachableTarget[bay])
                continue;
            var closest = Empty;
            var nearestDistance = int.MaxValue;
            for (var cell = 0; cell < board.Length; cell++)
            {
                if (board[cell] != block.Color || IsWoodCovered(cell) || IsCaveCovered(cell) ||
                    !CanEat(PixelOwner(cell), block.Rule))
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
            robot.Target = closest;
            robot.TargetPoint = WorkerDestination(closest);
            queue[bay].Remaining--;
            robot.Hit = now + ProjectileDuration * MovementTimeScale;
            robot.NextShot = now + RobotShotInterval * MovementTimeScale;
            if (queue[bay].Remaining == 0)
            {
                // The aircraft has fired its last shot: free the slot immediately,
                // but retain the trip until the projectile reaches its target.
                queue[bay] = default;
                robot.Exiting = true;
                robot.ExitEnd = now + RobotExitDuration * MovementTimeScale;
            }
        }
        hasTargets = workerTrips.Count > 0;
        var canStillProgress = false;
        foreach (var trip in workerTrips)
            if (trip.Exiting || trip.Target != Empty || !noReachableTarget[trip.Bay])
            {
                canStillProgress = true;
                break;
            }
        lost = !levelCleared && !canStillProgress && !HasPlayableBlock(false);
        if (!lost || !wasLost)
            reviewingLoss = false;
    }

    private const float WorkerTravelSpeed = 0.75f;
    private float TripDuration(float distance) => BiteInterval * (1f + distance / 420f) / WorkerTravelSpeed;

    private Vector2 WorkerStart(int bay) => new Vector2(TraySlotX(bay) + TraySlotWidth * 0.5f, TrayTop + 18.5f);
    private Vector2 WorkerDestination(int cell)
    {
        var y = (cell / Size + 0.5f - boardView.y) / boardView.height;
        var x = (cell % Size + 0.5f - boardView.x) * CellPitch - MapArea.width * 0.5f;
        return new Vector2(MapArea.center.x + x * BoardDepthScale(y), MapArea.y + y * MapArea.height);
    }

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
            labelStyleForGold = MakeStyle(15, Ink, TextAnchor.MiddleLeft);
        }

        const float width = 400;
        var height = atHome ? 744f : 704f;
        var safe = PantryAds.ContentArea(Screen.safeArea, Screen.height);
        var scale = Mathf.Min(safe.width / width, safe.height / height);
        if (scale <= 0)
            return;
        var previous = GUI.matrix;
        ingameSafeBounds = LogicalSafeBounds(safe, scale);
        if (!atHome)
            DrawSkyBackground(new Rect(safe.x, Screen.height - safe.yMax, safe.width, safe.height));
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
        var showTutorial = tutorialOpen;
        var showPurchase = purchaseBooster != Booster.None;
        var showResult = CanShowVictory(Time.unscaledTime) || (lost && !reviewingLoss);
        GUI.enabled = previousEnabled && !levelCleared && !showResult && !showSettings && !showPurchase && !showTutorial;

        var top = ingameSafeBounds.yMin + 4f;
        var left = ingameSafeBounds.xMin + 4f;
        var right = ingameSafeBounds.xMax - 86f;
        if (ResultButton(new Rect(left, top, 82, 33), "Settings"))
            OpenSettings();
        GUI.Label(new Rect(108, top, 184, 33), "Level " + level, levelBadgeStyle);
        if (ResultButton(new Rect(right, top, 82, 33), doubleSpeed ? "Speed 2x" : "Speed 1x"))
            ToggleSpeed();
        DrawGold(new Rect(right, top + 37, 82, 26));
        DrawBoosters();
        GUI.BeginGroup(new Rect(0, 0, width, height));
        DrawBoard();
        DrawQueue();
        DrawWorkerTrips();
        DrawTrayCounters();
        DrawLanes();
        GUI.EndGroup();
        if (Event.current.type == EventType.Repaint && levelCleared && workerTrips.Count == 0 &&
            !boardTextureDirty && float.IsPositiveInfinity(victoryPopupAt))
            victoryPopupAt = Time.unscaledTime + 0.20f;

        var nextLabel = HasNextPart ? "Next part" : IsMechanicPreview ? "Main board" :
            level < LevelLimit ? "Next level" : "Play again";
        GUI.enabled = previousEnabled;
        if (showTutorial)
            DrawTutorial();
        else if (showPurchase)
            DrawBoosterPurchase();
        else if (showSettings)
            DrawSettings();
        else if (showResult)
            DrawResultPopup(nextLabel);
        GUI.matrix = previous;
    }

    private static Rect LogicalSafeBounds(Rect safe, float scale)
    {
        var width = safe.width / scale;
        var height = safe.height / scale;
        return new Rect((400f - width) * 0.5f, (704f - height) * 0.5f, width, height);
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
        Fill(ingameSafeBounds, new Color(0, 0, 0, 0.65f));
        Fill(new Rect(35, 266, 330, 218), Paper);
        var won = levelCleared;
        GUI.Label(new Rect(56, 283, 290, 52), won ? "You win!" : "No moves left", titleStyle);
        GUI.Label(new Rect(56, 341, 288, 42), won ? "Every target cleared." :
            rewardUnavailable ? "Reward ad unavailable. Try again, use a booster, or restart." :
            (FindOpenBay() == Empty ? "The waiting tray is full." : "No playable front block."), statusStyle);

        if (won)
        {
            if (winRewardGranted)
            {
                Fill(new Rect(137, 373, 126, 25), Toast);
                Fill(new Rect(146, 378, 15, 15), Palette[1]);
                GUI.Label(new Rect(166, 373, 91, 25), "+" + WinGold, labelStyleForGold);
            }
            if (ResultButton(new Rect(56, 401, 288, 36), nextLabel))
                AdvanceLevel();
            if (ResultButton(new Rect(115, 442, 170, 29), "Home"))
                ReturnHome();
            return;
        }

        if (!revived && ResultButton(new Rect(56, 386, 138, 36), "900 gold"))
        {
            if (SpendGold(900))
                Revive();
        }
        if (!revived && ResultButton(new Rect(205, 386, 139, 36),
                Application.isMobilePlatform ? "Watch ad  /  +3 slots" : "Revive  +3 slots"))
        {
            rewardUnavailable = false;
            if (ads == null || !ads.TryShowReward(Revive))
                rewardUnavailable = true;
        }
        if (insufficientGold)
            GUI.Label(new Rect(56, 420, 288, 16), "Not enough gold", centerStyle);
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
        var sampleArt = IsReferenceBoard && level <= 10;
        Fill(new Rect(area.x - 4, area.y - 4, area.width + 8, area.height + 8), sampleArt ? Paper : Ink);
        Fill(area, sampleArt ? new Color32(239, 226, 211, 255) : Soil);
        if (Event.current.type == EventType.Repaint)
            DrawBoardTexture(area);

        if (!showReference && (booster == Booster.Gun || booster == Booster.Ufo) &&
            GUI.Button(area, GUIContent.none, GUIStyle.none))
        {
            var pointer = Event.current.mousePosition - area.position;
            var y = Mathf.FloorToInt(pointer.y / CellPitch + boardView.y);
            var scale = BoardDepthScale(Mathf.Clamp01(pointer.y / area.height));
            var localX = (pointer.x - area.width * 0.5f) / scale + area.width * 0.5f;
            if (localX < 0 || localX >= area.width)
                return;
            var x = Mathf.FloorToInt(localX / CellPitch + boardView.x);
            if (x < 0 || x >= Size || y < 0 || y >= Size)
                return;
            UseOnBoard(PixelOwner(y * Size + x));
        }
    }

    private void DrawWorkerTrips()
    {
        if (!hasTargets || Event.current.type != EventType.Repaint)
            return;
        var now = settingsOpen ? settingsOpenedAt : Time.unscaledTime;
        foreach (var robot in workerTrips)
        {
            var exit = robot.Exiting ? Mathf.InverseLerp(robot.ExitEnd - RobotExitDuration * MovementTimeScale, robot.ExitEnd, now) : 0f;
            var hover = AircraftHoverOffset(aircraftAnimationTime, robot.Bay);
            var position = new Vector2(TraySlotX(robot.Bay) + TraySlotWidth * 0.5f, TrayTop + 18.5f);
            var point = robot.Exiting
                ? Vector2.Lerp(robot.FiringPoint, new Vector2(robot.Tray.x < 200 ? -25 : 425, TrayTop), exit)
                : position + hover;
            var scale = Mathf.Clamp(0.9f + CellPitch / 32f, 1.1f, 1.55f);
            var bounds = new Rect(point.x - 14 * scale, point.y - 17 * scale, 28 * scale, 32 * scale);
            DrawAircraftThrusters(bounds, aircraftAnimationTime, robot.Bay);
            DrawAircraft(bounds, BlockColor(robot.Color));
            if (robot.Rule == BlockRule.Fire)
                DrawFireMark(new Rect(bounds.xMax - 12, bounds.y + 3, 10, 10));
            if (robot.Target != Empty)
            {
                var shot = Mathf.InverseLerp(robot.Hit - ProjectileDuration * MovementTimeScale, robot.Hit, now);
                var projectile = Vector2.Lerp(new Vector2(point.x, point.y - 16 * scale), robot.TargetPoint, shot);
                Fill(new Rect(projectile.x - 3, projectile.y - 5, 6, 10), BlockColor(robot.Color));
            }
            if (robot.Exiting && exit < 0.35f)
            {
                var flash = (1f - exit / 0.35f) * 20f;
                Fill(new Rect(point.x - flash, point.y - 2, flash * 2, 4), Palette[1]);
            }
        }
    }

    private static readonly Rect MapArea = new Rect(28, 69, 344, 344);
    private Rect boardView;
    private const float TrayTop = 437f;
    private const float LaneTop = 485f;
    private static float BoardDepthScale(float depth) => Mathf.Lerp(0.94f, 1f, Mathf.Clamp01(depth));
    private float CellPitch => MapArea.width / boardView.width;

    private void UpdateBoardView()
    {
        var minX = Size;
        var minY = Size;
        var maxX = -1;
        var maxY = -1;
        for (var cell = 0; cell < board.Length; cell++)
        {
            if (board[cell] == Empty && pixelRules[cell] != PixelRule.Lake && !IsWoodCovered(cell) && !IsCaveCovered(cell))
                continue;
            var x = cell % Size;
            var y = cell / Size;
            minX = Mathf.Min(minX, x);
            maxX = Mathf.Max(maxX, x);
            minY = Mathf.Min(minY, y);
            maxY = Mathf.Max(maxY, y);
        }
        if (maxX < 0)
        {
            boardView = new Rect(0, 0, Size, Size);
            return;
        }
        var side = Mathf.Min(Size, Mathf.Max(maxX - minX + 1, maxY - minY + 1) + 1f);
        var centerX = (minX + maxX + 1f) * 0.5f;
        var centerY = (minY + maxY + 1f) * 0.5f;
        boardView = new Rect(Mathf.Clamp(centerX - side * 0.5f, 0, Size - side),
            Mathf.Clamp(centerY - side * 0.5f, 0, Size - side), side, side);
    }

    private Vector2 CellPosition(int cell)
    {
        var y = (cell / Size - boardView.y) * CellPitch;
        var x = (cell % Size - boardView.x) * CellPitch - MapArea.width * 0.5f;
        return new Vector2(MapArea.center.x + x * BoardDepthScale(y / MapArea.height), MapArea.y + y);
    }

    private Color BlockColor(int color)
    {
        if (IsFireChannel(color)) return new Color32(247, 114, 49, 255);
        if (IsReferenceBoard && level <= 10 && color >= 0)
            return PantryCampaignBoard.SkyColor(level, color);
        return color < Palette.Length ? Palette[color] :
            Color.HSVToRGB(Mathf.Repeat(0.11f + color * 0.61803399f, 1f), 0.55f, color % 2 == 0 ? 1f : 0.72f);
    }

    private void DrawQueue()
    {
        for (var bay = 0; bay < DisplayedBayCount; bay++)
        {
            var x = TraySlotX(bay);
            var rect = new Rect(x, TrayTop, TraySlotWidth, 37);
            if (bay >= OpenBayCount)
            {
                Fill(rect, Soil);
                GUI.Label(rect, "LOCK", buttonStyle);
                continue;
            }
            Fill(rect, workerTrips.Exists(robot => robot.Bay == bay && !robot.Exiting) ? Palette[1] : Sand);
            Fill(new Rect(x + 2, TrayTop + 2, TraySlotWidth - 4, 33), Paper);
        }
    }

    private void DrawTrayCounters()
    {
        for (var bay = 0; bay < OpenBayCount; bay++)
        {
            var block = queue[bay];
            if (block.Remaining <= 0)
                continue;
            var x = TraySlotX(bay);
            Fill(new Rect(x + TraySlotWidth * 0.5f - 10, TrayTop + 21, 20, 13), Paper);
            GUI.Label(new Rect(x, TrayTop + 21, TraySlotWidth, 14), block.Remaining.ToString(), counterStyle);
        }
    }

    private float TraySlotWidth => 345f / DisplayedBayCount - 5;
    private float TraySlotX(int bay) => 30 + bay * (TraySlotWidth + 5);

    private void DrawLanes()
    {
        var width = Mathf.Min(80f, 354f / pending.Length - 10f);
        const float gap = 10f;
        var start = 200f - (pending.Length * width + (pending.Length - 1) * gap) / 2f;
        for (var lane = 0; lane < pending.Length; lane++)
        {
            var x = start + lane * (width + gap);
            var blocks = pending[lane];
            for (var row = 0; row < PantryLevelCatalog.BlockRows; row++)
            {
                var depth = Mathf.Lerp(0.88f, 1f, row / 3f);
                var bounds = new Rect(200 + (x + width * 0.5f - 200) * depth - width * 0.5f * depth,
                    LaneTop + row * 39, width * depth, 36);
                if (row >= blocks.Count)
                    continue;
                var block = blocks[row];
                if (block.Rule == BlockRule.Hammer)
                {
                    var shaft = new Rect(bounds.center.x - 2, bounds.y + 5, 4, 22);
                    Fill(shaft, new Color32(137, 84, 48, 255));
                    Fill(new Rect(bounds.center.x - 10, bounds.y + 3, 20, 8), new Color32(162, 175, 185, 255));
                    GUI.Label(new Rect(bounds.x, bounds.y + bounds.height - 13, bounds.width, 13), "HAMMER", counterStyle);
                    var canPickHammer = booster == Booster.CherryPick || (booster == Booster.None && row == 0);
                    if (canPickHammer && GUI.Button(bounds, GUIContent.none, GUIStyle.none))
                    {
                        SendBlock(lane, row);
                        break;
                    }
                    continue;
                }
                if (block.Rule == BlockRule.Clamp)
                {
                    Fill(bounds, Soil);
                    Fill(new Rect(bounds.x + 3, bounds.y + 3, 5, bounds.height - 6), Sand);
                    Fill(new Rect(bounds.xMax - 8, bounds.y + 3, 5, bounds.height - 6), Sand);
                    GUI.Label(bounds, "CLAMP", buttonStyle);
                    if (row == 0 && GUI.Button(bounds, GUIContent.none, GUIStyle.none))
                    {
                        SendBlock(lane, row);
                        break;
                    }
                    continue;
                }
                var hidden = (block.Rule == BlockRule.Hidden || block.Rule == BlockRule.Pipe || block.InPipe) && row > 0;
                var color = hidden ? Sand : BlockColor(block.Color);
                if (block.InPipe)
                {
                    Fill(new Rect(bounds.x + 4, bounds.y + 2, bounds.width - 8, bounds.height - 4), BoardRim);
                    Fill(new Rect(bounds.x + 7, bounds.y + 5, bounds.width - 14, bounds.height - 10), Sand);
                }
                DrawAircraft(new Rect(bounds.center.x - 24, bounds.y, 48, bounds.height), color);
                if (!hidden && block.Rule == BlockRule.Wrapped) DrawAircraftWrap(bounds);
                if (!hidden && block.Rule == BlockRule.Fire)
                    DrawFireMark(new Rect(bounds.x + 3, bounds.y + 2, 10, 10));
                if (block.Rule == BlockRule.Curse)
                {
                    var symbol = new Rect(bounds.x + 3, bounds.y + 2, 12, 12);
                    Fill(symbol, Palette[0]);
                    Fill(new Rect(symbol.x + 2, symbol.y + 3, 2, 2), Paper);
                    Fill(new Rect(symbol.x + 8, symbol.y + 3, 2, 2), Paper);
                    Fill(new Rect(symbol.x + 3, symbol.y + 8, 6, 2), Paper);
                }
                var text = DescribeBlock(block, row);
                if (IsCursedByAdjacentSource(lane, row))
                    text = "CURSED";
                var badgeWidth = Mathf.Min(bounds.width, text.Length > 3 ? 52 : 22);
                var badge = new Rect(bounds.center.x - badgeWidth * 0.5f, bounds.y + bounds.height - 15, badgeWidth, 14);
                Fill(badge, IsCursedByAdjacentSource(lane, row) ? Palette[0] : Paper);
                GUI.Label(badge, text, counterStyle);
                if (block.LockCount > 0 && block.LockColor >= 0)
                    Fill(new Rect(bounds.x + 3, bounds.y + 3, 9, 9), KeyMarkerColor(block.LockColor));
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
        const float margin = 4f;
        const float gap = 4f;
        var width = (ingameSafeBounds.width - margin * 2 - gap * 3) / 4;
        var bounds = new Rect(ingameSafeBounds.xMin + margin + index * (width + gap),
            ingameSafeBounds.yMax - margin - 42, width, 42);
        var used = option == Booster.AddSlot && boosterUsed[(int)option];
        var enabled = !used && available && !levelCleared;
        var selected = booster == option;
        Fill(bounds, selected ? Palette[3] : enabled ? Plum : Soil);
        GUI.Label(new Rect(bounds.x, bounds.y + 3, bounds.width, 15), label, buttonStyle);
        GUI.Label(new Rect(bounds.x, bounds.y + 17, bounds.width, 15),
            used ? "-" : boosterInventory[(int)option] > 0 ? boosterInventory[(int)option].ToString() : "+", buttonStyle);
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





