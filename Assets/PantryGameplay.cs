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

        public bool IsLinkedTo(AntBlock other) => LinkGroup > 0 && LinkGroup == other.LinkGroup;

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
#if UNITY_EDITOR
    private string levelEntry = "1";
#endif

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
    private const int AutoEndgameAircraftLimit = 5;
    private bool endgameSpeedHandled;
    private bool autoSpeedActive;
    private bool revived;
    private bool reviewingLoss;
    private PantryAds ads;
    private bool rewardUnavailable;
    private float BiteInterval => Mathf.Max(MinimumRoundTrip,
        2f * Mathf.Clamp(27f / total, 0.008f, 0.085f) / BaseBiteSpeed) / GameplaySpeed;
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

    internal int AdsLevel => level;
    internal bool AdsAtHome => atHome && !AdsPopup;
    internal bool AdsPopup => settingsOpen || leaderboardOpen || profileOpen || dailyOpen ||
        goldShopOpen || heartShopOpen || LevelPickerOpen || aircraftGalleryOpen || battlePassOpen || streakOpen ||
        ClearDataConfirmationOpen || (!atHome &&
        (VictoryNextButtonReady(Time.unscaledTime) || (lost && reviewingLoss && !HasMechanicEffects)));

    private void Awake()
    {
        activeInstance = this;
#if UNITY_EDITOR || UNITY_ANDROID || UNITY_IOS
        gameObject.AddComponent<PantryFrameRate>();
#endif
        ads = gameObject.AddComponent<PantryAds>();
        InitializeGold();
        InitializeProfileName();
        PantryIap.EnsureInitialized();
        LoadBoosterInventory();
        LoadHearts();
        RecoverAbandonedAttempt();
        InitializeAudio();
        var camera = Camera.main;
        if (camera != null)
        {
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Ink;
        }
        OpenSavedLevel();
        LoadSpeedState();
        StartSession();
        InitializeLeaderboard();
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
        gameObject.AddComponent<PantryReminders>();
#endif
    }

#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
    internal bool ReminderPlayActive => attemptActive && !atHome && !levelCleared && !lost &&
        !waitingForEntryHeart && !DailyUnlockOpen && !AircraftUnlockOpen && !AttemptExitOpen &&
        !settingsOpen && !heartShopOpen && purchaseBooster == Booster.None;
#endif

    private void OpenLevel(int number)
    {
        level = number;
#if UNITY_EDITOR
        levelEntry = number.ToString();
#endif
        part = 0;
        showReference = false;
        ConfigureLevelParts();
        Restart();
        PrepareTutorial();
    }

    private void ResetBoardMechanics()
    {
        ResetMechanicEffects();
        pixelImpacts.Clear();
        pendingBombBlasts.Clear();
        ResetWood();
        ResetCaves();
        ResetIceCovers();
        ResetHiddenKeys();
        ResetVines();
        armorAmmoRemaining = null;
        pixelWorms.Clear();
        symmetricPairs = null;
        fortressCore = Empty;
        fortressGuards = null;
        fortressOpen = false;
    }

    private void Restart()
    {
        ResetBoardMechanics();
        ReleaseMechanicColors();
        resultVersion++;
        attemptCharged = false;
        playerDispatchedBlock = false;
        playedWinSound = false;
        playedLossSound = false;
        musicDuckUntil = 0f;
        reviveOfferOpen = false;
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
        artworkPalette = data.ArtworkPalette;
        if (!IsReferenceBoard)
            artworkPalette = new PantryPigments(level, practice).FitPalette(data.Counts);
        counts = data.Counts;
        total = 0;
        foreach (var count in counts)
            total += count;
        pending = new List<AntBlock>[data.Lanes.Length];
        laneSlides = new Vector2[pending.Length, MaxVisibleLaneRows];
        conveyorLanes = data.ConveyorLanes;
        conveyorSlides = conveyorLanes != null ? new Vector2[pending.Length] : null;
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
#if !UNITY_IOS
        ratingPromptOpen = false;
#endif
        ResetWorkerTrips();
        autoSpeedActive = false;
        endgameSpeedHandled = false;

        lost = false;
        revived = false;
        reviewingLoss = false;
        rewardUnavailable = false;
        winRewardGranted = false;
        boostedWin = false;
        ResetVictoryPresentation();
        battlePassUnlockOpen = false;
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
                total = referenceProfile.Cells;
                levelColorCount = referenceProfile.MapColors;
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
        missionArt = PantrySpaceArt.ForLevel(level, practice);
        UpdateBoardView();
        RefreshOutside();
        AssignAircraftToLevelColors();
        ShuffleAircraftForAttempt();
        if (IsReferenceBoard && HasRule("LinkedBoxes") && !PantryCampaignBoard.IsFullFrame(level) &&
            AuthoredLinkSwaps(level) == null)
            ApplyReferenceLinkedPairs();
        if (LinkMechanicActive)
        {
            EnsureAdjacentDealtLinks();
            FitCampaignFreezeToQueue();
        }
        CaptureBoardPreview();
        EnableMechanicEffects();
        PrepareBoosterIntroduction();
        PrepareSpeedTutorial();
        SavePendingAttempt();
    }

    private void SendBlock(int lane, int index)
    {
        if (!CanSendBlock(lane, index))
            return;
        if (FirstFlightTutorialActive)
        {
            if (index != 0 || pending[lane][index].Rule == BlockRule.Hammer || pending[lane][index].Rule == BlockRule.Clamp)
                return;
            CompleteFirstFlightTutorial();
        }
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
        int tripsBeforeDispatch = workerTrips.Count;
        DispatchBlock(lane, index);
        playerDispatchedBlock |= workerTrips.Count > tripsBeforeDispatch;
        if (booster == Booster.CherryPick)
            ConsumeBooster(Booster.CherryPick);
        OnBlockDispatched(lane, rule);
        Array.Clear(noReachableTarget, 0, noReachableTarget.Length);
        TryDispatchAuto();
        FindNextBites();
    }

    private void SelectBooster(Booster option)
    {
        if (!IsBoosterUnlocked(option) || BoosterIntroductionOpen)
            return;
        if (booster == option)
        {
            if (freeTutorialBooster == option) freeTutorialBooster = Booster.None;
            booster = Booster.None;
            return;
        }
        if (levelCleared)
            return;
        if (boosterInventory[(int)option] == 0 && freeTutorialBooster != option)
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
            TryDispatchAuto();
            FindNextBites();
            SavePendingAttempt();
        }
        else
            booster = option;
    }

    private void ConsumeBooster(Booster option)
    {
        PlaySound(SoundCue.Booster);
        boosterUsed[(int)option] = true;
        if (freeTutorialBooster == option)
            freeTutorialBooster = Booster.None;
        else
            boosterInventory[(int)option]--;
        PlayerPrefs.SetInt(BoosterKey + (int)option, boosterInventory[(int)option]);
        SaveEconomy();
        booster = Booster.None;
    }

    private void UseOnBoard(int selected)
    {
        if (!BoardBoosterSelected || selected < 0 || selected >= board.Length)
            return;
        var aim = selected;
        var selectedOwner = PixelOwner(selected);
        if (!pixelWorms.ContainsKey(selectedOwner) && pixelRules[selectedOwner] != PixelRule.Crate)
            selected = selectedOwner;
        if (board[selected] == Empty || IsWoodCovered(selected) || IsCaveCovered(selected) ||
            IsIceCovered(selected) || IsVineCovered(selected) || IsFortressLocked(selectedOwner))
            return;

        var effect = BeginBoardBoosterEffect(aim, booster, BlockColor(board[selected]));
        CancelWaitingWorkers();
        var color = board[selected];
        var matchColor = booster == Booster.Ufo;
        var blastSize = Mathf.Min(4, Size);
        var area = matchColor ? new RectInt(0, 0, Size, Size) :
            new RectInt(Mathf.Clamp(selected % Size - 1, 0, Size - blastSize),
                Mathf.Clamp(selected / Size - 1, 0, Size - blastSize), blastSize, blastSize);
        for (var y = area.yMin; y < area.yMax; y++)
        for (var x = area.xMin; x < area.xMax; x++)
        {
            var cell = y * Size + x;
            if (board[cell] == Empty || (matchColor && board[cell] != color) || IsWoodCovered(cell) || IsCaveCovered(cell) ||
                IsIceCovered(cell) || IsVineCovered(cell))
                continue;
            var owner = PixelOwner(cell);
            if (IsFortressLocked(owner)) continue;
            if (pixelRules[owner] == PixelRule.Armor && !BreakArmorWithBooster(owner))
                continue;
            CaptureBoosterTarget(effect, cell, owner);
            while (pixelHp[owner] > 0)
            {
                SpendMatchingCapacity(board[cell]);
                DamagePixel(cell);
            }
        }
        FinishBoardBoosterTargets(effect);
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
        UpdateMechanicEffects(Time.unscaledTime);
        RefreshSpeedEntitlements(SpeedClock, Time.unscaledTime);
        if (DailyUnlockOpen || AircraftUnlockOpen || battlePassUnlockOpen || !ResumeAfterEntryHeart())
            return;
        TryOpenBoosterIntroduction();
        TryOpenSpeedTutorial();
        if (atHome || AttemptExitOpen || settingsOpen || tutorialOpen || MechanicCinematicActive || BoosterIntroductionOpen || SpeedOverlayOpen || heartShopOpen || purchaseBooster != Booster.None)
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
        foreach (var trip in workerTrips)
        {
            if (trip.TakeoffSoundPlayed || trip.Exiting || now < trip.Start)
                continue;
            trip.TakeoffSoundPlayed = true;
            PlaySound(SoundCue.Launch);
        }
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
            if (robot.Rule == BlockRule.Piercing)
                AddMechanicEffect(MechanicEffectKind.Piercing, owner, PiercingMarkColor, origin: robot.ShotOrigin);
            reservedHits[owner]--;
            var color = robot.ArmorShot ? ArmorImpactColor : GetPixelColor(owner, board[owner]);
            var broken = false;
            if (robot.ArmorShot)
                DamagePixelArmor(owner, robot.Color);
            else
                broken = DamagePixel(robot.Target);
            robot.ArmorShot = false;
            AddPixelImpact(robot.TargetPoint, color, broken, playSound: false);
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

    private void RecordCompletion(bool updateRanking = true)
    {
        if (IsMechanicPreview)
            return;
        var next = Mathf.Min(level + 1, LevelLimit);
        var saved = PlayerPrefs.GetInt(ProgressKey, 1);
        var rankingAdvanced = updateRanking && !practice && RecordRankedCompletion();
        if (next > saved)
            PlayerPrefs.SetInt(ProgressKey, next);
        if (next > saved || rankingAdvanced)
            PlayerPrefs.Save();
        if (rankingAdvanced)
            SyncLeaderboard();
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
        levelCleared && workerTrips.Count == 0 && !boardTextureDirty && !HasMechanicEffects && now >= victoryPopupAt;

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
        // Running out of moves is provisional until they leave or retry.
        if (wasLost != lost)
            SavePendingAttempt();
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
        if (ClearingLocalData)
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
        // The pass can scroll down to the actual ad inset applied below.
        var safe = battlePassOpen || streakOpen ? Screen.safeArea : PantryAds.ContentArea(Screen.safeArea, Screen.height);
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
        if (ads != null)
        {
            if (ads.WaitingForOpenAd)
            {
                PantryLoading.Draw(0, Time.unscaledTime, indeterminate: true);
                return;
            }
            safe = ads.ReservePopupAdSpace(safe);
        }
#endif
        var scale = Mathf.Min(safe.width / width, safe.height / height);
        if (scale <= 0)
            return;
        var previous = GUI.matrix;
        var origin = new Vector2(safe.x + (safe.width - width * scale) * 0.5f,
            Screen.height - safe.yMax + (safe.height - height * scale) * 0.5f);
        screenBounds = new Rect(-origin.x / scale, -origin.y / scale,
            Screen.width / scale, Screen.height / scale);
        GUI.matrix = Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1));
        var headerTop = (Screen.height - safe.yMax - origin.y) / scale + 4f;
        var footerBottom = (Screen.height - safe.yMin - origin.y) / scale;

        if (streakOpen)
        {
            DrawWinStreak(headerTop, footerBottom);
            DrawGoldFlights(headerTop);
            GUI.matrix = previous;
            return;
        }
        if (battlePassOpen && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            CloseBattlePass();
            Event.current.Use();
        }
        if (battlePassOpen)
        {
            DrawBattlePassScreen(headerTop, footerBottom);
            DrawGoldFlights(headerTop);
            GUI.matrix = previous;
            return;
        }

        if (atHome)
            PaintHomeBackground(new Rect(0, 0, width, height));
        else
            DrawGameplaySky(screenBounds, false);
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
        {
            if (MechanicCinematicActive || FirstFlightTutorialActive || BoosterIntroductionOpen || speedTutorialFocus || SpeedTutorialPurchaseRequired || DailyUnlockOpen || AircraftUnlockOpen || battlePassUnlockOpen || DailyClaimRequired || DailyGoldFlightActive || VictoryPresentationBusy)
            {
                // Unlock introductions advance through their guided buttons.
            }
            else if (AttemptExitOpen)
                CancelAttemptExit();
            else if (goldShopOpen)
                goldShopOpen = false;
            else if (speedPopupOpen)
                CloseSpeedPopup();
            else if (heartShopOpen)
                heartShopOpen = false;
            else if (purchaseBooster != Booster.None)
                CloseBoosterPurchase();
            else if (reviveOfferOpen)
                reviveOfferOpen = false;
#if UNITY_EDITOR
            else if (clearDataConfirmationOpen)
                clearDataConfirmationOpen = false;
#endif
            else if (settingsOpen)
                CloseSettings();
            else if (dailyOpen)
                dailyOpen = false;
            else if (videoBarOpen)
                videoBarOpen = false;
#if UNITY_EDITOR
            else if (levelPickerOpen)
                levelPickerOpen = false;
#endif
            else if (leaderboardOpen)
                CloseLeaderboard();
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
#if !UNITY_IOS
            else if (ratingPromptOpen)
                CloseRatingPrompt(false);
#endif
            else if (BoosterTargeting)
                SelectBooster(booster);
            else if (!atHome)
                RequestReturnHome();
            Event.current.Use();
        }
        if (atHome)
        {
            DrawHome(headerTop, footerBottom);
            DrawGoldFlights(headerTop);
            GUI.matrix = previous;
            return;
        }
        TryOpenBoosterIntroduction();
        TryOpenSpeedTutorial();
        var previousEnabled = GUI.enabled;
        var showBoosterIntroduction = BoosterIntroductionOpen;
        var showSettings = settingsOpen;
        var showTutorial = tutorialOpen;
        var showPurchase = purchaseBooster != Booster.None;
        var showResult = CanShowVictory(Time.unscaledTime) || (lost && !reviewingLoss && !HasMechanicEffects);
        GUI.enabled = previousEnabled && !AttemptExitOpen && !levelCleared && !showResult && !showSettings && !showPurchase && !showTutorial && !showBoosterIntroduction && !MechanicCinematicActive && !DailyUnlockOpen && !AircraftUnlockOpen && !SpeedOverlayOpen && !heartShopOpen && !ClearDataConfirmationOpen && !waitingForEntryHeart && !(lost && HasMechanicEffects);

        if (!showPurchase)
        {
            var headerEnabled = GUI.enabled;
            GUI.enabled = headerEnabled && !BoosterTargeting;
            if (ArtButton(new Rect(9, headerTop, 44, 44), "gear", "Settings"))
                OpenSettings();
            DrawBoardPreview(new Rect(75, headerTop + 1, 42, 42));
            ArtText(new Rect(115, headerTop, 192, 25), "Level " + level, 22, Paper, Ink);
            ArtText(new Rect(115, headerTop + 25, 192, 19), missionArt.Name, 15, Paper, Ink);
            DrawSpeedButton(headerTop);
            GUI.enabled = headerEnabled;
        }
        var contentBottom = (Screen.height - safe.yMin - origin.y) / scale;
        laneBoosterTop = contentBottom - BoosterButtonHeight - BoosterBottomPadding;
        DrawBoosters(laneBoosterTop);
        var laneArea = PendingLaneArea(out var laneRowHeight);
        // Rotate connectors in gameplay coordinates before entering either GUI clip group.
        DrawLaneConnections(laneArea, laneRowHeight);
        GUI.BeginGroup(new Rect(0, 0, width, contentBottom));
        DrawBoard();
        DrawQueue();
        DrawLanes(laneArea, laneRowHeight);
        GUI.EndGroup();
        // Departing aircraft can cross the side margins of the gameplay layout.
        DrawWorkerTrips();
        GUI.BeginGroup(new Rect(0, 0, width, contentBottom));
        DrawPixelImpacts();
        DrawTrayCounters();
        GUI.EndGroup();
        DrawMechanicEffects();
        if (Event.current.type == EventType.Repaint && levelCleared && workerTrips.Count == 0 &&
            !boardTextureDirty && !HasMechanicEffects && float.IsPositiveInfinity(victoryPopupAt))
            victoryPopupAt = Time.unscaledTime + 0.20f;

        var nextLabel = HasNextPart ? "Next part" : IsMechanicPreview ? "Main board" :
            level < LevelLimit ? "Next level" : "Play again";
        GUI.enabled = previousEnabled;
        if (AttemptExitOpen)
            DrawAttemptExit();
        else if (DailyUnlockOpen)
            DrawDailyUnlock();
        else if (AircraftUnlockOpen)
            DrawAircraftUnlock();
        else if (battlePassUnlockOpen)
            DrawBattlePassUnlock();
        else if (speedTutorialFocus)
            DrawSpeedTutorial(headerTop);
        else if (speedPopupOpen)
            DrawSpeedPopup(headerTop);
        else if (showBoosterIntroduction)
            DrawBoosterIntroduction();
#if UNITY_EDITOR
        else if (clearDataConfirmationOpen)
        {
            DimScreen();
            DrawClearDataConfirmation();
        }
#endif
        else if (heartShopOpen)
            DrawHeartShop();
        else if (showTutorial)
            DrawTutorial();
        else if (showPurchase)
            DrawBoosterPurchase(headerTop);
        else if (showSettings)
            DrawSettings();
        else if (showResult)
            DrawResultPopup(nextLabel, headerTop);
        if (!AttemptExitOpen && !DailyUnlockOpen && !AircraftUnlockOpen && !battlePassUnlockOpen && !showBoosterIntroduction && !showTutorial &&
            !showPurchase && !showSettings && !showResult && !SpeedOverlayOpen && !heartShopOpen && !ClearDataConfirmationOpen)
        {
            DrawBoosterTutorialFeedback();
            if (BoosterTargeting && !levelCleared)
                DrawBoosterTargetFocus();
        }
        DrawGoldFlights(headerTop);
        GUI.matrix = previous;
    }

    private void Revive()
    {
        if (!lost || revived || atHome || attemptCharged || levelCleared)
            return;
        revived = true;
        playedLossSound = false;
        reviveOfferOpen = false;
        reviewingLoss = false;
        TryDispatchAuto();
        FindNextBites();
        SavePendingAttempt();
    }

    private int resultVersion;
    private bool boostedWin;

    private void ContinueAfterVictory()
    {
        if (!levelCleared)
            return;
        if (victoryPresentationStarted && !VictoryNextButtonReady(Time.unscaledTime))
            return;
        if (DailyUnlockDue || DailyClaimRequired ||
            (!practice && !IsMechanicPreview && level == HomeUnlockLevel - 1 &&
                PlayerPrefs.GetInt(CampaignProgressKey, 1) == HomeUnlockLevel))
        {
            ReturnHome();
            return;
        }
        if (AircraftUnlockDue)
        {
            OpenAircraftUnlock();
            return;
        }
        if (TryShowBattlePassUnlockAfterVictory())
            return;
        if (RequireHeart())
            AdvanceLevel();
    }

    private void DrawResultPopup(string nextLabel, float headerTop)
    {
#if !UNITY_IOS
        if (levelCleared && (ratingPromptOpen || TryOpenRatingPrompt()))
        {
            DrawRatingPrompt();
            return;
        }
#endif

        DimScreen();
        if (levelCleared)
        {
            DrawVictoryPopup(nextLabel, headerTop);
            return;
        }

        if (!reviveOfferOpen)
        {
            var risk = StreakAtRisk;
            var failurePanel = new Rect(54, 164, 292, (revived ? 288 : 348) + (risk ? 44 : 0));
            DrawPopupSurface(failurePanel);
            DrawPopupTitle(failurePanel, "Level Failed");
            ArtText(new Rect(104, 228, 192, 28), "Level " + level, 17, Cocoa);
            if (HomeUnlocked && PopupCloseButton(failurePanel, "Back to Home"))
            {
                RequestReturnHome();
                return;
            }
            if (WouldSpendHeart)
            {
                PaintArt(new Rect(169, 261, 62, 56), "heart", shadow: true);
                ArtText(new Rect(169, 269, 62, 34), "−1", 23, Color.white, Cocoa);
                ArtText(new Rect(73, 318, 254, 23), "Leaving or retrying costs 1 heart.", 15, Cocoa);
            }
            else
                ArtText(new Rect(89, 270, 222, 55), "Try again for free!", 21, Cocoa);
            if (risk)
            {
                ArtText(new Rect(66, 343, 268, 22), $"Your {WinStreak}-win streak is at risk!", 16, new Color32(172, 40, 23, 255));
                ArtText(new Rect(66, 366, 268, 23), revived ? StreakLossMessage() : "Revive to keep your progress.", 15, Cocoa);
            }
            var retryY = risk ? 404 : 360;
            if (ArtButton(new Rect(122, retryY, 156, 48), "orange", "Try Again", "Try Again", 18, fitLabel: false))
            {
                RequestReplay();
                return;
            }
            if (!revived && ArtButton(new Rect(122, retryY + 60, 156, 48), "green", "Revive this attempt", "Revive", 18, fitLabel: false))
            {
                insufficientGold = false;
                rewardUnavailable = false;
                reviveOfferOpen = true;
            }
            return;
        }

        var outOfSpace = FindOpenBay() == Empty;
        var revivePanel = new Rect(54, 146, 292, 376);
        DrawPopupSurface(revivePanel);
        DrawPopupTitle(revivePanel, outOfSpace ? "Out of Space" : "No moves left", 24);
        if (PopupCloseButton(revivePanel, "Back to results"))
            reviveOfferOpen = false;
        PaintArt(new Rect(164, 208, 72, 73), "reviveIcon", shadow: true);
        ArtText(new Rect(239, 237, 48, 36), "+" + ReviveBays, 25, CoolInk);
        if (StreakAtRisk)
            ArtText(new Rect(64, 408, 272, 23), $"Revive to save your {WinStreak}-win streak!", 15, Cocoa);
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
            ArtText(new Rect(75, 390, 250, 22),
                insufficientGold ? "Not enough gold" : "Reward ad unavailable", 15, CoolInk);
        if (ArtButton(new Rect(HomeUnlocked ? 83 : 133, 440, 133, 44), "orange", "Review board", "Booster", 16))
        {
            reviveOfferOpen = false;
            reviewingLoss = true;
        }
        if (HomeUnlocked && ArtButton(new Rect(226, 440, 91, 44), "green", "Home", "Home"))
            RequestReturnHome();
    }

    private void DrawBoard()
    {
        var area = MapArea;
        if (Event.current.type == EventType.Repaint)
        {
            DrawBoardFrame(area);
            DrawBoardTexture(area);
        }

        if (!showReference && BoardBoosterSelected &&
            GUI.Button(area, GUIContent.none, GUIStyle.none))
        {
            var pointer = Event.current.mousePosition - area.position;
            var cell = BoardCellAt(pointer / CellPitch + boardView.position);
            if (cell == Empty) return;
            UseOnBoard(cell);
        }
    }

    private int BoardCellAt(Vector2 grid)
    {
        int x = Mathf.FloorToInt(grid.x), y = Mathf.FloorToInt(grid.y);
        if (x < 0 || x >= Size || y < 0 || y > Size) return Empty;
        int cell = y * Size + x;
        if (y < Size)
        {
            int owner = PixelOwner(cell);
            if (board[owner] != Empty || pixelRules[owner] == PixelRule.Lake) return cell;
        }
        if (y == 0 || grid.y - y >= BrickDepth) return Empty;
        int above = cell - Size;
        int upperOwner = PixelOwner(above);
        return board[upperOwner] != Empty || pixelRules[upperOwner] == PixelRule.Lake ? above : Empty;
    }

    private void AddPixelImpact(Vector2 center, Color color, bool broken, float scale = 1f, bool playSound = true)
    {
        if (playSound)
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

    private float WorkerVisualTime => AttemptExitOpen ? attemptExitOpenedAt : settingsOpen ? settingsOpenedAt :
        purchaseBooster != Booster.None ? boosterPurchaseOpenedAt :
        BoosterIntroductionOpen ? boosterIntroductionOpenedAt :
        SpeedOverlayOpen ? SpeedOverlayOpenedAt :
        MechanicCinematicActive ? mechanicPauseStartedAt : Time.unscaledTime;

    private Rect WorkerAircraftBounds(Vector2 point)
    {
        var scale = Mathf.Min((TraySlotPitch - 4f) / 28f, Mathf.Clamp(1.13f + CellPitch / 27f, 1.35f, 1.85f));
        return new Rect(point.x - 14 * scale, point.y - 17 * scale, 28 * scale, 32 * scale);
    }

    private bool WorkerClearedSlot(WorkerTrip trip, Rect slot, float now)
    {
        if (now <= trip.Start)
            return false;
        if (now >= trip.Ready)
            return true;

        var point = WorkerFlightPosition(trip, now);
        var bounds = WorkerAircraftBounds(point);
        var rotation = Quaternion.Euler(0f, 0f, WorkerHeading(WorkerFlightDirection(trip, now)));
        var center = point + (Vector2)(rotation * (bounds.center - point));
        var horizontal = rotation * new Vector3(bounds.width * .5f, 0f, 0f);
        var vertical = rotation * new Vector3(0f, bounds.height * .5f, 0f);
        var extent = new Vector2(Mathf.Abs(horizontal.x) + Mathf.Abs(vertical.x),
            Mathf.Abs(horizontal.y) + Mathf.Abs(vertical.y));
        return !slot.Overlaps(new Rect(center - extent, extent * 2f));
    }

    private void DrawWorkerTrips()
    {
        if (!hasTargets || Event.current.type != EventType.Repaint)
            return;
        var now = WorkerVisualTime;
        foreach (var robot in workerTrips)
        {
            var exit = robot.Exiting ? Mathf.InverseLerp(robot.ExitStart, robot.ExitEnd, now) : 0f;
            var point = robot.Exiting ? WorkerExitPosition(robot, exit) : WorkerFlightPosition(robot, now);
            var direction = robot.Exiting
                ? WorkerExitPosition(robot, exit + 0.06f) - WorkerExitPosition(robot, exit - 0.06f)
                : WorkerFlightDirection(robot, now);
            var heading = WorkerHeading(direction);
            var bounds = WorkerAircraftBounds(point);
            var previousMatrix = GUI.matrix;
            var pivot = new Vector3(point.x, point.y, 0f);
            GUI.matrix = previousMatrix * Matrix4x4.TRS(pivot, Quaternion.Euler(0f, 0f, heading), Vector3.one) *
                Matrix4x4.Translate(-pivot);
            DrawAircraftThrusters(bounds, aircraftAnimationTime, robot.Bay);
            if (robot.Rule == BlockRule.Auto) PaintMechanic(bounds, "17.1", fit: true);
            DrawRuleAircraft(bounds, BlockColor(robot.Color), robot.Design, robot.Rule, false);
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
        var textureRows = Size + BrickDepth;
        var side = Mathf.Min(textureRows, Mathf.Max(maxX - minX + 1, maxY - minY + 1 + BrickDepth) + 1f);
        var centerX = (minX + maxX + 1f) * 0.5f;
        var centerY = (minY + maxY + 1f + BrickDepth) * 0.5f;
        float left = side > Size ? (Size - side) * 0.5f : Mathf.Clamp(centerX - side * 0.5f, 0, Size - side);
        boardView = new Rect(left, Mathf.Clamp(centerY - side * 0.5f, 0, textureRows - side), side, side);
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
        if (artworkPalette != null && color >= 0 && color < artworkPalette.Length) return artworkPalette[color];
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
        var now = WorkerVisualTime;
        for (var bay = 0; bay < OpenBayCount; bay++)
        {
            var block = queue[bay];
            if (block.Remaining <= 0)
                continue;
            var trip = workerTrips.Find(robot => robot.Bay == bay && !robot.Exiting);
            var slot = TraySlotBounds(bay);
            if (trip == null || !WorkerClearedSlot(trip, slot, now))
                continue;

            var side = Mathf.Min(slot.width, slot.height) * .80f;
            var depth = Mathf.Clamp(side * .12f, 3f, 6f);
            var stand = new Rect(slot.center.x - side * .5f, slot.center.y - (side + depth) * .5f,
                side, side + depth);
            var color = BlockColor(block.Color);
            PaintPopupLayer(stand, Color.Lerp(color, Ink, .44f), 7f);
            var top = new Rect(stand.x + 1f, stand.y + 1f, side - 2f, side - 2f);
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
        var x = start + (AircraftColumn(lane) + horizontal) * (width + columnGap);
        var y = (row + vertical) * (rowHeight + LaneRowGap);
        return new Rect(x, y, width, rowHeight);
    }

    private Vector2 PendingAircraftPosition(int lane, int row)
    {
        var area = PendingLaneArea(out var rowHeight);
        return area.position + PendingAircraftBounds(lane, Mathf.Min(row, MaxVisibleLaneRows - 1), rowHeight).center;
    }

    private void DrawLanes(Rect area, float rowHeight)
    {
        GUI.BeginGroup(area);
        DrawConveyor(rowHeight);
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
                    if (canPick && row == 0 && GUI.Button(target, GUIContent.none, GUIStyle.none))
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
        DrawBooster(boosterTop, Booster.AddSlot, true);
        DrawBooster(boosterTop, Booster.CherryPick, HasPlayableBlock(true));
        DrawBooster(boosterTop, Booster.Gun, true);
        DrawBooster(boosterTop, Booster.Ufo, true);
    }

    private Rect BoosterBounds(Booster option, float top)
    {
        const float width = 62f;
        const float pitch = 89f;
        var count = 0;
        var position = 0;
        for (var index = 1; index < BoosterUnlockLevels.Length; index++)
        {
            if (!IsBoosterUnlocked((Booster)index)) continue;
            count++;
            if (index < (int)option) position++;
        }
        var groupWidth = width + Mathf.Max(0, count - 1) * pitch;
        return new Rect((400f - groupWidth) * .5f + position * pitch, top, width, BoosterButtonHeight);
    }

    private void DrawBooster(float boosterTop, Booster option, bool available)
    {
        if (!IsBoosterUnlocked(option))
            return;
        var bounds = BoosterBounds(option, boosterTop);
        var index = (int)option;
        var label = BoosterName(option);
        var used = option == Booster.AddSlot && boosterUsed[(int)option];
        var count = boosterInventory[index];
        var enabled = !levelCleared && (count == 0 || (!used && available));
        var selected = booster == option;
        var previous = GUI.enabled;
        GUI.enabled = previous && (selected || (!BoosterTargeting && enabled));
        if (ArtButton(bounds, "booster" + (index - 1), label))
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
