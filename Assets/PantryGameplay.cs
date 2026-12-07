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
    private static readonly Color ArtworkOutlineInk = new Color32(52, 40, 68, 255);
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
        public bool CollectorChecked;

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
            CollectorChecked = false;
        }
    }

    private int[] board;
    private readonly AntBlock[] queue = new AntBlock[BayCount + 1 + ReviveBays];
    private readonly bool[] boosterUsed = new bool[5];
    private List<AntBlock>[] pending;
    private const int MaxVisibleLaneRows = PantryLevelCatalog.BlockRows;
    private const float LaneSlideDuration = 0.32f;
    private float laneBoosterTop = 629f;
    private Vector2[,] laneSlides;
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
    private int artworkOutlineColor = Empty;
    private static Font pantryFont;
    private static Font PantryFont => pantryFont != null ? pantryFont : pantryFont = Resources.Load<Font>("Baloo2-Bold");
    private int total;
    private int remaining;
    private bool levelCleared;
    private float victoryPopupAt;
    private int levelColorCount;
    private int[] reservedHits;
    private bool hasTargets;
    private const int AutoDoubleSpeedAircraftLimit = 5;
    private bool doubleSpeed;
    private bool endgameSpeedHandled;
    private bool autoSpeedActive;
    private bool revived;
    private bool reviewingLoss;
    private PantryAds ads;
    private bool rewardUnavailable;
    private float BiteInterval => Mathf.Max(MinimumRoundTrip,
        2f * Mathf.Clamp(27f / total, 0.008f, 0.085f) / BaseBiteSpeed) / (doubleSpeed ? 2f : 1f);
    private bool lost;
    private int lockedClampBays;
    private Rect screenBounds;
    private float aircraftAnimationTime;
    private const float PixelImpactDuration = 0.12f;
    private const float PixelBreakDuration = 0.19f;
    private readonly List<PixelImpact> pixelImpacts = new List<PixelImpact>(32);

    private struct PixelImpact
    {
        public Vector2 Center;
        public Color Color;
        public float Size;
        public float StartedAt;
        public bool Broken;
    }
    private Booster booster;
    private int DisplayedBayCount => BayCount + (boosterUsed[(int)Booster.AddSlot] ? 1 : 0) +
        (revived ? ReviveBays : 0);
    private int OpenBayCount => DisplayedBayCount - lockedClampBays;

    private void Awake()
    {
        selectedAircraft = Mathf.Clamp(PlayerPrefs.GetInt(AircraftDesignKey), 0, AircraftDesigns.Length - 1);
        ads = gameObject.AddComponent<PantryAds>();
        LoadBoosterInventory();
        LoadHearts();
        InitializeAudio();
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
        ReleaseMechanicColors();
        resultVersion++;
        attemptCharged = false;
        playedWinSound = false;
        playedLossSound = false;
        musicDuckUntil = 0f;
        reviveOfferOpen = false;
        pixelImpacts.Clear();
        pendingBombBlasts.Clear();
        lesson = parts[part];
        var data = IsReferenceBoard ? PantryCampaignBoard.Create(level, referenceProfile) :
            IsFireIntroduction ? PantryCampaignBoard.CreateFireIntroduction() :
            lesson == Lesson.Worm ? PantryCampaignBoard.CreateWormPractice() :
            lesson == Lesson.SuperCave ? PantryCampaignBoard.CreateSuperCavePractice() :
            lesson == Lesson.PixelCrate ? PantryPixelCrateLayout.CreatePractice() :
            lesson == Lesson.BoxCollector ? PantryBoxCollectorLayout.CreatePractice() :
            lesson == Lesson.PixelArmor ? PantryCampaignBoard.CreateArmorIntroduction() :
            lesson == Lesson.Conveyor ? PantryCampaignBoard.CreateConveyorIntroduction() :
            lesson == Lesson.ColorGate ? PantryCampaignBoard.CreateColorGateIntroduction() :
            lesson == Lesson.PixelBomb ? PantryCampaignBoard.CreatePixelBombIntroduction() :
            lesson == Lesson.SymmetricPixel ? PantryCampaignBoard.CreateSymmetricPixelIntroduction() :
            lesson == Lesson.Piercing ? PantryCampaignBoard.CreatePiercingPractice() :
            lesson == Lesson.FortressCore ? PantryCampaignBoard.CreateFortressPractice() :
            practice ? PantryLevelCatalog.Create(level) : PantryLevelCatalog.CreateCampaign(level, part);
        Size = data.Size;
        board = data.Pixels;
        artworkOutlineColor = data.ArtworkOutlineColor;
        ResetWood();
        ResetCaves();
        ResetIceCovers();
        ResetHiddenKeys();
        ResetVines();
        armorAmmoRemaining = null;
        pixelWorms.Clear();
        counts = data.Counts;
        total = 0;
        foreach (var count in counts)
            total += count;
        pending = new List<AntBlock>[data.Lanes.Length];
        laneSlides = new Vector2[pending.Length, MaxVisibleLaneRows];
        conveyorLanes = data.ConveyorLanes;
        conveyorSlides = conveyorLanes != null ? new Vector2[pending.Length] : null;
        symmetricPairs = null;
        fortressCore = Empty;
        fortressGuards = null;
        fortressOpen = false;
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
        ratingPromptOpen = false;
        ResetWorkerTrips();
        if (autoSpeedActive) doubleSpeed = false;
        autoSpeedActive = false;
        endgameSpeedHandled = false;

        lost = false;
        revived = false;
        reviewingLoss = false;
        rewardUnavailable = false;
        winRewardGranted = false;
        boostedWin = false;
        purchaseBooster = Booster.None;
        insufficientGold = false;
        Array.Clear(boosterUsed, 0, boosterUsed.Length);
        booster = Booster.None;
        lockedClampBays = 0;
        InitializeLesson();
        if (lesson == Lesson.Piercing)
            MarkBlock(0, 0, BlockRule.Piercing);
        if (IsReferenceBoard || lesson == Lesson.SuperCave || lesson == Lesson.PixelCrate ||
            lesson == Lesson.BoxCollector || lesson == Lesson.ColorGate || lesson == Lesson.PixelBomb ||
            lesson == Lesson.SymmetricPixel || lesson == Lesson.FortressCore)
        {
            pixelHp = data.PixelPoints;
            pixelOwners = data.PixelOwners;
            AddSuperCaves(data.SuperCaves);
            AddPixelCrates(data.PixelCrates);
            AddBoxCollectors(data.BoxCollectors);
            AddColorGates(data.ColorGates);
            if (data.BombPixels != null)
                foreach (var cell in data.BombPixels) pixelRules[cell] = PixelRule.Bomb;
            SetSymmetricPairs(data.SymmetricPairs);
            if (data.Fortress.HasValue)
            {
                var fortress = data.Fortress.Value;
                AddFortress(fortress.Anchor, fortress.Guards);
            }
        }
        if (IsReferenceBoard && !IsArmorIntroduction && conveyorLanes == null &&
            data.ColorGates == null && data.BombPixels == null)
        {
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
                ApplyReferenceWorms();
                ApplyReferenceCaves();
                ApplyReferenceIceCovers();
                ApplyReferenceLakes();
                ApplyReferenceMergeGroups();
                ApplyReferenceAutoPlanes();
                ApplyReferenceWrappedPlanes();
                ApplyReferenceHiddenKeys();
                ExtendWormBodies();
                PlaceVines(VineProfile(level));
                ApplyReferenceSymmetricPixels();
                ApplyReferencePiercingPlane();
                ApplyReferenceFortress();
                FitCampaignFreezeToQueue();
                ApplyLinkOpening();
            }
            remaining = total;
        }
        if (IsArmorIntroduction)
            InitializePixelArmor(data);
        if (IsFireIntroduction)
        {
            pixelHp = data.PixelPoints;
            total = 0;
            foreach (var color in board) if (color != Empty) total++;
            remaining = total;
            levelColorCount = 1;
        }
        if (!IsReferenceBoard && lesson == Lesson.Worm)
        {
            pixelHp = data.PixelPoints;
            total = 0;
            foreach (var color in board) if (color != Empty) total++;
            remaining = total;
            levelColorCount = 2;
            AddWorm(4 * Size + 4, 4);
            ExtendWormBodies();
        }
        if (!IsReferenceBoard && lesson == Lesson.PixelCrate)
        {
            total = CaveStoredPixelCount + data.PixelCrates.Length;
            remaining = total;
        }
        UpdateBoardView();
        RefreshOutside();
    }

    private void SendBlock(int lane, int index)
    {
        if (!CanSendBlock(lane, index))
            return;
        VibrateIfEnabled();
        var rule = pending[lane][index].Rule;
        if (rule == BlockRule.Hammer)
        {
            RemovePendingAircraft(lane, index);
            if (booster == Booster.CherryPick) ConsumeBooster(Booster.CherryPick);
            HitWood();
            RefreshOutside();
            TryDispatchAuto();
            FindNextBites();
            return;
        }
        if (rule == BlockRule.Clamp)
        {
            RemovePendingAircraft(lane, index);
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
        if (levelCleared)
            return;
        if (boosterInventory[(int)option] == 0)
        {
            OpenBoosterPurchase(option);
            return;
        }
        if ((option == Booster.AddSlot && boosterUsed[(int)option]) ||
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
        PlaySound(SoundCue.Booster);
        boosterUsed[(int)option] = true;
        boosterInventory[(int)option]--;
        PlayerPrefs.SetInt(BoosterKey + (int)option, boosterInventory[(int)option]);
        SaveEconomy();
        booster = Booster.None;
    }

    private void UseOnBoard(int selected)
    {
        if ((booster != Booster.Gun && booster != Booster.Ufo) || board[selected] == Empty ||
            IsWoodCovered(selected) || IsCaveCovered(selected) || IsIceCovered(selected) || IsVineCovered(selected) ||
            IsFortressLocked(PixelOwner(selected)))
            return;
        CancelWaitingWorkers();
        var color = board[selected];
        for (var cell = 0; cell < board.Length; cell++)
        {
            if (board[cell] == Empty || IsWoodCovered(cell) || IsCaveCovered(cell) ||
                IsIceCovered(cell) || IsVineCovered(cell))
                continue;
            var matches = booster == Booster.Ufo ? board[cell] == color :
                Mathf.Abs(cell % Size - selected % Size) <= 1 &&
                Mathf.Abs(cell / Size - selected / Size) <= 1;
            if (!matches)
                continue;
            var owner = PixelOwner(cell);
            if (IsFortressLocked(owner)) continue;
            if (pixelRules[owner] == PixelRule.Armor && !BreakArmorWithBooster(owner))
                continue;
            while (pixelHp[owner] > 0)
            {
                SpendMatchingCapacity(board[cell]);
                DamagePixel(cell);
            }
        }
        ResolvePixelBombs();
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
                        BeginWorkerExit(trip, Time.unscaledTime);
                        break;
                    }
            }
            return;
        }
        for (var laneIndex = 0; laneIndex < pending.Length; laneIndex++)
        {
            var lane = pending[laneIndex];
            var index = lane.FindIndex(block => block.Color == color);
            if (index < 0)
                continue;
            var block = lane[index];
            block.Remaining--;
            if (block.Remaining == 0)
            {
                RemovePendingAircraft(laneIndex, index);
                RecordCollectorPlane(block);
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
        UpdateAudio();
        if (atHome || settingsOpen || tutorialOpen || heartShopOpen || purchaseBooster != Booster.None)
            return;
        aircraftAnimationTime += Time.unscaledDeltaTime;
        pixelImpacts.RemoveAll(impact => aircraftAnimationTime - impact.StartedAt >=
            (impact.Broken ? PixelBreakDuration : PixelImpactDuration));
        var now = Time.unscaledTime;
        var releasedCaveBatch = OpenReadySuperCaves();
        if (releasedCaveBatch)
            RefreshOutside();
        TryDispatchAuto();
        UpdateEndgameSpeed(now);
        if (!hasTargets)
        {
            if (releasedCaveBatch) FindNextBites();
            return;
        }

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
            var owner = PixelOwner(robot.Target);
            reservedHits[owner]--;
            var color = robot.ArmorShot ? ArmorImpactColor : GetPixelColor(owner, board[owner]);
            var broken = false;
            if (robot.ArmorShot)
                DamagePixelArmor(owner, robot.Color);
            else
                broken = DamagePixel(robot.Target);
            robot.ArmorShot = false;
            AddPixelImpact(robot.TargetPoint, color, broken);
            removed |= broken;
            robot.Target = Empty;
            Array.Clear(noReachableTarget, 0, noReachableTarget.Length);
            if (!robot.Exiting && queue[robot.Bay].Remaining == 0)
            {
                queue[robot.Bay] = default;
                BeginWorkerExit(robot, now);
            }
        }
        var blasted = ResolvePixelBombs();
        if (OpenReadyVineSections() || removed || blasted)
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
            var nearestIsKey = false;
            var canShootArmor = HasArmorAmmo(block.Color);
            for (var cell = 0; cell < board.Length; cell++)
            {
                var matches = pixelRules[cell] == PixelRule.Armor ?
                    canShootArmor && reservedHits[cell] == 0 : board[cell] == block.Color;
                if (!matches || IsWoodCovered(cell) || IsCaveCovered(cell)) continue;
                var owner = PixelOwner(cell);
                if (reservedHits[owner] >= pixelHp[owner] || !CanEat(owner, block.Rule)) continue;
                var distance = routeDistance[routeApproach[cell]];
                if (distance < 0 && block.Rule == BlockRule.Piercing)
                    distance = PiercingDistance(cell);
                if (distance < 0) continue;
                var targetsKey = IsRequiredCampaignKey(owner);
                if ((!targetsKey && nearestIsKey) || (targetsKey == nearestIsKey && distance >= nearestDistance)) continue;
                closest = cell;
                nearestDistance = distance;
                nearestIsKey = targetsKey;
            }
            if (closest == Empty)
            {
                noReachableTarget[bay] = true;
                continue;
            }
            reservedHits[PixelOwner(closest)]++;
            robot.Target = closest;
            robot.PiercingShot = block.Rule == BlockRule.Piercing && !IsExposed(closest);
            robot.ArmorShot = pixelRules[closest] == PixelRule.Armor;
            if (robot.ArmorShot) armorAmmoRemaining[block.Color]--;
            robot.TargetPoint = WorkerDestination(closest);
            var aircraft = WorkerFlightPosition(robot, now);
            robot.ShotOrigin = aircraft + (robot.TargetPoint - aircraft).normalized * 12f;
            robot.ShotAt = now;
            PlaySound(SoundCue.Shot);
            queue[bay].Remaining--;
            var model = AircraftDesigns[robot.Design];
            var boostedShot = (model.Ability == AircraftAbility.OpeningShot && !robot.HasFired) ||
                (model.Ability == AircraftAbility.LastShot && queue[bay].Remaining == 0);
            robot.Hit = now + model.ShotTravelTime * (boostedShot ? .70f : 1f) * MovementTimeScale;
            robot.NextShot = now + model.ShotInterval * MovementTimeScale;
            robot.HasFired = true;
            if (queue[bay].Remaining == 0)
            {
                // The aircraft has fired its last shot: free the slot immediately,
                // but retain the trip until the projectile reaches its target.
                queue[bay] = default;
                BeginWorkerExit(robot, now);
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
        lost = !levelCleared && !canStillProgress && !HasPendingSuperCaveRelease() && !HasPlayableBlock(false);
        if (lost)
            ChargeAttempt();
        if (!lost || !wasLost)
            reviewingLoss = false;
    }

    private const float WorkerTravelSpeed = 0.75f;
    private float TripDuration(float distance) => BiteInterval * (1f + distance / 420f) / WorkerTravelSpeed;

    private Vector2 WorkerStart(int bay) => TraySlotBounds(bay).center;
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
        if (clearingLocalData)
            return;

        UpdateButtonPress();
        if (titleStyle == null)
        {
            titleStyle = MakeStyle(36, Ink, TextAnchor.MiddleLeft);
            leftStyle = MakeStyle(13, Ink, TextAnchor.MiddleLeft);
            centerStyle = MakeStyle(13, Ink, TextAnchor.MiddleCenter);
            buttonStyle = MakeStyle(15, Paper, TextAnchor.MiddleCenter);
            statusStyle = MakeStyle(12, Ink, TextAnchor.MiddleLeft);
            statusStyle.wordWrap = true;
            counterStyle = MakeStyle(11, Ink, TextAnchor.MiddleCenter);
        }

        RefreshHearts(HeartClock);
        const float width = 400;
        const float height = 704;
        var safe = PantryAds.ContentArea(Screen.safeArea, Screen.height);
        var scale = Mathf.Min(safe.width / width, safe.height / height);
        if (scale <= 0)
            return;
        var previous = GUI.matrix;
        var origin = new Vector2(safe.x + (safe.width - width * scale) * 0.5f,
            Screen.height - safe.yMax + (safe.height - height * scale) * 0.5f);
        screenBounds = new Rect(-origin.x / scale, -origin.y / scale,
            Screen.width / scale, Screen.height / scale);
        GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1));

        if (atHome)
            PaintHomeBackground(new Rect(0, 0, width, height));
        else
            PaintArt(screenBounds, "wood");
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            if (heartShopOpen)
                heartShopOpen = false;
            else if (purchaseBooster != Booster.None)
                CloseBoosterPurchase();
            else if (reviveOfferOpen)
                reviveOfferOpen = false;
            else if (clearDataConfirmationOpen)
                clearDataConfirmationOpen = false;
            else if (settingsOpen)
                CloseSettings();
            else if (dailyOpen)
                dailyOpen = false;
            else if (videoBarOpen)
                videoBarOpen = false;
            else if (levelPickerOpen)
                levelPickerOpen = false;
            else if (profileOpen)
                BackFromPlayerInfo();
            else if (queuedHomePopup != HomeIconPopup.None)
                queuedHomePopup = HomeIconPopup.None;
            else if (aircraftInfoIndex >= 0)
                aircraftInfoIndex = -1;
            else if (aircraftGalleryOpen)
                aircraftGalleryOpen = false;
            else if (tutorialOpen)
                CloseTutorial();
            else if (ratingPromptOpen)
                CloseRatingPrompt(false);
            else if (!atHome)
                ReturnHome();
            Event.current.Use();
        }
        var headerTop = (Screen.height - safe.yMax - origin.y) / scale + 4f;
        if (atHome)
        {
            DrawHome(headerTop);
            GUI.matrix = previous;
            return;
        }
        var previousEnabled = GUI.enabled;
        var showSettings = settingsOpen;
        var showTutorial = tutorialOpen;
        var showPurchase = purchaseBooster != Booster.None;
        var showResult = CanShowVictory(Time.unscaledTime) || (lost && !reviewingLoss);
        GUI.enabled = previousEnabled && !levelCleared && !showResult && !showSettings && !showPurchase && !showTutorial && !heartShopOpen;

        if (!showPurchase)
        {
            if (ArtButton(new Rect(9, headerTop, 44, 44), "gear", "Settings"))
                OpenSettings();
            ArtText(new Rect(100, headerTop, 200, 44), "Level " + level, 20, Cocoa);
            DrawSpeedButton(headerTop);
        }
        var contentBottom = (Screen.height - safe.yMin - origin.y) / scale;
        laneBoosterTop = contentBottom - BoosterButtonHeight - BoosterBottomPadding;
        DrawBoosters(laneBoosterTop);
        GUI.BeginGroup(new Rect(0, 0, width, contentBottom));
        DrawBoard();
        DrawQueue();
        DrawLanes();
        GUI.EndGroup();
        // Departing aircraft can cross the side margins of the gameplay layout.
        DrawWorkerTrips();
        GUI.BeginGroup(new Rect(0, 0, width, contentBottom));
        DrawPixelImpacts();
        DrawTrayCounters();
        GUI.EndGroup();
        if (Event.current.type == EventType.Repaint && levelCleared && workerTrips.Count == 0 &&
            !boardTextureDirty && float.IsPositiveInfinity(victoryPopupAt))
            victoryPopupAt = Time.unscaledTime + 0.20f;

        var nextLabel = HasNextPart ? "Next part" : IsMechanicPreview ? "Main board" :
            level < LevelLimit ? "Next level" : "Play again";
        GUI.enabled = previousEnabled;
        if (heartShopOpen)
            DrawHeartShop();
        else if (showTutorial)
            DrawTutorial();
        else if (showPurchase)
            DrawBoosterPurchase(headerTop);
        else if (showSettings)
            DrawSettings();
        else if (showResult)
            DrawResultPopup(nextLabel);
        GUI.matrix = previous;
    }

    private void DrawSpeedButton(float headerTop)
    {
        const string tooltip = "Toggle speed";
        var bounds = new Rect(320, headerTop, 71, 44);
        var face = new Rect(bounds.x, bounds.y + 4, bounds.width, 36);
        var outline = new Color32(32, 66, 12, 255);
        PaintArt(PressedButtonArt(bounds, tooltip, face), "green",
            GUI.enabled ? Color.white : new Color(.62f, .62f, .62f), shadow: true);
        ArtText(PressedButtonArt(bounds, tooltip, new Rect(327, face.y, 13, face.height)), "\u25B6", 15, Color.white, outline);
        ArtText(PressedButtonArt(bounds, tooltip, new Rect(338, face.y, 13, face.height)), "\u25B6", 15, Color.white, outline);
        ArtText(PressedButtonArt(bounds, tooltip, new Rect(351, face.y, 34, face.height)),
            doubleSpeed ? "2×" : "1×", 18, Color.white, outline);
        if (AudioButton(bounds, tooltip))
            ToggleSpeed();
    }

    private void UpdateEndgameSpeed(float now)
    {
        if (endgameSpeedHandled || levelCleared || lost) return;

        var aircraft = 0;
        foreach (var block in queue)
            if (IsRemainingAircraft(block) && ++aircraft > AutoDoubleSpeedAircraftLimit)
                return;
        foreach (var column in pending)
            foreach (var block in column)
                if (IsRemainingAircraft(block) && ++aircraft > AutoDoubleSpeedAircraftLimit)
                    return;

        if (aircraft == 0) return;
        endgameSpeedHandled = true;
        if (doubleSpeed) return;
        autoSpeedActive = true;
        SetDoubleSpeed(true, now);
    }

    private static bool IsRemainingAircraft(AntBlock block) =>
        block.Remaining > 0 && block.Rule != BlockRule.Clamp && block.Rule != BlockRule.Hammer;

    private void ToggleSpeed()
    {
        autoSpeedActive = false;
        SetDoubleSpeed(!doubleSpeed, Time.unscaledTime);
    }

    private void SetDoubleSpeed(bool enabled, float now)
    {
        if (doubleSpeed == enabled) return;
        doubleSpeed = enabled;
        ShiftWorkerTimers(now, doubleSpeed ? 0.5f : 2f, 0);
    }

    private void Revive()
    {
        if (!lost || revived)
            return;
        revived = true;
        playedLossSound = false;
        reviveOfferOpen = false;
        reviewingLoss = false;
        TryDispatchAuto();
        FindNextBites();
    }

    private int resultVersion;
    private bool boostedWin;

    private void DrawResultPopup(string nextLabel)
    {
        if (levelCleared && (ratingPromptOpen || TryOpenRatingPrompt()))
        {
            DrawRatingPrompt();
            return;
        }

        DimScreen();
        if (levelCleared)
        {
            var actionY = !winRewardGranted ? 237 : boostedWin ? 377 : 450;
            var victoryPanel = Rect.MinMaxRect(33, 146, 367, actionY + 52 + 38);
            DrawVictoryFireworks(Time.unscaledTime - victoryPopupAt);
            DrawRaisedPopup(victoryPanel, "Level Complete!", 31);
            if (PopupCloseButton(victoryPanel, "Back to Home"))
            {
                ReturnHome();
                return;
            }
            if (winRewardGranted)
            {
                PaintCoin(new Rect(146, 213, 108, 98), pile: true);
                ArtText(new Rect(140, 316, 120, 45), (boostedWin ? WinAdMultiplier * WinGold : WinGold).ToString(),
                    33, Color.white, Cocoa);
                if (!boostedWin &&
                    ArtButton(new Rect(117, 377, 166, 52), "play", "Watch an ad to triple coins",
                        $"▶ ×{WinAdMultiplier} Coins", 20))
                {
                    var version = resultVersion;
                    rewardUnavailable = ads == null || !ads.TryShowReward(() => AwardWinAdBonus(version));
                }
            }
            if (winRewardGranted && !boostedWin && rewardUnavailable)
                ArtText(new Rect(85, 428, 230, 20), "Reward ad unavailable", 14, Color.white, Cocoa);
            var actionLabel = nextLabel == "Next level" ? "Continue" : nextLabel;
            if (ArtButton(new Rect(130, actionY, 140, 52), "green", actionLabel, actionLabel, 20) &&
                RequireHeart())
                AdvanceLevel();
            return;
        }

        if (!reviveOfferOpen)
        {
            var failurePanel = new Rect(64, 164, 272, revived ? 288 : 348);
            DrawPopupSurface(failurePanel);
            DrawPopupTitle(failurePanel, "Level Failed");
            ArtText(new Rect(104, 228, 192, 28), "Level " + level, 17, Cocoa);
            if (PopupCloseButton(failurePanel, "Back to Home"))
                ReturnHome();
            PaintArt(new Rect(166, 270, 68, 62), "heart", shadow: true);
            ArtText(new Rect(166, 278, 68, 37), "−1", 25, Color.white, Cocoa);
            if (ArtButton(new Rect(122, 360, 156, 48), "green", "Try Again", "Try Again") &&
                RequireHeart())
                Restart();
            if (!revived && ArtButton(new Rect(122, 420, 156, 48), "orange", "Revive this attempt", "Revive"))
            {
                insufficientGold = false;
                rewardUnavailable = false;
                reviveOfferOpen = true;
            }
            return;
        }

        var outOfSpace = FindOpenBay() == Empty;
        var revivePanel = new Rect(64, 146, 272, 356);
        DrawPopupSurface(revivePanel);
        DrawPopupTitle(revivePanel, outOfSpace ? "Out of Space" : "No moves left", 24);
        if (PopupCloseButton(revivePanel, "Back to results"))
            reviveOfferOpen = false;
        PaintArt(new Rect(164, 208, 72, 73), "reviveIcon", shadow: true);
        ArtText(new Rect(239, 237, 48, 36), "+" + ReviveBays, 25, CoolInk);
        if (!revived)
        {
            if (ArtButton(new Rect(106, 291, 188, 48), "green", "Revive for 900 coins", "Revive / 900 Gold"))
            {
                if (SpendGold(900))
                    Revive();
            }
            if (ArtButton(new Rect(106, 349, 188, 48), "orange", "Revive with an ad", "Watch Ad"))
            {
                var version = resultVersion;
                rewardUnavailable = ads == null || !ads.TryShowReward(() =>
                {
                    if (version == resultVersion)
                        Revive();
                });
            }
        }
        if (insufficientGold || rewardUnavailable)
            ArtText(new Rect(75, 403, 250, 25),
                insufficientGold ? "Not enough gold" : "Reward ad unavailable", 15, CoolInk);
        if (ArtButton(new Rect(83, 440, 133, 44), "orange", "Review board", "Booster", 16))
        {
            reviveOfferOpen = false;
            reviewingLoss = true;
        }
        if (ArtButton(new Rect(226, 440, 91, 44), "green", "Home", "Home"))
            ReturnHome();
    }

    private void DrawBoard()
    {
        var area = MapArea;
        PaintArt(new Rect(area.x - 8, area.y - 8, area.width + 16, area.height + 17), "board");
        if (Event.current.type == EventType.Repaint)
            DrawBoardTexture(area);

        if (!showReference && (booster == Booster.Gun || booster == Booster.Ufo) &&
            GUI.Button(area, GUIContent.none, GUIStyle.none))
        {
            var pointer = Event.current.mousePosition - area.position;
            var y = Mathf.FloorToInt(pointer.y / CellPitch + boardView.y);
            var x = Mathf.FloorToInt(pointer.x / CellPitch + boardView.x);
            if (x < 0 || x >= Size || y < 0 || y >= Size)
                return;
            var cell = y * Size + x;
            var owner = PixelOwner(cell);
            UseOnBoard(pixelWorms.ContainsKey(owner) || pixelRules[owner] == PixelRule.Crate ? cell : owner);
        }
    }

    private void AddPixelImpact(Vector2 center, Color color, bool broken, float scale = 1f)
    {
        PlaySound(broken ? SoundCue.Break : SoundCue.Hit);
        pixelImpacts.Add(new PixelImpact
        {
            Center = center,
            Color = color,
            Size = Mathf.Clamp(CellPitch, 6f, 30f) * scale,
            StartedAt = aircraftAnimationTime,
            Broken = broken
        });
    }

    private void DrawPixelImpacts()
    {
        if (Event.current.type != EventType.Repaint)
            return;

        foreach (var impact in pixelImpacts)
        {
            var duration = impact.Broken ? PixelBreakDuration : PixelImpactDuration;
            var progress = Mathf.Clamp01((aircraftAnimationTime - impact.StartedAt) / duration);
            var fade = 1f - progress;
            var size = impact.Size;
            var flashSize = size * Mathf.Lerp(0.78f, 1.15f, progress);
            var flash = Color.Lerp(impact.Color, Color.white, 0.8f);
            flash.a = fade * fade * 0.82f;
            DrawBrickEffect(new Rect(impact.Center.x - flashSize * 0.5f, impact.Center.y - flashSize * 0.5f,
                flashSize, flashSize), flash);

            var fragments = impact.Broken ? 8 : 4;
            var travel = size * (impact.Broken ? 0.95f : 0.48f) * (1f - fade * fade);
            for (var index = 0; index < fragments; index++)
            {
                var angle = (index + 0.5f) * (2f * Mathf.PI / fragments);
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var offset = direction * (size * 0.16f + travel * (index % 2 == 0 ? 1f : 0.72f));
                offset.y += size * 0.35f * progress * progress;
                var center = impact.Center + offset;
                var shardSize = Mathf.Max(1f, size * (impact.Broken ? 0.24f : 0.14f) * fade);
                var shard = Color.Lerp(impact.Color, Color.white, index % 2 == 0 ? 0.38f : 0.12f);
                shard.a = fade;
                DrawBrickEffect(new Rect(center.x - shardSize * 0.5f, center.y - shardSize * 0.5f,
                    shardSize, shardSize), shard);
            }
        }
    }

    private void DrawWorkerTrips()
    {
        if (!hasTargets || Event.current.type != EventType.Repaint)
            return;
        var now = settingsOpen ? settingsOpenedAt :
            purchaseBooster != Booster.None ? boosterPurchaseOpenedAt : Time.unscaledTime;
        foreach (var robot in workerTrips)
        {
            var exit = robot.Exiting ? Mathf.InverseLerp(robot.ExitStart, robot.ExitEnd, now) : 0f;
            var point = robot.Exiting ? WorkerExitPosition(robot, exit) : WorkerFlightPosition(robot, now);
            var direction = robot.Exiting
                ? WorkerExitPosition(robot, exit + 0.06f) - WorkerExitPosition(robot, exit - 0.06f)
                : WorkerFlightPosition(robot, now + 0.08f) - WorkerFlightPosition(robot, now - 0.08f);
            var heading = direction.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg : 0f;
            var scale = Mathf.Min((TraySlotPitch - 4f) / 28f, Mathf.Clamp(1.13f + CellPitch / 27f, 1.35f, 1.85f));
            var bounds = new Rect(point.x - 14 * scale, point.y - 17 * scale, 28 * scale, 32 * scale);
            var previousMatrix = GUI.matrix;
            var pivot = new Vector3(point.x, point.y, 0f);
            GUI.matrix = previousMatrix * Matrix4x4.TRS(pivot, Quaternion.Euler(0f, 0f, heading), Vector3.one) *
                Matrix4x4.Translate(-pivot);
            DrawAircraftThrusters(bounds, aircraftAnimationTime, robot.Bay);
            if (robot.Rule == BlockRule.Auto) PaintMechanic(bounds, "17.1", fit: true);
            if (!PaintMechanic(bounds, AircraftMechanicSprite(robot.Rule), BlockColor(robot.Color), fit: true))
                DrawAircraft(bounds, BlockColor(robot.Color), design: robot.Design);
            GUI.matrix = previousMatrix;
            if (robot.Target != Empty)
            {
                var shot = Mathf.InverseLerp(robot.ShotAt, robot.Hit, now);
                var projectile = Vector2.Lerp(robot.ShotOrigin, robot.TargetPoint, shot);
                if (robot.PiercingShot)
                    Fill(new Rect(projectile.x - 5, projectile.y - 7, 10, 14), PiercingMarkColor);
                Fill(new Rect(projectile.x - 3, projectile.y - 5, 6, 10), BlockColor(robot.Color));
            }
        }
    }

    private static readonly Rect MapArea = new Rect(48, 73, 304, 304);
    private Rect boardView;
    private const float TrayTop = 376f;
    private const float TraySlotDrop = 18f;
    private const float BoosterButtonHeight = 65f;
    private const float BoosterBottomPadding = 10f;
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
        var x = (cell % Size - boardView.x) * CellPitch;
        return MapArea.position + new Vector2(x, y);
    }

    private Color BlockColor(int color)
    {
        if (IsFireChannel(color)) return new Color32(247, 114, 49, 255);
        if (IsReferenceBoard && level <= 10 && color >= 0)
            return PantryCampaignBoard.SkyColor(level, color);
        if (color >= 0 && color == artworkOutlineColor)
            return ArtworkOutlineInk;
        return color < Palette.Length ? Palette[color] :
            Color.HSVToRGB(Mathf.Repeat(0.11f + color * 0.61803399f, 1f), 0.55f, color % 2 == 0 ? 1f : 0.72f);
    }

    private void DrawQueue()
    {
        for (var bay = 0; bay < DisplayedBayCount; bay++)
        {
            var rect = TraySlotBounds(bay);
            if (bay >= OpenBayCount)
            {
                PaintMechanic(rect, "10.1", fit: true);
                continue;
            }
            var occupied = workerTrips.Exists(robot => robot.Bay == bay && !robot.Exiting);
            PaintArt(rect, "slot", occupied ? new Color(1, .93f, .73f) : Color.white);
        }
    }

    private void DrawTrayCounters()
    {
        if (Event.current.type != EventType.Repaint) return;
        for (var bay = 0; bay < OpenBayCount; bay++)
        {
            var block = queue[bay];
            if (block.Remaining <= 0)
                continue;
            var trip = workerTrips.Find(robot => robot.Bay == bay && !robot.Exiting);
            var now = settingsOpen ? settingsOpenedAt :
                purchaseBooster != Booster.None ? boosterPurchaseOpenedAt : Time.unscaledTime;
            if (trip == null || now < trip.Ready) continue;

            var slot = TraySlotBounds(bay);
            var stand = new Rect(slot.x + slot.width * .10f, slot.y + slot.height * .22f,
                slot.width * .80f, slot.height * .56f);
            var color = BlockColor(block.Color);
            PaintPopupLayer(stand, Color.Lerp(color, Ink, .44f), 7f);
            var top = new Rect(stand.x + 1f, stand.y + 1f, stand.width - 2f, stand.height - 5f);
            PaintPopupLayer(top, color, 6f);
            ArtText(top, block.Remaining.ToString(), Mathf.Clamp(Mathf.RoundToInt(top.height * .78f), 10, 18),
                Paper, Ink);
        }
    }

    private const float TraySlotGap = 5f;
    private float TraySlotPitch => 345f / DisplayedBayCount;

    private Rect TraySlotBounds(int bay)
    {
        var originalSize = TraySlotPitch - TraySlotGap;
        var size = originalSize * 0.8f;
        var inset = (originalSize - size) * 0.5f;
        return new Rect(30f + bay * TraySlotPitch + inset, TrayTop + TraySlotDrop + inset, size, size);
    }

    private float LaneSlideOffset(int lane, int row) => GetSlideOffset(laneSlides[lane, row]);

    private float GetSlideOffset(Vector2 slide)
    {
        var remaining = 1f - Mathf.Clamp01((aircraftAnimationTime - slide.y) / LaneSlideDuration);
        return slide.x * remaining * remaining * remaining;
    }

    private void RemovePendingAircraft(int lane, int index)
    {
        var column = pending[lane];
        column.RemoveAt(index);
        if (index == 0 && conveyorSlides != null) conveyorSlides[lane] = Vector2.zero;
        for (var row = index; row < MaxVisibleLaneRows; row++)
        {
            var offset = row + 1 < MaxVisibleLaneRows ? LaneSlideOffset(lane, row + 1) : 0f;
            laneSlides[lane, row] = row < column.Count ? new Vector2(1f + offset, aircraftAnimationTime) : Vector2.zero;
        }
    }

    private const float LaneRowGap = 8f;

    private Rect PendingLaneArea(out float rowHeight)
    {
        const float gapAboveBoosters = 7f;
        const float maxRowHeight = 46f;
        const float originalMinGap = 10f;
        var laneBottom = laneBoosterTop - gapAboveBoosters;
        var totalGaps = (MaxVisibleLaneRows - 1) * LaneRowGap;
        var trayBottom = TraySlotBounds(0).yMax;
        var originalTrayBottom = trayBottom - TraySlotDrop;
        var preferredLaneTop = laneBottom - MaxVisibleLaneRows * maxRowHeight - totalGaps;
        var originalGap = Mathf.Max(originalMinGap, preferredLaneTop - originalTrayBottom);
        var laneTop = trayBottom + originalGap * 0.5f;
        rowHeight = Mathf.Min(maxRowHeight, (laneBottom - laneTop - totalGaps) / MaxVisibleLaneRows);
        var height = MaxVisibleLaneRows * rowHeight + totalGaps;
        return new Rect(0f, laneTop, 400f, height);
    }

    private Rect PendingAircraftBounds(int lane, int row, float rowHeight, bool animate = true)
    {
        const float columnGap = 10f;
        var width = Mathf.Min(80f, 354f / pending.Length - columnGap);
        var start = 200f - (pending.Length * width + (pending.Length - 1) * columnGap) * 0.5f;
        var horizontal = animate && row == 0 && conveyorSlides != null ? GetSlideOffset(conveyorSlides[lane]) : 0f;
        var vertical = animate ? LaneSlideOffset(lane, row) : 0f;
        var x = start + (lane + horizontal) * (width + columnGap);
        var y = (row + vertical) * (rowHeight + LaneRowGap);
        return new Rect(x, y, width, rowHeight);
    }

    private Vector2 PendingAircraftPosition(int lane, int row)
    {
        var area = PendingLaneArea(out var rowHeight);
        return area.position + PendingAircraftBounds(lane, Mathf.Min(row, MaxVisibleLaneRows - 1), rowHeight).center;
    }

    private void DrawLanes()
    {
        var area = PendingLaneArea(out var rowHeight);
        GUI.BeginGroup(area);
        DrawConveyor(rowHeight);
        DrawLaneConnections(rowHeight);
        for (var lane = 0; lane < pending.Length; lane++)
        {
            var blocks = pending[lane];
            for (var row = 0; row < Mathf.Min(blocks.Count, MaxVisibleLaneRows); row++)
            {
                var target = PendingAircraftBounds(lane, row, rowHeight);
                var block = blocks[row];
                var canPick = booster == Booster.CherryPick || (booster == Booster.None && row == 0);
                var bounds = canPick && CanSendBlock(lane, row) ? PressedButtonArt(target, "Aircraft", target) : target;
                if (block.Rule == BlockRule.Hammer)
                {
                    PaintMechanic(bounds, "12", fit: true);
                    if (canPick && GUI.Button(target, GUIContent.none, GUIStyle.none))
                    {
                        SendBlock(lane, row);
                        break;
                    }
                    continue;
                }
                if (block.Rule == BlockRule.Clamp)
                {
                    PaintMechanic(bounds, "10", fit: true);
                    if (row == 0 && GUI.Button(target, GUIContent.none, GUIStyle.none))
                    {
                        SendBlock(lane, row);
                        break;
                    }
                    continue;
                }
                var aircraftWidth = Mathf.Min(60f, bounds.width + 4f);
                DrawPendingAircraft(new Rect(bounds.center.x - aircraftWidth * 0.5f, bounds.y, aircraftWidth, bounds.height),
                    block, lane, row);
                var text = DescribeBlock(block, row);
                if (IsCursedByAdjacentSource(lane, row))
                    text = "CURSED";
                var ammo = block.Remaining.ToString();
                var showsAmmo = text == ammo ||
                    (!text.StartsWith("LOCK") && !text.StartsWith("ICE") &&
                     text.EndsWith(" " + ammo, StringComparison.Ordinal));
                if (showsAmmo)
                {
                    var spriteHeight = Mathf.Min(aircraftWidth, bounds.height);
                    var circleY = bounds.center.y + spriteHeight * .135f;
                    ArtText(new Rect(bounds.center.x - 15f, circleY - 7f, 30f, 14f),
                        ammo, Mathf.Clamp(Mathf.RoundToInt(spriteHeight * .28f), 9, 14), Paper, Ink);
                    text = text == ammo ? string.Empty : text.Substring(0, text.Length - ammo.Length - 1);
                }
                if (text.Length > 0 && text != "?")
                {
                    var badgeWidth = Mathf.Min(bounds.width, text.Length > 3 ? 52 : 22);
                    var badge = new Rect(bounds.center.x - badgeWidth * .5f, bounds.yMax - 9f, badgeWidth, 10f);
                    GUI.Label(badge, text, counterStyle);
                }
                if (block.LockCount > 0 && block.LockColor >= 0)
                    Fill(new Rect(bounds.x + 3, bounds.y + 3, 9, 9), KeyMarkerColor(block.LockColor));
                if (canPick && GUI.Button(target, GUIContent.none, GUIStyle.none))
                {
                    SendBlock(lane, row);
                    break;
                }
            }
        }
        GUI.EndGroup();
    }

    private void DrawBoosters(float boosterTop)
    {
        DrawBooster(boosterTop, 0, Booster.AddSlot, "Add Slot", true);
        DrawBooster(boosterTop, 1, Booster.CherryPick, "Cherry Pick", HasPlayableBlock(true));
        DrawBooster(boosterTop, 2, Booster.Gun, "Gun", true);
        DrawBooster(boosterTop, 3, Booster.Ufo, "UFO", true);
    }

    private void DrawBooster(float boosterTop, int index, Booster option, string label, bool available)
    {
        var bounds = new Rect(37 + index * 89, boosterTop, 62, BoosterButtonHeight);
        var used = option == Booster.AddSlot && boosterUsed[(int)option];
        var count = boosterInventory[(int)option];
        var enabled = !levelCleared && (count == 0 || (!used && available));
        var selected = booster == option;
        var previous = GUI.enabled;
        GUI.enabled = previous && (enabled || selected);
        if (ArtButton(bounds, "booster" + index, label))
            SelectBooster(option);
        var badge = PressedButtonArt(bounds, label, new Rect(bounds.xMax - 22, bounds.yMax - 15, 23, 20));
        GUI.enabled = previous;
        PaintArt(badge, selected ? "green" : "orange");
        ArtText(badge, count == 0 ? "+" : used ? "-" : count.ToString(), 13, Color.white, Cocoa);
    }

    private static GUIStyle MakeStyle(int size, Color color, TextAnchor anchor)
    {
        return new GUIStyle
        {
            font = PantryFont ?? GUI.skin.font,
            fontSize = size,
            fontStyle = FontStyle.Normal,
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
