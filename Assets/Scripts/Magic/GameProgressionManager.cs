using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.InputSystem;
using TMPro;

/// <summary>
/// Central progression & release-grade Fantasy VR UI manager:
/// - Main Menu Hub (Arena Selection Cards, Difficulty Selector, Stats, Start Game, How to Play)
/// - Controls & Spellbook Tutorial (Left/Right Controller bindings + first-launch TutorialSeen check)
/// - Pause Menu (Resume, Controls, Restart, Main Menu via Left Menu / Y button or Esc/P)
/// - Level-Up Roguelike Upgrade Cards (Time.timeScale = 0 pause)
/// - Game Over Screen (Final Score, Total Kills, Max Streak, Best Record, Play Again, Main Menu)
/// All UI texts are strictly in English using TextMeshProUGUI.
/// </summary>
public class GameProgressionManager : MonoBehaviour
{
    public static GameProgressionManager Instance { get; private set; }

    public static bool IsGameActive => Instance == null || (Instance.isRunActive && !Instance.isPaused);
    public static bool IsUpgradeMenuOpen => Instance != null && (Instance.isSelectingUpgrade || Instance.isPaused);

    public enum GameDifficulty
    {
        Easy = 0,
        Normal = 1,
        Hardcore = 2
    }

    public enum UpgradeId
    {
        FireballDamage,
        FireballRadius,
        DoubleFireball,
        LightningDamage,
        LightningDuration,
        ChainLightning,
        FrostDuration,
        FrostCooldown,
        MaxHealthAndHeal,
        ShieldDuration,
        ArcaneMissilesBolts,
        WindShockwaveForce
    }

    public enum ActiveMenuView
    {
        None,
        MainMenu,
        Controls,
        PauseMenu,
        LevelUp,
        GameOver
    }

    private struct UpgradeDefinition
    {
        public UpgradeId Id;
        public string Title;
        public string Description;
        public Color AccentColor;
    }

    private const string BestKillsPrefKey = "MagicVR_BestKills";
    private const string TotalBossesPrefKey = "MagicVR_BossesDefeated";
    public const string TutorialSeenPrefKey = "TutorialSeen";

    [Header("Core References")]
    public PlayerHealth playerHealth;
    public GestureCaster gestureCaster;
    public EnemySpawner enemySpawner;
    public Transform rightHandRayOrigin;

    [Header("3D Loot Gem Prefabs (Simple Gems Pack)")]
    public GameObject expGemPrefab;
    public GameObject bossExpGemPrefab;
    public GameObject healthRunePrefab;

    [Header("EXP, Kill Streak & Health Rune Settings")]
    public int baseOrcExpReward = 20;
    public int bossExpOrbCount = 5;
    public int startingExpToLevel = 100;
    public int expIncreasePerLevel = 40;
    [Range(0f, 1f)] public float healthRuneDropChance = 0.20f;
    public float healthRuneHealAmount = 30f;
    public float killStreakWindow = 3.5f;

    [Header("Difficulty (Easy / Normal / Hard)")]
    public GameDifficulty currentDifficulty = GameDifficulty.Normal;

    [Header("World Space UI Canvases (Auto-created if empty)")]
    public Canvas altarMenuCanvas;
    public Canvas upgradeMenuCanvas;

    [Header("3D Audio Clips")]
    public AudioClip expPickupClip;
    public AudioClip healthRunePickupClip;
    public AudioClip levelUpClip;
    public AudioClip uiHoverClip;
    public AudioClip uiClickClip;
    public AudioClip bossSpawnClip;
    public AudioClip gameOverClip;

    // Run statistics
    public int CurrentLevel { get; private set; } = 1;
    public int CurrentExp { get; private set; } = 0;
    public int ExpToNextLevel { get; private set; } = 100;
    public int CurrentKills { get; private set; } = 0;
    public int BestKills { get; private set; } = 0;
    public int TotalBossesDefeated { get; private set; } = 0;
    public int RunBossesDefeated { get; private set; } = 0;
    public int MaxRunKillStreak { get; private set; } = 0;

    // Kill Streak state (paused automatically when Time.timeScale == 0)
    public int CurrentKillStreak { get; private set; } = 0;
    private float killStreakTimer = 0f;

    public float KillStreakExpMultiplier => CurrentKillStreak <= 1
        ? 1.0f
        : Mathf.Min(2.5f, 1.0f + (CurrentKillStreak - 1) * 0.25f);

    public float KillStreakPitchBonus => CurrentKillStreak <= 1
        ? 0f
        : Mathf.Min(0.55f, (CurrentKillStreak - 1) * 0.09f);

    public float DifficultyHealthMultiplier => currentDifficulty switch
    {
        GameDifficulty.Easy => 0.75f,
        GameDifficulty.Hardcore => 1.5f,
        _ => 1.0f
    };

    public float DifficultySpeedMultiplier => currentDifficulty switch
    {
        GameDifficulty.Easy => 0.85f,
        GameDifficulty.Hardcore => 1.25f,
        _ => 1.0f
    };

    private bool isRunActive = false;
    private bool isGameOver = false;
    private bool isSelectingUpgrade = false;
    private bool isPaused = false;
    private int pendingLevelUps = 0;

    private ActiveMenuView currentMenuView = ActiveMenuView.None;
    private ActiveMenuView controlsReturnTarget = ActiveMenuView.MainMenu;
    private bool isFirstLaunchTutorial = false;

    private readonly Stack<LootOrb> lootPool = new Stack<LootOrb>(24);
    private readonly List<LootOrb> activeLootOrbs = new List<LootOrb>(32);

    // 10 English Upgrade Cards
    private static readonly UpgradeDefinition[] AllUpgrades = new UpgradeDefinition[]
    {
        new UpgradeDefinition { Id = UpgradeId.FireballDamage,   Title = "Fireball Damage +25%",  Description = "Increases base Fireball\ndamage by +25%",         AccentColor = FantasyUITheme.InfernoOrange },
        new UpgradeDefinition { Id = UpgradeId.FireballRadius,   Title = "Explosion Radius +30%", Description = "Increases Fireball AoE\nexplosion radius by +30%", AccentColor = new Color(1f, 0.56f, 0.18f, 1f) },
        new UpgradeDefinition { Id = UpgradeId.DoubleFireball,   Title = "Double Fireball",       Description = "+1 extra Fireball projectile\non every fire cast", AccentColor = FantasyUITheme.DangerRed },
        new UpgradeDefinition { Id = UpgradeId.LightningDamage,  Title = "Lightning Damage +25%", Description = "Increases periodic\nLightning damage by +25%",     AccentColor = FantasyUITheme.ArcaneCyan },
        new UpgradeDefinition { Id = UpgradeId.LightningDuration,Title = "Lightning Charge +2s",  Description = "+2s continuous Lightning\nstream duration",        AccentColor = new Color(0.35f, 0.90f, 1f, 1f) },
        new UpgradeDefinition { Id = UpgradeId.ChainLightning,   Title = "Chain Lightning",       Description = "Lightning arcs bounce to\n+2 nearby enemies",      AccentColor = new Color(0.48f, 0.65f, 1f, 1f) },
        new UpgradeDefinition { Id = UpgradeId.FrostDuration,    Title = "Frost Duration +2s",    Description = "+2s full Frost Nova\nfreeze duration on enemies",  AccentColor = new Color(0.30f, 0.95f, 1f, 1f) },
        new UpgradeDefinition { Id = UpgradeId.FrostCooldown,    Title = "Frost Cooldown -25%",   Description = "-25% Frost Nova\ncooldown recovery time",          AccentColor = new Color(0.22f, 0.85f, 0.96f, 1f) },
        new UpgradeDefinition { Id = UpgradeId.MaxHealthAndHeal,   Title = "Max HP +25 & Heal",           Description = "+25 Max Health HP\nand instant healing",                 AccentColor = FantasyUITheme.ForestEmerald },
        new UpgradeDefinition { Id = UpgradeId.ShieldDuration,     Title = "Shield Duration +2s",         Description = "+2s Magic Shield\ndome active duration",                 AccentColor = new Color(0.68f, 0.52f, 1f, 1f) },
        new UpgradeDefinition { Id = UpgradeId.ArcaneMissilesBolts,Title = "Arcane Missiles +2 Bolts",    Description = "Increases homing volley\nfrom 3 to 5 Arcane Bolts",      AccentColor = new Color(0.62f, 0.42f, 1f, 1f) },
        new UpgradeDefinition { Id = UpgradeId.WindShockwaveForce, Title = "Wind Shockwave Force +50%",   Description = "+50% knockback distance\nand Wind Shockwave range",      AccentColor = new Color(0.75f, 0.95f, 1f, 1f) }
    };

    // Menu Canvas Roots
    private GameObject mainMenuPanel;
    private GameObject controlsPanel;
    private GameObject pausePanel;
    private GameObject gameOverPanel;

    // Main Menu interactive elements
    private FantasyUITheme.UIButtonEntry forestArenaCardBtn;
    private FantasyUITheme.UIButtonEntry infernoArenaCardBtn;
    private readonly FantasyUITheme.UIButtonEntry[] difficultyButtons = new FantasyUITheme.UIButtonEntry[3];
    private TextMeshProUGUI mainStatsBannerText;

    // Controls Panel elements
    private FantasyUITheme.UIButtonEntry controlsActionBtn;

    // Game Over elements
    private TextMeshProUGUI goFinalScoreValue;
    private TextMeshProUGUI goTotalKillsValue;
    private TextMeshProUGUI goMaxStreakValue;
    private TextMeshProUGUI goBestRecordValue;
    private TextMeshProUGUI goNewRecordBadge;

    // Level-Up elements
    private readonly UpgradeId[] currentOfferedUpgrades = new UpgradeId[3];
    private readonly FantasyUITheme.UIButtonEntry[] upgradeCardButtons = new FantasyUITheme.UIButtonEntry[3];
    private readonly TextMeshProUGUI[] upgradeCardTitleTexts = new TextMeshProUGUI[3];
    private readonly TextMeshProUGUI[] upgradeCardDescTexts = new TextMeshProUGUI[3];
    private TextMeshProUGUI upgradeHeaderText;

    // Active button list per view for unified hover/scale/audio/haptics
    private readonly List<FantasyUITheme.UIButtonEntry> mainMenuButtons = new List<FantasyUITheme.UIButtonEntry>(8);
    private readonly List<FantasyUITheme.UIButtonEntry> controlsButtons = new List<FantasyUITheme.UIButtonEntry>(2);
    private readonly List<FantasyUITheme.UIButtonEntry> pauseMenuButtons = new List<FantasyUITheme.UIButtonEntry>(4);
    private readonly List<FantasyUITheme.UIButtonEntry> gameOverButtons = new List<FantasyUITheme.UIButtonEntry>(2);
    private readonly List<FantasyUITheme.UIButtonEntry> levelUpButtons = new List<FantasyUITheme.UIButtonEntry>(3);

    private FantasyUITheme.UIButtonEntry lastHoveredButton;

    // Floating English Boss / Event Banner
    private GameObject eventBannerRoot;
    private TextMeshProUGUI eventBannerText;
    private float eventBannerTimer = 0f;

    // VR Pointer Laser
    private LineRenderer pointerLaser;
    private bool wasRightTriggerHeldLastFrame;
    private bool wasPauseButtonHeldLastFrame;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        BestKills = PlayerPrefs.GetInt(BestKillsPrefKey, 0);
        TotalBossesDefeated = PlayerPrefs.GetInt(TotalBossesPrefKey, 0);
        ExpToNextLevel = startingExpToLevel;

        SyncDefaultGemPrefabs();
        ResolveReferences();
        EnsurePointerLaser();
        BuildAllMenus();
        EnsureUpgradeSelectionUI();
        EnsureEventBannerUI();
    }

    private void Start()
    {
        SyncDefaultGemPrefabs();
        ResolveReferences();

        // First launch check: open Controls & Spellbook Tutorial automatically if TutorialSeen == 0
        if (PlayerPrefs.GetInt(TutorialSeenPrefKey, 0) == 0)
        {
            ShowControlsMenu(fromView: ActiveMenuView.MainMenu, firstLaunchMode: true);
        }
        else
        {
            ShowStartAltarMenu();
        }

        RefreshWristAndScoreUI();
    }

    private void SyncDefaultGemPrefabs()
    {
        if (expGemPrefab != null) LootOrb.DefaultExpGemPrefab = expGemPrefab;
        if (bossExpGemPrefab != null) LootOrb.DefaultBossExpGemPrefab = bossExpGemPrefab;
        if (healthRunePrefab != null) LootOrb.DefaultHealthRunePrefab = healthRunePrefab;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Time.timeScale = 1f;
            Instance = null;
        }
    }

    private void ResolveReferences()
    {
        if (playerHealth == null) playerHealth = Object.FindAnyObjectByType<PlayerHealth>();
        if (gestureCaster == null) gestureCaster = Object.FindAnyObjectByType<GestureCaster>();
        if (enemySpawner == null) enemySpawner = Object.FindAnyObjectByType<EnemySpawner>();

        if (rightHandRayOrigin == null)
        {
            GameObject rightAimObj = GameObject.Find("Right Aim");
            if (rightAimObj != null) rightHandRayOrigin = rightAimObj.transform;
            else if (gestureCaster != null && gestureCaster.shootPoint != null) rightHandRayOrigin = gestureCaster.shootPoint;
        }
    }

    private void Update()
    {
        UpdatePauseInput();
        UpdateKillStreakTimer();
        UpdateEventBanner();
        UpdateMenuLaserAndInput();
    }

    // =========================================================================
    // PAUSE INPUT (Left Menu / Left Y Button, or Escape / P on PC)
    // =========================================================================

    private void UpdatePauseInput()
    {
        bool pauseHeld = IsPauseButtonPressed();
        bool pauseJustPressed = pauseHeld && !wasPauseButtonHeldLastFrame;
        wasPauseButtonHeldLastFrame = pauseHeld;

        if (!pauseJustPressed) return;

        if (isRunActive && !isGameOver && !isSelectingUpgrade)
        {
            if (!isPaused)
            {
                OpenPauseMenu();
            }
            else if (currentMenuView == ActiveMenuView.PauseMenu)
            {
                ResumeFromPause();
            }
            else if (currentMenuView == ActiveMenuView.Controls && controlsReturnTarget == ActiveMenuView.PauseMenu)
            {
                OpenPauseMenu();
            }
        }
    }

    private bool IsPauseButtonPressed()
    {
        if (Keyboard.current != null && (Keyboard.current.escapeKey.isPressed || Keyboard.current.pKey.isPressed))
            return true;

        try
        {
            if (VRBase.VRInput.IsPressed(VRBase.Hand.Left, VRBase.VRButton.Menu) ||
                VRBase.VRInput.IsPressed(VRBase.Hand.Left, VRBase.VRButton.Secondary))
            {
                return true;
            }
        }
        catch { }

        UnityEngine.XR.InputDevice leftDev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (leftDev.isValid)
        {
            if (leftDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.menuButton, out bool menuBtn) && menuBtn) return true;
            if (leftDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool secBtn) && secBtn) return true;
        }

        return false;
    }

    public void OpenPauseMenu()
    {
        if (!isRunActive || isGameOver) return;
        isPaused = true;
        Time.timeScale = 0f;
        PlayUIClickFeedback();
        SetActiveMenuView(ActiveMenuView.PauseMenu, distance: 2.15f);
    }

    public void ResumeFromPause()
    {
        isPaused = false;
        Time.timeScale = 1f;
        PlayUIClickFeedback();
        SetActiveMenuView(ActiveMenuView.None, distance: 2.15f);
    }

    // =========================================================================
    // FLOATING EVENT BANNER
    // =========================================================================

    public void ShowEventBanner(string message, Color textColor, float duration = 4.5f)
    {
        EnsureEventBannerUI();
        if (eventBannerRoot == null || eventBannerText == null) return;

        eventBannerText.text = message;
        eventBannerText.color = textColor;
        eventBannerTimer = duration;
        PlaceCanvasInFrontOfPlayer(eventBannerRoot.transform, 2.6f, 0.45f);
        eventBannerRoot.SetActive(true);
    }

    private void UpdateEventBanner()
    {
        if (eventBannerRoot == null || !eventBannerRoot.activeSelf) return;

        eventBannerTimer -= Time.unscaledDeltaTime;
        if (eventBannerTimer <= 0f)
        {
            eventBannerRoot.SetActive(false);
            return;
        }

        if (Camera.main != null)
        {
            Transform head = Camera.main.transform;
            Vector3 flatFwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;
            Vector3 targetPos = head.position + flatFwd * 2.6f + Vector3.up * 0.45f;
            eventBannerRoot.transform.position = Vector3.Lerp(eventBannerRoot.transform.position, targetPos, Time.unscaledDeltaTime * 6f);
            eventBannerRoot.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
        }
    }

    private void EnsureEventBannerUI()
    {
        if (eventBannerRoot != null) return;

        eventBannerRoot = new GameObject("EventBannerCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas c = eventBannerRoot.GetComponent<Canvas>();
        c.renderMode = RenderMode.WorldSpace;

        RectTransform rt = eventBannerRoot.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(820f, 110f);
        rt.localScale = Vector3.one * 0.0022f;

        FantasyUITheme.CreateRoundedPanel("BannerPanel", rt, Vector2.zero, new Vector2(820f, 110f),
            FantasyUITheme.PanelBg, FantasyUITheme.GoldAccent, out _, out _);
        eventBannerText = FantasyUITheme.CreateTMP("BannerText", rt, Vector2.zero, new Vector2(780f, 90f),
            "", 30f, FontStyles.Bold, FantasyUITheme.GoldGlow, TextAlignmentOptions.Center);
        eventBannerRoot.SetActive(false);
    }

    // =========================================================================
    // KILL STREAK TIMER
    // =========================================================================

    private void UpdateKillStreakTimer()
    {
        if (!isRunActive || isGameOver || isSelectingUpgrade || isPaused || Time.timeScale <= 0f) return;

        if (CurrentKillStreak > 0)
        {
            killStreakTimer -= Time.deltaTime;
            if (killStreakTimer <= 0f)
            {
                killStreakTimer = 0f;
                CurrentKillStreak = 0;
                RefreshWristAndScoreUI();
            }
        }
    }

    // =========================================================================
    // MENU NAVIGATION (MAIN MENU, CONTROLS, PAUSE, LEVEL-UP, GAME OVER)
    // =========================================================================

    private void SetActiveMenuView(ActiveMenuView view, float distance = 2.35f)
    {
        currentMenuView = view;
        lastHoveredButton = null;

        bool showAltarCanvas = view == ActiveMenuView.MainMenu ||
                               view == ActiveMenuView.Controls ||
                               view == ActiveMenuView.PauseMenu ||
                               view == ActiveMenuView.GameOver;

        if (altarMenuCanvas != null)
        {
            if (showAltarCanvas)
            {
                PlaceCanvasInFrontOfPlayer(altarMenuCanvas.transform, distance, -0.02f);
            }
            altarMenuCanvas.gameObject.SetActive(showAltarCanvas);
        }

        if (mainMenuPanel != null) mainMenuPanel.SetActive(view == ActiveMenuView.MainMenu);
        if (controlsPanel != null) controlsPanel.SetActive(view == ActiveMenuView.Controls);
        if (pausePanel != null) pausePanel.SetActive(view == ActiveMenuView.PauseMenu);
        if (gameOverPanel != null) gameOverPanel.SetActive(view == ActiveMenuView.GameOver);

        if (upgradeMenuCanvas != null)
        {
            if (view == ActiveMenuView.LevelUp)
            {
                PlaceCanvasInFrontOfPlayer(upgradeMenuCanvas.transform, 2.0f, 0.0f);
            }
            upgradeMenuCanvas.gameObject.SetActive(view == ActiveMenuView.LevelUp);
        }
    }

    public void ShowStartAltarMenu()
    {
        isRunActive = false;
        isGameOver = false;
        isSelectingUpgrade = false;
        isPaused = false;
        Time.timeScale = 1f;

        ClearActiveEnemiesAndLoot();
        if (ArenaManager.Instance != null)
        {
            ArenaManager.Instance.SetBossEventDarkSky(false);
        }

        UpdateArenaCardSelectionVisual();
        UpdateDifficultyButtonsVisual();
        if (mainStatsBannerText != null)
        {
            mainStatsBannerText.text = $"BEST KILLS: {BestKills}   |   BOSSES DEFEATED: {TotalBossesDefeated}";
        }

        SetActiveMenuView(ActiveMenuView.MainMenu, distance: 2.35f);
    }

    public void ShowControlsMenu(ActiveMenuView fromView, bool firstLaunchMode = false)
    {
        controlsReturnTarget = fromView;
        isFirstLaunchTutorial = firstLaunchMode;

        if (controlsActionBtn != null && controlsActionBtn.Label != null)
        {
            controlsActionBtn.Label.text = firstLaunchMode ? "GOT IT — READY TO PLAY" : "BACK";
        }

        SetActiveMenuView(ActiveMenuView.Controls, distance: 2.25f);
    }

    private void OnControlsBackClicked()
    {
        PlayUIClickFeedback();

        if (isFirstLaunchTutorial)
        {
            PlayerPrefs.SetInt(TutorialSeenPrefKey, 1);
            PlayerPrefs.Save();
            isFirstLaunchTutorial = false;
            ShowStartAltarMenu();
            return;
        }

        if (controlsReturnTarget == ActiveMenuView.PauseMenu && isRunActive && !isGameOver)
        {
            SetActiveMenuView(ActiveMenuView.PauseMenu, distance: 2.15f);
        }
        else
        {
            ShowStartAltarMenu();
        }
    }

    public void SelectArena(ArenaManager.ArenaType arena)
    {
        if (ArenaManager.Instance != null)
        {
            ArenaManager.Instance.ApplyArena(arena, force: true);
        }
        if (altarMenuCanvas != null && altarMenuCanvas.gameObject.activeInHierarchy)
        {
            PlaceCanvasInFrontOfPlayer(altarMenuCanvas.transform, 2.35f, -0.02f);
        }
        UpdateArenaCardSelectionVisual();
        PlayUIClickFeedback();
    }

    public void ToggleSelectedArena()
    {
        ArenaManager.ArenaType next = (ArenaManager.Instance != null && ArenaManager.Instance.IsInfernoArena)
            ? ArenaManager.ArenaType.Forest
            : ArenaManager.ArenaType.Inferno;
        SelectArena(next);
    }

    private void UpdateArenaCardSelectionVisual()
    {
        bool isInferno = ArenaManager.Instance != null && ArenaManager.Instance.IsInfernoArena;

        if (forestArenaCardBtn != null)
        {
            forestArenaCardBtn.BaseBorderColor = !isInferno ? FantasyUITheme.ForestEmerald : FantasyUITheme.SubtleBorder;
            forestArenaCardBtn.BaseBgColor = !isInferno
                ? new Color(0.10f, 0.20f, 0.14f, 0.96f)
                : FantasyUITheme.CardBgDark;
            if (forestArenaCardBtn.Border != null) forestArenaCardBtn.Border.color = forestArenaCardBtn.BaseBorderColor;
            if (forestArenaCardBtn.Background != null) forestArenaCardBtn.Background.color = forestArenaCardBtn.BaseBgColor;
        }

        if (infernoArenaCardBtn != null)
        {
            infernoArenaCardBtn.BaseBorderColor = isInferno ? FantasyUITheme.InfernoOrange : FantasyUITheme.SubtleBorder;
            infernoArenaCardBtn.BaseBgColor = isInferno
                ? new Color(0.22f, 0.11f, 0.09f, 0.96f)
                : FantasyUITheme.CardBgDark;
            if (infernoArenaCardBtn.Border != null) infernoArenaCardBtn.Border.color = infernoArenaCardBtn.BaseBorderColor;
            if (infernoArenaCardBtn.Background != null) infernoArenaCardBtn.Background.color = infernoArenaCardBtn.BaseBgColor;
        }
    }

    public void SelectDifficulty(int diffIndex)
    {
        currentDifficulty = (GameDifficulty)Mathf.Clamp(diffIndex, 0, 2);
        UpdateDifficultyButtonsVisual();
        PlayUIClickFeedback();
    }

    private void UpdateDifficultyButtonsVisual()
    {
        Color[] activeColors = { FantasyUITheme.ForestEmerald, FantasyUITheme.ArcaneCyan, FantasyUITheme.DangerRed };

        for (int i = 0; i < difficultyButtons.Length; i++)
        {
            FantasyUITheme.UIButtonEntry entry = difficultyButtons[i];
            if (entry == null) continue;
            bool selected = (int)currentDifficulty == i;

            entry.BaseBgColor = selected
                ? Color.Lerp(FantasyUITheme.CardBg, activeColors[i], 0.42f)
                : FantasyUITheme.CardBgDark;
            entry.BaseBorderColor = selected ? activeColors[i] : FantasyUITheme.SubtleBorder;

            if (entry.Background != null) entry.Background.color = entry.BaseBgColor;
            if (entry.Border != null) entry.Border.color = entry.BaseBorderColor;
        }
    }

    public void StartNewGameRun()
    {
        PlayUIClickFeedback();
        ClearActiveEnemiesAndLoot();

        CurrentLevel = 1;
        CurrentExp = 0;
        ExpToNextLevel = startingExpToLevel;
        CurrentKills = 0;
        CurrentKillStreak = 0;
        MaxRunKillStreak = 0;
        RunBossesDefeated = 0;
        killStreakTimer = 0f;
        pendingLevelUps = 0;

        isGameOver = false;
        isSelectingUpgrade = false;
        isPaused = false;
        isRunActive = true;
        Time.timeScale = 1f;

        if (playerHealth != null) playerHealth.ResetPlayerForNewRun();
        if (gestureCaster != null) gestureCaster.ResetUpgradesForNewRun();
        if (enemySpawner != null) enemySpawner.ResetSpawnerForNewRun();

        SetActiveMenuView(ActiveMenuView.None);
        RefreshWristAndScoreUI();
    }

    public void TriggerGameOver()
    {
        if (isGameOver) return;

        isGameOver = true;
        isRunActive = false;
        isSelectingUpgrade = false;
        isPaused = false;
        CurrentKillStreak = 0;
        killStreakTimer = 0f;
        Time.timeScale = 1f;

        bool isNewRecord = false;
        if (CurrentKills > BestKills)
        {
            BestKills = CurrentKills;
            PlayerPrefs.SetInt(BestKillsPrefKey, BestKills);
            PlayerPrefs.Save();
            isNewRecord = true;
        }

        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] != null)
            {
                EnemyAttack atk = enemies[i].GetComponent<EnemyAttack>();
                if (atk != null) atk.StopForGameOver();
            }
        }

        int finalScore = CurrentKills * 100 + RunBossesDefeated * 500 + MaxRunKillStreak * 50;
        if (goFinalScoreValue != null) goFinalScoreValue.text = finalScore.ToString("N0");
        if (goTotalKillsValue != null) goTotalKillsValue.text = CurrentKills.ToString();
        if (goMaxStreakValue != null) goMaxStreakValue.text = $"x{Mathf.Max(1, MaxRunKillStreak)}";
        if (goBestRecordValue != null) goBestRecordValue.text = BestKills.ToString();
        if (goNewRecordBadge != null) goNewRecordBadge.gameObject.SetActive(isNewRecord);

        SetActiveMenuView(ActiveMenuView.GameOver, distance: 2.25f);

        if (gameOverClip != null)
        {
            Vector3 pos = Camera.main != null ? Camera.main.transform.position : transform.position;
            ObjectPoolManager.Play3DSoundAtPoint(gameOverClip, pos, 0.95f, 0.95f, 1.5f, 20f);
        }
    }

    private void ClearActiveEnemiesAndLoot()
    {
        for (int i = EnemyHealth.ActiveEnemies.Count - 1; i >= 0; i--)
        {
            EnemyHealth eh = EnemyHealth.ActiveEnemies[i];
            if (eh != null && eh.gameObject.activeInHierarchy)
            {
                ObjectPoolManager.Release(eh.gameObject);
            }
        }

        for (int i = activeLootOrbs.Count - 1; i >= 0; i--)
        {
            LootOrb orb = activeLootOrbs[i];
            if (orb != null && orb.gameObject.activeSelf)
            {
                orb.gameObject.SetActive(false);
                lootPool.Push(orb);
            }
        }
        activeLootOrbs.Clear();

        DragonProjectile.ClearAllActive();
        BossShieldCrystal.ClearAllActive();
        ArcaneMissile.ClearAllActive();
        if (eventBannerRoot != null) eventBannerRoot.SetActive(false);
    }

    // =========================================================================
    // KILLS, STREAK, LOOT & LEVEL-UP
    // =========================================================================

    public void RegisterEnemyKill(Vector3 deathPosition, bool wasBoss, int customExpReward = 20, float customRuneChance = -1f)
    {
        CurrentKills++;

        if (wasBoss)
        {
            RunBossesDefeated++;
            TotalBossesDefeated++;
            PlayerPrefs.SetInt(TotalBossesPrefKey, TotalBossesDefeated);
        }

        if (killStreakTimer > 0f) CurrentKillStreak++;
        else CurrentKillStreak = 1;

        if (CurrentKillStreak > MaxRunKillStreak) MaxRunKillStreak = CurrentKillStreak;
        killStreakTimer = killStreakWindow;

        if (CurrentKills > BestKills)
        {
            BestKills = CurrentKills;
            PlayerPrefs.SetInt(BestKillsPrefKey, BestKills);
        }

        int orbCount = wasBoss ? Mathf.Max(1, bossExpOrbCount) : 1;
        int expPerOrb = customExpReward > 0 ? customExpReward : baseOrcExpReward;

        for (int i = 0; i < orbCount; i++)
        {
            Vector3 offset = orbCount > 1
                ? new Vector3(Mathf.Cos(i * Mathf.PI * 2f / orbCount) * 0.65f, 0f, Mathf.Sin(i * Mathf.PI * 2f / orbCount) * 0.65f)
                : Vector3.zero;
            SpawnLootOrb(LootOrb.LootType.ExperienceOrb, deathPosition + offset, expPerOrb, 0f, expPickupClip, isBigBossOrb: wasBoss);
        }

        float runeChance = customRuneChance >= 0f ? customRuneChance : healthRuneDropChance;
        if (wasBoss || Random.value <= runeChance)
        {
            Vector3 runeOffset = new Vector3(Random.Range(-0.45f, 0.45f), 0.1f, Random.Range(-0.45f, 0.45f));
            SpawnLootOrb(LootOrb.LootType.HealthRune, deathPosition + runeOffset, 0, healthRuneHealAmount, healthRunePickupClip, isBigBossOrb: false);
        }

        if (enemySpawner == null) enemySpawner = Object.FindAnyObjectByType<EnemySpawner>();
        if (enemySpawner != null) enemySpawner.NotifyEnemyKilled(CurrentKills);

        RefreshWristAndScoreUI();
    }

    public void SpawnLootOrb(LootOrb.LootType type, Vector3 position, int expVal, float healVal, AudioClip clip, bool isBigBossOrb = false)
    {
        SyncDefaultGemPrefabs();

        LootOrb orb = null;
        while (lootPool.Count > 0 && orb == null) orb = lootPool.Pop();

        if (orb == null)
        {
            GameObject go = new GameObject(type == LootOrb.LootType.ExperienceOrb ? "PooledExpOrb" : "PooledHealthRune");
            orb = go.AddComponent<LootOrb>();
        }

        orb.expGemPrefab = expGemPrefab;
        orb.bossExpGemPrefab = bossExpGemPrefab;
        orb.healthRunePrefab = healthRunePrefab;

        if (!activeLootOrbs.Contains(orb)) activeLootOrbs.Add(orb);
        orb.InitLoot(type, position, expVal, healVal, clip, isBigBossOrb);
    }

    public void ReturnLootOrbToPool(LootOrb orb)
    {
        if (orb == null) return;
        activeLootOrbs.Remove(orb);
        lootPool.Push(orb);
    }

    public void AddExperience(int amount)
    {
        if (!isRunActive || isGameOver || amount <= 0) return;

        int scaledExp = Mathf.RoundToInt(amount * KillStreakExpMultiplier);
        CurrentExp += Mathf.Max(1, scaledExp);

        while (CurrentExp >= ExpToNextLevel)
        {
            CurrentExp -= ExpToNextLevel;
            CurrentLevel++;
            ExpToNextLevel += expIncreasePerLevel;
            pendingLevelUps++;
        }

        RefreshWristAndScoreUI();

        if (pendingLevelUps > 0 && !isSelectingUpgrade && !isPaused)
        {
            OpenUpgradeSelectionWindow();
        }
    }

    private void OpenUpgradeSelectionWindow()
    {
        if (pendingLevelUps <= 0) return;
        pendingLevelUps--;

        isSelectingUpgrade = true;
        Time.timeScale = 0f;

        PickThreeRandomUpgrades();

        if (upgradeHeaderText != null)
        {
            upgradeHeaderText.text = $"LEVEL {CurrentLevel}  —  CHOOSE AN UPGRADE";
        }

        for (int i = 0; i < 3; i++)
        {
            UpgradeDefinition def = GetUpgradeDef(currentOfferedUpgrades[i]);
            if (upgradeCardTitleTexts[i] != null) upgradeCardTitleTexts[i].text = def.Title;
            if (upgradeCardDescTexts[i] != null) upgradeCardDescTexts[i].text = def.Description;
            if (upgradeCardButtons[i] != null)
            {
                upgradeCardButtons[i].BaseBgColor = Color.Lerp(FantasyUITheme.CardBg, def.AccentColor, 0.16f);
                upgradeCardButtons[i].BaseBorderColor = def.AccentColor;
                upgradeCardButtons[i].HoverBorderColor = FantasyUITheme.GoldGlow;
                if (upgradeCardButtons[i].Background != null) upgradeCardButtons[i].Background.color = upgradeCardButtons[i].BaseBgColor;
                if (upgradeCardButtons[i].Border != null) upgradeCardButtons[i].Border.color = def.AccentColor;
            }
        }

        SetActiveMenuView(ActiveMenuView.LevelUp, distance: 2.0f);

        if (levelUpClip != null)
        {
            Vector3 headPos = Camera.main != null ? Camera.main.transform.position : transform.position;
            ObjectPoolManager.Play3DSoundAtPoint(levelUpClip, headPos, 1.0f, 1.0f, 1.5f, 20f);
        }

        VRHaptics.SendBothHandsPulse(0.65f, 0.18f);
    }

    private void PickThreeRandomUpgrades()
    {
        int total = AllUpgrades.Length;
        int first = Random.Range(0, total);
        int second = (first + Random.Range(1, total)) % total;
        int third = (second + Random.Range(1, total)) % total;
        while (third == first || third == second) third = (third + 1) % total;

        currentOfferedUpgrades[0] = AllUpgrades[first].Id;
        currentOfferedUpgrades[1] = AllUpgrades[second].Id;
        currentOfferedUpgrades[2] = AllUpgrades[third].Id;
    }

    private UpgradeDefinition GetUpgradeDef(UpgradeId id)
    {
        for (int i = 0; i < AllUpgrades.Length; i++)
        {
            if (AllUpgrades[i].Id == id) return AllUpgrades[i];
        }
        return AllUpgrades[0];
    }

    public void SelectUpgradeCard(int cardIndex)
    {
        if (!isSelectingUpgrade || cardIndex < 0 || cardIndex >= 3) return;

        UpgradeId chosen = currentOfferedUpgrades[cardIndex];
        ApplyUpgrade(chosen);
        PlayUIClickFeedback();

        if (pendingLevelUps > 0)
        {
            OpenUpgradeSelectionWindow();
        }
        else
        {
            isSelectingUpgrade = false;
            SetActiveMenuView(ActiveMenuView.None);
            Time.timeScale = 1f;
        }

        RefreshWristAndScoreUI();
    }

    private void ApplyUpgrade(UpgradeId upgrade)
    {
        ResolveReferences();

        switch (upgrade)
        {
            case UpgradeId.FireballDamage:   if (gestureCaster != null) gestureCaster.fireballDamageMultiplier *= 1.25f; break;
            case UpgradeId.FireballRadius:   if (gestureCaster != null) gestureCaster.fireballExplosionRadiusMultiplier *= 1.30f; break;
            case UpgradeId.DoubleFireball:   if (gestureCaster != null) gestureCaster.extraFireballCount += 1; break;
            case UpgradeId.LightningDamage:  if (gestureCaster != null) gestureCaster.lightningDamagePerTick *= 1.25f; break;
            case UpgradeId.LightningDuration:if (gestureCaster != null) gestureCaster.UpgradeLightningDuration(2.0f); break;
            case UpgradeId.ChainLightning:   if (gestureCaster != null) gestureCaster.chainLightningTargets += 2; break;
            case UpgradeId.FrostDuration:    if (gestureCaster != null) gestureCaster.frostFreezeDuration += 2.0f; break;
            case UpgradeId.FrostCooldown:    if (gestureCaster != null) gestureCaster.frostCooldown *= 0.75f; break;
            case UpgradeId.MaxHealthAndHeal:    if (playerHealth != null) playerHealth.UpgradeMaxHealthAndHeal(25f, 50f); break;
            case UpgradeId.ShieldDuration:      if (gestureCaster != null) gestureCaster.shieldDuration += 2.0f; break;
            case UpgradeId.ArcaneMissilesBolts: if (gestureCaster != null) gestureCaster.bonusArcaneMissiles += 2; break;
            case UpgradeId.WindShockwaveForce:  if (gestureCaster != null) gestureCaster.windShockwaveForceMultiplier += 0.50f; break;
        }
    }

    private void RefreshWristAndScoreUI()
    {
        if (playerHealth == null) playerHealth = Object.FindAnyObjectByType<PlayerHealth>();
        if (playerHealth != null)
        {
            float expRatio = ExpToNextLevel > 0 ? (float)CurrentExp / ExpToNextLevel : 0f;
            int bossInterval = enemySpawner != null ? Mathf.Max(1, enemySpawner.killsToSpawnBoss) : 15;
            playerHealth.UpdateProgressionUI(CurrentLevel, expRatio, CurrentKills, bossInterval, CurrentKillStreak, KillStreakExpMultiplier);
        }
    }

    private void PlayUIHoverFeedback()
    {
        VRHaptics.SendPulse(XRNode.RightHand, 0.12f, 0.025f);
        AudioClip clip = uiHoverClip != null ? uiHoverClip : uiClickClip;
        if (clip != null)
        {
            Vector3 pos = Camera.main != null ? Camera.main.transform.position : transform.position;
            ObjectPoolManager.Play3DSoundAtPoint(clip, pos, 0.35f, 1.35f, 1.0f, 15f);
        }
    }

    private void PlayUIClickFeedback()
    {
        VRHaptics.SendPulse(XRNode.RightHand, 0.45f, 0.08f);
        if (uiClickClip != null)
        {
            Vector3 pos = Camera.main != null ? Camera.main.transform.position : transform.position;
            ObjectPoolManager.Play3DSoundAtPoint(uiClickClip, pos, 0.85f, 1.0f, 1.0f, 15f);
        }
    }

    private void PlaceCanvasInFrontOfPlayer(Transform canvasTr, float distance, float heightOffset)
    {
        Transform head = Camera.main != null ? Camera.main.transform : transform;
        Vector3 flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;

        Vector3 targetPos = head.position + flatForward * distance + Vector3.up * heightOffset;
        canvasTr.position = targetPos;
        canvasTr.rotation = Quaternion.LookRotation(flatForward, Vector3.up);
    }

    // =========================================================================
    // UNIFIED VR LASER POINTER & SMOOTH HOVER / CLICK INTERACTION
    // =========================================================================

    private void EnsurePointerLaser()
    {
        if (pointerLaser != null) return;

        GameObject laserObj = new GameObject("MenuRightHandLaser");
        laserObj.transform.SetParent(transform, false);
        pointerLaser = laserObj.AddComponent<LineRenderer>();
        pointerLaser.useWorldSpace = true;
        pointerLaser.positionCount = 2;
        pointerLaser.startWidth = 0.010f;
        pointerLaser.endWidth = 0.004f;
        pointerLaser.sharedMaterial = ObjectPoolManager.GetAdditiveParticleMaterial();
        pointerLaser.startColor = FantasyUITheme.GoldGlow;
        pointerLaser.endColor = FantasyUITheme.ArcaneCyan;
        pointerLaser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pointerLaser.receiveShadows = false;
        pointerLaser.enabled = false;
    }

    private List<FantasyUITheme.UIButtonEntry> GetCurrentMenuButtons()
    {
        switch (currentMenuView)
        {
            case ActiveMenuView.MainMenu:  return mainMenuButtons;
            case ActiveMenuView.Controls:  return controlsButtons;
            case ActiveMenuView.PauseMenu: return pauseMenuButtons;
            case ActiveMenuView.GameOver:  return gameOverButtons;
            case ActiveMenuView.LevelUp:   return levelUpButtons;
            default:                       return null;
        }
    }

    private void UpdateMenuLaserAndInput()
    {
        List<FantasyUITheme.UIButtonEntry> activeBtns = GetCurrentMenuButtons();
        if (activeBtns == null || currentMenuView == ActiveMenuView.None)
        {
            if (pointerLaser != null && pointerLaser.enabled) pointerLaser.enabled = false;
            lastHoveredButton = null;
            wasRightTriggerHeldLastFrame = IsRightTriggerCurrentlyPressed();
            return;
        }

        // Quick PC keyboard shortcuts for Editor testing
        if (Keyboard.current != null)
        {
            if (currentMenuView == ActiveMenuView.LevelUp)
            {
                if (Keyboard.current.digit1Key.wasPressedThisFrame) { SelectUpgradeCard(0); return; }
                if (Keyboard.current.digit2Key.wasPressedThisFrame) { SelectUpgradeCard(1); return; }
                if (Keyboard.current.digit3Key.wasPressedThisFrame) { SelectUpgradeCard(2); return; }
            }
            else if (currentMenuView == ActiveMenuView.MainMenu)
            {
                if (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame) { StartNewGameRun(); return; }
                if (Keyboard.current.digit1Key.wasPressedThisFrame) SelectDifficulty(0);
                if (Keyboard.current.digit2Key.wasPressedThisFrame) SelectDifficulty(1);
                if (Keyboard.current.digit3Key.wasPressedThisFrame) SelectDifficulty(2);
                if (Keyboard.current.tabKey.wasPressedThisFrame) ToggleSelectedArena();
            }
            else if (currentMenuView == ActiveMenuView.Controls)
            {
                if (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame) { OnControlsBackClicked(); return; }
            }
            else if (currentMenuView == ActiveMenuView.GameOver)
            {
                if (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame) { StartNewGameRun(); return; }
            }
        }

        Ray pointerRay = GetRightHandPointerRay();
        if (pointerLaser != null)
        {
            pointerLaser.enabled = true;
            pointerLaser.SetPosition(0, pointerRay.origin);
            pointerLaser.SetPosition(1, pointerRay.origin + pointerRay.direction * 3.0f);
        }

        FantasyUITheme.UIButtonEntry hovered = null;
        for (int i = 0; i < activeBtns.Count; i++)
        {
            FantasyUITheme.UIButtonEntry entry = activeBtns[i];
            if (entry != null && IsRayHittingRectTransform(pointerRay, entry.Rect, out Vector3 hitPt))
            {
                hovered = entry;
                if (pointerLaser != null) pointerLaser.SetPosition(1, hitPt);
                break;
            }
        }

        // Hover enter sound + micro haptic pulse
        if (hovered != null && hovered != lastHoveredButton)
        {
            PlayUIHoverFeedback();
        }
        lastHoveredButton = hovered;

        // Smooth Scale 1.05x & glowing border highlight on all buttons in active menu
        float dt = Time.unscaledDeltaTime;
        for (int i = 0; i < activeBtns.Count; i++)
        {
            FantasyUITheme.UIButtonEntry entry = activeBtns[i];
            if (entry == null || entry.Rect == null) continue;

            bool isHov = (entry == hovered);
            float targetScale = isHov ? 1.05f : 1.0f;
            entry.CurrentScale = Mathf.Lerp(entry.CurrentScale, targetScale, dt * 14f);
            entry.Rect.localScale = new Vector3(entry.CurrentScale, entry.CurrentScale, 1f);

            if (entry.Border != null)
            {
                Color targetBorder = isHov ? entry.HoverBorderColor : entry.BaseBorderColor;
                entry.Border.color = Color.Lerp(entry.Border.color, targetBorder, dt * 14f);
            }
            if (entry.Background != null)
            {
                Color targetBg = isHov
                    ? Color.Lerp(entry.BaseBgColor, entry.HoverBorderColor, 0.14f)
                    : entry.BaseBgColor;
                entry.Background.color = Color.Lerp(entry.Background.color, targetBg, dt * 14f);
            }
        }

        bool triggerNow = IsRightTriggerCurrentlyPressed();
        bool triggerJustPressed = triggerNow && !wasRightTriggerHeldLastFrame;
        wasRightTriggerHeldLastFrame = triggerNow;

        if (triggerJustPressed && hovered != null)
        {
            hovered.OnClick?.Invoke();
        }
    }

    private Ray GetRightHandPointerRay()
    {
        if (Mouse.current != null && Mouse.current.leftButton.isPressed && Camera.main != null)
        {
            return Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
        }

        if (rightHandRayOrigin == null) ResolveReferences();
        if (rightHandRayOrigin != null)
        {
            return new Ray(rightHandRayOrigin.position, rightHandRayOrigin.forward);
        }

        Transform cam = Camera.main != null ? Camera.main.transform : transform;
        return new Ray(cam.position, cam.forward);
    }

    private bool IsRightTriggerCurrentlyPressed()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;

        try
        {
            if (VRBase.VRInput.IsPressed(VRBase.Hand.Right, VRBase.VRButton.Trigger) ||
                VRBase.VRInput.IsPressed(VRBase.Hand.Right, VRBase.VRButton.Primary))
            {
                return true;
            }
        }
        catch { }

        UnityEngine.XR.InputDevice rightDev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (rightDev.isValid)
        {
            if (rightDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool trig) && trig) return true;
            if (rightDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool prim) && prim) return true;
        }

        return false;
    }

    private static bool IsRayHittingRectTransform(Ray ray, RectTransform rect, out Vector3 hitWorldPoint)
    {
        hitWorldPoint = Vector3.zero;
        if (rect == null || !rect.gameObject.activeInHierarchy) return false;

        Plane plane = new Plane(rect.forward, rect.position);
        if (!plane.Raycast(ray, out float enterDist) || enterDist <= 0f || enterDist > 12f)
            return false;

        hitWorldPoint = ray.GetPoint(enterDist);
        Vector3 localPt = rect.InverseTransformPoint(hitWorldPoint);
        return rect.rect.Contains(new Vector2(localPt.x, localPt.y));
    }

    // =========================================================================
    // POLISHED FANTASY UI BUILDERS (ALL ENGLISH, TEXTMESHPRO, 9-SLICE ROUNDED)
    // =========================================================================

    private void BuildAllMenus()
    {
        if (altarMenuCanvas == null)
        {
            GameObject canvasObj = new GameObject("AltarMenuCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(VRBase.VRCanvas));
            altarMenuCanvas = canvasObj.GetComponent<Canvas>();
            altarMenuCanvas.renderMode = RenderMode.WorldSpace;

            RectTransform canvasRect = canvasObj.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(960f, 620f);
            canvasRect.localScale = Vector3.one * 0.0022f;
        }

        Transform root = altarMenuCanvas.transform;
        BuildMainMenuHub(root);
        BuildControlsSpellbookPanel(root);
        BuildPauseMenuPanel(root);
        BuildGameOverPanel(root);
    }

    private void BuildMainMenuHub(Transform parent)
    {
        mainMenuPanel = FantasyUITheme.CreateRoundedPanel(
            "MainMenuHubPanel", parent, Vector2.zero, new Vector2(940f, 610f),
            FantasyUITheme.PanelBg, FantasyUITheme.GoldAccent, out _, out _);
        Transform p = mainMenuPanel.transform;

        // Header
        FantasyUITheme.CreateTMP("Title", p, new Vector2(0f, 250f), new Vector2(860f, 56f),
            "MAGE ARENA VR", 44f, FontStyles.Bold, FantasyUITheme.GoldGlow, TextAlignmentOptions.Center);
        FantasyUITheme.CreateTMP("Subtitle", p, new Vector2(0f, 206f), new Vector2(860f, 32f),
            "Choose Your Arena & Master the Elements", 19f, FontStyles.Normal, FantasyUITheme.TextMuted, TextAlignmentOptions.Center);
        FantasyUITheme.CreateDividerLine(p, new Vector2(0f, 180f), 820f, new Color(0.95f, 0.76f, 0.28f, 0.45f));

        // Block 1: Arena Selection Cards
        FantasyUITheme.CreateTMP("ArenaLabel", p, new Vector2(0f, 152f), new Vector2(820f, 28f),
            "SELECT ARENA", 16f, FontStyles.Bold, FantasyUITheme.GoldAccent, TextAlignmentOptions.Center);

        forestArenaCardBtn = FantasyUITheme.CreateButton(
            "ForestArenaCard", p, new Vector2(-215f, 68f), new Vector2(405f, 128f),
            "", 20f, FantasyUITheme.CardBg, FantasyUITheme.ForestEmerald, FantasyUITheme.GoldGlow,
            () => SelectArena(ArenaManager.ArenaType.Forest));
        FantasyUITheme.CreateTMP("ForestTitle", forestArenaCardBtn.Rect, new Vector2(0f, 26f), new Vector2(375f, 38f),
            "FOREST ARENA", 25f, FontStyles.Bold, FantasyUITheme.ForestEmerald, TextAlignmentOptions.Center);
        FantasyUITheme.CreateTMP("ForestDesc", forestArenaCardBtn.Rect, new Vector2(0f, -20f), new Vector2(375f, 52f),
            "Daylight Woods • Melee Orc Hordes\nForest Boss", 16f, FontStyles.Normal, FantasyUITheme.TextMuted, TextAlignmentOptions.Center);
        mainMenuButtons.Add(forestArenaCardBtn);

        infernoArenaCardBtn = FantasyUITheme.CreateButton(
            "InfernoArenaCard", p, new Vector2(215f, 68f), new Vector2(405f, 128f),
            "", 20f, FantasyUITheme.CardBgDark, FantasyUITheme.SubtleBorder, FantasyUITheme.GoldGlow,
            () => SelectArena(ArenaManager.ArenaType.Inferno));
        FantasyUITheme.CreateTMP("InfernoTitle", infernoArenaCardBtn.Rect, new Vector2(0f, 26f), new Vector2(375f, 38f),
            "INFERNO ARENA", 25f, FontStyles.Bold, FantasyUITheme.InfernoOrange, TextAlignmentOptions.Center);
        FantasyUITheme.CreateTMP("InfernoDesc", infernoArenaCardBtn.Rect, new Vector2(0f, -20f), new Vector2(375f, 52f),
            "Volcanic Lava • 4 Elemental Dragons\nOverlord Event", 16f, FontStyles.Normal, FantasyUITheme.TextMuted, TextAlignmentOptions.Center);
        mainMenuButtons.Add(infernoArenaCardBtn);

        // Block 2: Difficulty Selector (EASY / NORMAL / HARD)
        FantasyUITheme.CreateTMP("DiffLabel", p, new Vector2(0f, -18f), new Vector2(820f, 26f),
            "DIFFICULTY", 16f, FontStyles.Bold, FantasyUITheme.GoldAccent, TextAlignmentOptions.Center);

        string[] diffTitles = { "EASY", "NORMAL", "HARD" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            float xPos = (i - 1) * 276f;
            FantasyUITheme.UIButtonEntry dBtn = FantasyUITheme.CreateButton(
                $"DifficultyBtn_{i}", p, new Vector2(xPos, -64f), new Vector2(256f, 54f),
                diffTitles[i], 21f, FantasyUITheme.CardBgDark, FantasyUITheme.SubtleBorder, FantasyUITheme.GoldGlow,
                () => SelectDifficulty(idx));
            difficultyButtons[i] = dBtn;
            mainMenuButtons.Add(dBtn);
        }

        // Block 3: Records Banner + START GAME & HOW TO PLAY / CONTROLS
        FantasyUITheme.CreateRoundedPanel("StatsBar", p, new Vector2(0f, -124f), new Vector2(820f, 44f),
            FantasyUITheme.CardBgDark, new Color(0.28f, 0.85f, 1f, 0.45f), out _, out _);
        mainStatsBannerText = FantasyUITheme.CreateTMP("StatsText", p, new Vector2(0f, -124f), new Vector2(800f, 38f),
            $"BEST KILLS: {BestKills}   |   BOSSES DEFEATED: {TotalBossesDefeated}",
            18f, FontStyles.Bold, FantasyUITheme.ArcaneCyan, TextAlignmentOptions.Center);

        FantasyUITheme.UIButtonEntry startBtn = FantasyUITheme.CreateButton(
            "StartGameBtn", p, new Vector2(-155f, -206f), new Vector2(490f, 78f),
            "START GAME", 30f, new Color(0.86f, 0.42f, 0.08f, 0.98f), FantasyUITheme.GoldAccent, FantasyUITheme.GoldGlow,
            StartNewGameRun);
        mainMenuButtons.Add(startBtn);

        FantasyUITheme.UIButtonEntry controlsBtn = FantasyUITheme.CreateButton(
            "HowToPlayBtn", p, new Vector2(260f, -206f), new Vector2(300f, 78f),
            "HOW TO PLAY\nCONTROLS", 18f, FantasyUITheme.CardBg, FantasyUITheme.ArcaneCyan, FantasyUITheme.GoldGlow,
            () => { PlayUIClickFeedback(); ShowControlsMenu(ActiveMenuView.MainMenu, firstLaunchMode: false); });
        mainMenuButtons.Add(controlsBtn);

        FantasyUITheme.CreateTMP("MainHint", p, new Vector2(0f, -274f), new Vector2(860f, 26f),
            "Point Right Controller at any button and press Trigger", 14f, FontStyles.Italic, FantasyUITheme.TextMuted, TextAlignmentOptions.Center);

        mainMenuPanel.SetActive(false);
    }

    private void BuildControlsSpellbookPanel(Transform parent)
    {
        controlsPanel = FantasyUITheme.CreateRoundedPanel(
            "ControlsSpellbookPanel", parent, Vector2.zero, new Vector2(960f, 620f),
            FantasyUITheme.PanelBg, FantasyUITheme.ArcaneCyan, out _, out _);
        Transform p = controlsPanel.transform;

        FantasyUITheme.CreateTMP("ControlsTitle", p, new Vector2(0f, 260f), new Vector2(880f, 48f),
            "CONTROLS & SPELLBOOK", 36f, FontStyles.Bold, FantasyUITheme.GoldGlow, TextAlignmentOptions.Center);
        FantasyUITheme.CreateDividerLine(p, new Vector2(0f, 228f), 860f, new Color(0.28f, 0.85f, 1f, 0.45f));

        // Left Controller Column
        GameObject leftCol = FantasyUITheme.CreateRoundedPanel("LeftControllerColumn", p, new Vector2(-225f, 35f), new Vector2(430f, 345f),
            FantasyUITheme.CardBgDark, new Color(0.28f, 0.85f, 1f, 0.55f), out _, out _);
        FantasyUITheme.CreateTMP("LeftHeader", leftCol.transform, new Vector2(0f, 146f), new Vector2(400f, 34f),
            "LEFT CONTROLLER", 22f, FontStyles.Bold, FantasyUITheme.ArcaneCyan, TextAlignmentOptions.Center);

        // Actual left-hand bindings read from GestureCaster, ContinuousMove & GameProgressionManager
        string leftLightningLabel = gestureCaster != null ? gestureCaster.leftLightningButton.ToString() : "Trigger";
        AddControlRow(leftCol.transform, 90f,  $"[{leftLightningLabel}]", FantasyUITheme.ArcaneCyan,    "Stream Lightning",    "Hold to channel lightning arcs");
        AddControlRow(leftCol.transform, 20f,  "[X Button]",              new Color(0.35f, 0.92f, 1f),  "Frost Nova",          "Freezes nearby enemies in 6.5m");
        AddControlRow(leftCol.transform, -50f, "[Thumbstick]",            FantasyUITheme.ForestEmerald, "Smooth Movement",     "Walk across the battle arena");
        AddControlRow(leftCol.transform, -120f,"[Menu / Y]",              FantasyUITheme.GoldAccent,    "Pause Menu",          "Pause game & view controls");

        // Right Controller Column
        GameObject rightCol = FantasyUITheme.CreateRoundedPanel("RightControllerColumn", p, new Vector2(225f, 35f), new Vector2(430f, 345f),
            FantasyUITheme.CardBgDark, new Color(1.0f, 0.48f, 0.16f, 0.55f), out _, out _);
        FantasyUITheme.CreateTMP("RightHeader", rightCol.transform, new Vector2(0f, 146f), new Vector2(400f, 34f),
            "RIGHT CONTROLLER", 22f, FontStyles.Bold, FantasyUITheme.InfernoOrange, TextAlignmentOptions.Center);

        // Actual right-hand bindings read from GestureCaster, Teleporter & SnapTurn
        AddControlRow(rightCol.transform, 102f, "[Trigger]",       FantasyUITheme.InfernoOrange,        "Fireball & Shield", "Hold to charge; draw Square = Shield");
        AddControlRow(rightCol.transform, 42f,  "[B Button]",      new Color(0.62f, 0.42f, 1f),         "Arcane Missiles",   "Fires 3 homing arcane bolts");
        AddControlRow(rightCol.transform, -18f, "[Grip]",          new Color(0.75f, 0.95f, 1f),         "Wind Shockwave",    "Air blast: knockback & 1.2s stun");
        AddControlRow(rightCol.transform, -78f, "[Stick Forward]", FantasyUITheme.ForestEmerald,        "Teleport Arc",      "Aim arc on platform & release");
        AddControlRow(rightCol.transform, -138f,"[Stick L / R]",   FantasyUITheme.GoldAccent,           "Snap Turn & UI",    "Turn 45 deg; Trigger clicks UI");

        // Combat Tips Section
        FantasyUITheme.CreateRoundedPanel("CombatTipsBox", p, new Vector2(0f, -172f), new Vector2(880f, 54f),
            new Color(0.14f, 0.11f, 0.08f, 0.95f), FantasyUITheme.GoldAccent, out _, out _);
        FantasyUITheme.CreateTMP("CombatTipsText", p, new Vector2(0f, -172f), new Vector2(850f, 44f),
            "TIP: Freeze enemies first, then shatter them with Fireball or Lightning for bonus combo damage!",
            16f, FontStyles.Bold, FantasyUITheme.GoldGlow, TextAlignmentOptions.Center);

        // Action / Back Button
        controlsActionBtn = FantasyUITheme.CreateButton(
            "ControlsBackBtn", p, new Vector2(0f, -248f), new Vector2(420f, 66f),
            "BACK", 24f, new Color(0.16f, 0.56f, 0.34f, 0.98f), FantasyUITheme.GoldAccent, FantasyUITheme.GoldGlow,
            OnControlsBackClicked);
        controlsButtons.Add(controlsActionBtn);

        controlsPanel.SetActive(false);
    }

    private void AddControlRow(Transform parent, float yPos, string badgeText, Color badgeColor, string title, string desc)
    {
        FantasyUITheme.CreateRoundedPanel($"Badge_{title}", parent, new Vector2(-132f, yPos), new Vector2(138f, 46f),
            Color.Lerp(FantasyUITheme.CardBg, badgeColor, 0.28f), badgeColor, out _, out _);
        FantasyUITheme.CreateTMP($"BadgeTxt_{title}", parent, new Vector2(-132f, yPos), new Vector2(130f, 40f),
            badgeText, 15f, FontStyles.Bold, FantasyUITheme.TextPrimary, TextAlignmentOptions.Center);

        FantasyUITheme.CreateTMP($"Title_{title}", parent, new Vector2(72f, yPos + 12f), new Vector2(252f, 24f),
            title, 17f, FontStyles.Bold, FantasyUITheme.TextPrimary, TextAlignmentOptions.Left);
        FantasyUITheme.CreateTMP($"Desc_{title}", parent, new Vector2(72f, yPos - 12f), new Vector2(252f, 24f),
            desc, 13.5f, FontStyles.Normal, FantasyUITheme.TextMuted, TextAlignmentOptions.Left);
    }

    private void BuildPauseMenuPanel(Transform parent)
    {
        pausePanel = FantasyUITheme.CreateRoundedPanel(
            "PauseMenuPanel", parent, Vector2.zero, new Vector2(560f, 520f),
            FantasyUITheme.PanelBg, FantasyUITheme.GoldAccent, out _, out _);
        Transform p = pausePanel.transform;

        FantasyUITheme.CreateTMP("PauseTitle", p, new Vector2(0f, 195f), new Vector2(500f, 52f),
            "GAME PAUSED", 38f, FontStyles.Bold, FantasyUITheme.GoldGlow, TextAlignmentOptions.Center);
        FantasyUITheme.CreateDividerLine(p, new Vector2(0f, 156f), 440f, new Color(0.95f, 0.76f, 0.28f, 0.45f));

        pauseMenuButtons.Add(FantasyUITheme.CreateButton(
            "ResumeBtn", p, new Vector2(0f, 92f), new Vector2(400f, 66f),
            "RESUME", 24f, new Color(0.16f, 0.62f, 0.34f, 0.98f), FantasyUITheme.ForestEmerald, FantasyUITheme.GoldGlow,
            ResumeFromPause));

        pauseMenuButtons.Add(FantasyUITheme.CreateButton(
            "PauseControlsBtn", p, new Vector2(0f, 8f), new Vector2(400f, 66f),
            "CONTROLS", 24f, FantasyUITheme.CardBg, FantasyUITheme.ArcaneCyan, FantasyUITheme.GoldGlow,
            () => { PlayUIClickFeedback(); ShowControlsMenu(ActiveMenuView.PauseMenu, firstLaunchMode: false); }));

        pauseMenuButtons.Add(FantasyUITheme.CreateButton(
            "PauseRestartBtn", p, new Vector2(0f, -76f), new Vector2(400f, 66f),
            "RESTART", 24f, FantasyUITheme.CardBg, FantasyUITheme.InfernoOrange, FantasyUITheme.GoldGlow,
            StartNewGameRun));

        pauseMenuButtons.Add(FantasyUITheme.CreateButton(
            "PauseMainMenuBtn", p, new Vector2(0f, -160f), new Vector2(400f, 66f),
            "MAIN MENU", 24f, FantasyUITheme.CardBgDark, FantasyUITheme.SubtleBorder, FantasyUITheme.DangerRed,
            () => { PlayUIClickFeedback(); ShowStartAltarMenu(); }));

        pausePanel.SetActive(false);
    }

    private void BuildGameOverPanel(Transform parent)
    {
        gameOverPanel = FantasyUITheme.CreateRoundedPanel(
            "GameOverPanel", parent, Vector2.zero, new Vector2(820f, 540f),
            FantasyUITheme.PanelBg, FantasyUITheme.DangerRed, out _, out _);
        Transform p = gameOverPanel.transform;

        FantasyUITheme.CreateTMP("GameOverTitle", p, new Vector2(0f, 205f), new Vector2(740f, 56f),
            "GAME OVER", 44f, FontStyles.Bold, FantasyUITheme.DangerRed, TextAlignmentOptions.Center);

        goNewRecordBadge = FantasyUITheme.CreateTMP("NewRecordBadge", p, new Vector2(0f, 156f), new Vector2(500f, 30f),
            "NEW BEST RECORD!", 20f, FontStyles.Bold, FantasyUITheme.GoldGlow, TextAlignmentOptions.Center);
        goNewRecordBadge.gameObject.SetActive(false);

        FantasyUITheme.CreateDividerLine(p, new Vector2(0f, 134f), 700f, new Color(0.94f, 0.26f, 0.24f, 0.45f));

        // 4 Stat Cards in a 2x2 grid
        goFinalScoreValue = CreateStatCard(p, new Vector2(-185f, 52f), "FINAL SCORE", "0", FantasyUITheme.GoldGlow);
        goTotalKillsValue = CreateStatCard(p, new Vector2(185f, 52f),  "TOTAL KILLS", "0", FantasyUITheme.TextPrimary);
        goMaxStreakValue  = CreateStatCard(p, new Vector2(-185f, -54f),"MAX STREAK",  "x1", FantasyUITheme.ArcaneCyan);
        goBestRecordValue = CreateStatCard(p, new Vector2(185f, -54f), "BEST RECORD", "0", FantasyUITheme.ForestEmerald);

        // Action Buttons: PLAY AGAIN & MAIN MENU
        gameOverButtons.Add(FantasyUITheme.CreateButton(
            "PlayAgainBtn", p, new Vector2(-185f, -182f), new Vector2(340f, 74f),
            "PLAY AGAIN", 26f, new Color(0.86f, 0.42f, 0.08f, 0.98f), FantasyUITheme.GoldAccent, FantasyUITheme.GoldGlow,
            StartNewGameRun));

        gameOverButtons.Add(FantasyUITheme.CreateButton(
            "GameOverMainMenuBtn", p, new Vector2(185f, -182f), new Vector2(340f, 74f),
            "MAIN MENU", 24f, FantasyUITheme.CardBg, FantasyUITheme.SubtleBorder, FantasyUITheme.ArcaneCyan,
            () => { PlayUIClickFeedback(); ShowStartAltarMenu(); }));

        gameOverPanel.SetActive(false);
    }

    private TextMeshProUGUI CreateStatCard(Transform parent, Vector2 pos, string label, string value, Color valueColor)
    {
        GameObject card = FantasyUITheme.CreateRoundedPanel($"Stat_{label}", parent, pos, new Vector2(340f, 88f),
            FantasyUITheme.CardBgDark, FantasyUITheme.SubtleBorder, out _, out _);
        FantasyUITheme.CreateTMP("Label", card.transform, new Vector2(0f, 22f), new Vector2(310f, 24f),
            label, 15f, FontStyles.Bold, FantasyUITheme.TextMuted, TextAlignmentOptions.Center);
        return FantasyUITheme.CreateTMP("Value", card.transform, new Vector2(0f, -14f), new Vector2(310f, 40f),
            value, 30f, FontStyles.Bold, valueColor, TextAlignmentOptions.Center);
    }

    private void EnsureUpgradeSelectionUI()
    {
        if (upgradeMenuCanvas != null) return;

        GameObject canvasObj = new GameObject("UpgradeSelectionCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(VRBase.VRCanvas));
        upgradeMenuCanvas = canvasObj.GetComponent<Canvas>();
        upgradeMenuCanvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRect = canvasObj.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(920f, 480f);
        canvasRect.localScale = Vector3.one * 0.0021f;

        GameObject panelBg = FantasyUITheme.CreateRoundedPanel("UpgradeWindowBg", canvasRect, Vector2.zero, new Vector2(920f, 480f),
            FantasyUITheme.PanelBg, FantasyUITheme.GoldAccent, out _, out _);
        Transform p = panelBg.transform;

        upgradeHeaderText = FantasyUITheme.CreateTMP("UpgradeHeader", p, new Vector2(0f, 186f), new Vector2(840f, 52f),
            "LEVEL UP! CHOOSE AN UPGRADE", 30f, FontStyles.Bold, FantasyUITheme.GoldGlow, TextAlignmentOptions.Center);
        FantasyUITheme.CreateDividerLine(p, new Vector2(0f, 152f), 820f, new Color(0.95f, 0.76f, 0.28f, 0.45f));

        for (int i = 0; i < 3; i++)
        {
            int cardIdx = i;
            float xPos = (i - 1) * 282f;

            FantasyUITheme.UIButtonEntry cardBtn = FantasyUITheme.CreateButton(
                $"UpgradeCard_{i}", p, new Vector2(xPos, -12f), new Vector2(260f, 276f),
                "", 18f, FantasyUITheme.CardBg, FantasyUITheme.ArcaneCyan, FantasyUITheme.GoldGlow,
                () => SelectUpgradeCard(cardIdx));
            upgradeCardButtons[i] = cardBtn;
            levelUpButtons.Add(cardBtn);

            upgradeCardTitleTexts[i] = FantasyUITheme.CreateTMP($"CardTitle_{i}", cardBtn.Rect, new Vector2(0f, 70f), new Vector2(236f, 70f),
                "UPGRADE", 22f, FontStyles.Bold, FantasyUITheme.GoldGlow, TextAlignmentOptions.Center);
            upgradeCardDescTexts[i] = FantasyUITheme.CreateTMP($"CardDesc_{i}", cardBtn.Rect, new Vector2(0f, -20f), new Vector2(236f, 100f),
                "Description", 17f, FontStyles.Normal, FantasyUITheme.TextPrimary, TextAlignmentOptions.Center);
            FantasyUITheme.CreateTMP($"CardPrompt_{i}", cardBtn.Rect, new Vector2(0f, -106f), new Vector2(220f, 28f),
                $"[Trigger / Key {i + 1}]", 14f, FontStyles.Italic, FantasyUITheme.ArcaneCyan, TextAlignmentOptions.Center);
        }

        FantasyUITheme.CreateTMP("UpgradeFooter", p, new Vector2(0f, -196f), new Vector2(820f, 28f),
            "Game Paused  •  Point Right Controller at a card and press Trigger", 15f, FontStyles.Italic, FantasyUITheme.TextMuted, TextAlignmentOptions.Center);

        upgradeMenuCanvas.gameObject.SetActive(false);
    }
}
