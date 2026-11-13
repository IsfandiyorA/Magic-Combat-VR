using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.InputSystem;

/// <summary>
/// Центральный менеджер прогрессии, опыта (EXP), уровней (Roguelike Level-Up с паузой Time.timeScale = 0),
/// счётчика убийств (Score Bar), выпадения сфер опыта и рун лечения, сложности и интерактивного World Space меню.
/// </summary>
public class GameProgressionManager : MonoBehaviour
{
    public static GameProgressionManager Instance { get; private set; }

    /// <summary>
    /// Идёт ли сейчас активный бой (false — пока открыто стартовое меню алтаря или экран поражения).
    /// </summary>
    public static bool IsGameActive => Instance == null || Instance.isRunActive;

    /// <summary>
    /// Стоит ли игра на паузе выбора карточек улучшений (Time.timeScale = 0).
    /// </summary>
    public static bool IsUpgradeMenuOpen => Instance != null && Instance.isSelectingUpgrade;

    public enum GameDifficulty
    {
        Easy = 0,     // Лёгкая: 75% HP орков, 85% скорости
        Normal = 1,   // Нормальная: 100% HP, 100% скорости
        Hardcore = 2  // Хардкор: 150% HP, 125% скорости
    }

    public enum UpgradeId
    {
        FireballDamage,     // +25% к урону фаербола
        FireballRadius,     // Увеличение радиуса взрыва фаербола (+35%)
        DoubleFireball,     // Двойной фаербол
        LightningDamage,    // +25% к периодическому урону молнии
        LightningDuration,  // +2 секунды к длительности заряда молнии
        ChainLightning,     // Цепная молния (перескакивает на соседних орков)
        FrostDuration,      // +2 секунды к длительности заморозки
        FrostCooldown,      // Уменьшение перезарядки заморозки на 25%
        MaxHealthAndHeal,   // +25 к макс. HP и мгновенное лечение
        ShieldDuration      // Увеличение длительности щита (+3 сек.)
    }

    private struct UpgradeDefinition
    {
        public UpgradeId Id;
        public string Title;
        public string Description;
        public Color AccentColor;
    }

    private const string BestKillsPrefKey = "MagicVR_BestKills";

    [Header("Ссылки на системы игрока и спавнер")]
    public PlayerHealth playerHealth;
    public GestureCaster gestureCaster;
    public EnemySpawner enemySpawner;
    public Transform rightHandRayOrigin;

    [Header("Настройки опыта (EXP) и Рун лечения")]
    public int baseOrcExpReward = 20;
    public int bossExpOrbCount = 5; // С Босса выпадает в 5 раз больше EXP (россыпь из 5 сфер)
    public int startingExpToLevel = 100;
    public int expIncreasePerLevel = 40;
    [Range(0f, 1f)] public float healthRuneDropChance = 0.20f;
    public float healthRuneHealAmount = 30f;

    [Header("Сложность (Лёгкая / Нормальная / Хардкор)")]
    public GameDifficulty currentDifficulty = GameDifficulty.Normal;

    [Header("Опциональные ссылки на World Space UI (создаются автоматически, если пусто)")]
    public Canvas altarMenuCanvas;
    public Canvas upgradeMenuCanvas;

    [Header("3D Звуки Прогрессии, Рун и Меню")]
    [Tooltip("Звук подбора сферы опыта (EXP)")]
    public AudioClip expPickupClip;
    [Tooltip("Звук подбора руны лечения (+30 HP)")]
    public AudioClip healthRunePickupClip;
    [Tooltip("Звук повышения уровня (Level Up)")]
    public AudioClip levelUpClip;
    [Tooltip("Звук нажатия на карточку улучшения или кнопку в меню")]
    public AudioClip uiClickClip;
    [Tooltip("Звук появления Босса")]
    public AudioClip bossSpawnClip;
    [Tooltip("Звук поражения игрока")]
    public AudioClip gameOverClip;

    // Текущая статистика забега
    public int CurrentLevel { get; private set; } = 1;
    public int CurrentExp { get; private set; } = 0;
    public int ExpToNextLevel { get; private set; } = 100;
    public int CurrentKills { get; private set; } = 0;
    public int BestKills { get; private set; } = 0;

    // Множители сложности для орков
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
    private int pendingLevelUps = 0;

    // Пул объектов лута (EXP сферы и Руны лечения)
    private readonly Stack<LootOrb> lootPool = new Stack<LootOrb>(24);
    private readonly List<LootOrb> activeLootOrbs = new List<LootOrb>(32);

    // Пул из 10 улучшений (выпадают 3 случайных)
    private static readonly UpgradeDefinition[] AllUpgrades = new UpgradeDefinition[]
    {
        new UpgradeDefinition
        {
            Id = UpgradeId.FireballDamage,
            Title = "🔥 МОЩЬ ОГНЯ",
            Description = "+25% к базовому урону\nФаербола",
            AccentColor = new Color(1f, 0.42f, 0.15f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.FireballRadius,
            Title = "💥 ПИРОКЛАЗМ",
            Description = "+35% к радиусу взрыва\nФаербола по площади",
            AccentColor = new Color(1f, 0.55f, 0.18f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.DoubleFireball,
            Title = "☄️ ДВОЙНОЙ ФАЕРБОЛ",
            Description = "+1 дополнительный снаряд\nпри каждом броске огня",
            AccentColor = new Color(1f, 0.32f, 0.22f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.LightningDamage,
            Title = "⚡ ВЫСОКОЕ НАПРЯЖЕНИЕ",
            Description = "+25% к периодическому\nурону Молнии",
            AccentColor = new Color(0.25f, 0.78f, 1f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.LightningDuration,
            Title = "🔋 СВЕРХКОНДЕНСАТОР",
            Description = "+2 сек. к длительности\nнепрерывного заряда Молнии",
            AccentColor = new Color(0.35f, 0.88f, 1f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.ChainLightning,
            Title = "🌩️ ЦЕПНАЯ МОЛНИЯ",
            Description = "Разряд перескакивает ещё\nна +2 ближайших врагов",
            AccentColor = new Color(0.45f, 0.65f, 1f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.FrostDuration,
            Title = "❄️ ВЕЧНАЯ МЕРЗЛОТА",
            Description = "+2 сек. к длительности\nполной Заморозки орков",
            AccentColor = new Color(0.3f, 0.95f, 1f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.FrostCooldown,
            Title = "🧊 ЛЕДЯНОЕ СЕРДЦЕ",
            Description = "-25% времени перезарядки\nволны Заморозки",
            AccentColor = new Color(0.2f, 0.85f, 0.95f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.MaxHealthAndHeal,
            Title = "💚 ЖИЗНЕННАЯ СИЛА",
            Description = "+25 к макс. здоровью HP\nи мгновенное лечение",
            AccentColor = new Color(0.25f, 0.95f, 0.45f, 1f)
        },
        new UpgradeDefinition
        {
            Id = UpgradeId.ShieldDuration,
            Title = "🛡️ ЭГИДА МАГА",
            Description = "+3 сек. к времени действия\nмагического купола Щита",
            AccentColor = new Color(0.65f, 0.5f, 1f, 1f)
        }
    };

    // Элементы World Space UI Алтаря (Старт / Поражение)
    private GameObject startPanelRoot;
    private GameObject gameOverPanelRoot;
    private Text altarTitleText;
    private Text altarBestRecordText;
    private Text gameOverStatsText;
    private Image[] difficultyButtonImages = new Image[3];
    private RectTransform[] startMenuButtonRects;
    private RectTransform retryButtonRect;

    // Элементы World Space UI выбора улучшений (Level-Up)
    private readonly UpgradeId[] currentOfferedUpgrades = new UpgradeId[3];
    private readonly RectTransform[] upgradeCardRects = new RectTransform[3];
    private readonly Image[] upgradeCardBgImages = new Image[3];
    private readonly Text[] upgradeCardTitleTexts = new Text[3];
    private readonly Text[] upgradeCardDescTexts = new Text[3];
    private Text upgradeHeaderText;

    // Луч-указка правой руки для гарантированного выбора карточек и кнопок в VR (в т.ч. при Time.timeScale = 0)
    private LineRenderer pointerLaser;
    private bool wasRightTriggerHeldLastFrame;
    private Font cachedFont;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        BestKills = PlayerPrefs.GetInt(BestKillsPrefKey, 0);
        ExpToNextLevel = startingExpToLevel;

        ResolveReferences();
        EnsurePointerLaser();
        EnsureAltarMenuUI();
        EnsureUpgradeSelectionUI();
    }

    private void Start()
    {
        ResolveReferences();
        ShowStartAltarMenu();
        RefreshWristAndScoreUI();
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
            if (rightAimObj != null)
            {
                rightHandRayOrigin = rightAimObj.transform;
            }
            else if (gestureCaster != null && gestureCaster.shootPoint != null)
            {
                rightHandRayOrigin = gestureCaster.shootPoint;
            }
        }
    }

    private Font GetDefaultFont()
    {
        if (cachedFont == null)
        {
            cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (cachedFont == null) cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
        return cachedFont;
    }

    private void Update()
    {
        // Поддержка взаимодействия лучом правой руки + Trigger (работает всегда, включая Time.timeScale = 0)
        UpdateMenuLaserAndInput();
    }

    // =========================================================================
    // 1. СТАРТОВОЕ МЕНЮ АЛТАРЯ И ЭКРАН ПОРАЖЕНИЯ
    // =========================================================================

    public void ShowStartAltarMenu()
    {
        isRunActive = false;
        isGameOver = false;
        isSelectingUpgrade = false;
        Time.timeScale = 1f;

        if (upgradeMenuCanvas != null) upgradeMenuCanvas.gameObject.SetActive(false);

        if (altarMenuCanvas != null)
        {
            PlaceCanvasInFrontOfPlayer(altarMenuCanvas.transform, 1.75f, -0.05f);
            altarMenuCanvas.gameObject.SetActive(true);
        }

        if (startPanelRoot != null) startPanelRoot.SetActive(true);
        if (gameOverPanelRoot != null) gameOverPanelRoot.SetActive(false);

        UpdateDifficultyButtonsVisual();
        if (altarBestRecordText != null)
        {
            altarBestRecordText.text = $"🏆 ЛУЧШИЙ РЕКОРД УБИЙСТВ: {BestKills}";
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
        for (int i = 0; i < difficultyButtonImages.Length; i++)
        {
            if (difficultyButtonImages[i] == null) continue;
            bool selected = (int)currentDifficulty == i;
            if (selected)
            {
                difficultyButtonImages[i].color = i == 0
                    ? new Color(0.18f, 0.72f, 0.35f, 0.98f)
                    : (i == 1 ? new Color(0.22f, 0.58f, 0.92f, 0.98f) : new Color(0.88f, 0.25f, 0.22f, 0.98f));
            }
            else
            {
                difficultyButtonImages[i].color = new Color(0.18f, 0.20f, 0.26f, 0.92f);
            }
        }
    }

    public void StartNewGameRun()
    {
        PlayUIClickFeedback();

        // Очищаем оставшихся врагов и сферы с прошлого забега
        ClearActiveEnemiesAndLoot();

        CurrentLevel = 1;
        CurrentExp = 0;
        ExpToNextLevel = startingExpToLevel;
        CurrentKills = 0;
        pendingLevelUps = 0;

        isGameOver = false;
        isSelectingUpgrade = false;
        isRunActive = true;
        Time.timeScale = 1f;

        if (playerHealth != null)
        {
            playerHealth.ResetPlayerForNewRun();
        }

        if (gestureCaster != null)
        {
            gestureCaster.ResetUpgradesForNewRun();
        }

        if (enemySpawner != null)
        {
            enemySpawner.ResetSpawnerForNewRun();
        }

        if (altarMenuCanvas != null)
        {
            altarMenuCanvas.gameObject.SetActive(false);
        }

        if (upgradeMenuCanvas != null)
        {
            upgradeMenuCanvas.gameObject.SetActive(false);
        }

        RefreshWristAndScoreUI();
    }

    /// <summary>
    /// Вызывается из PlayerHealth, когда HP игрока падает до 0 (без мгновенного перезапуска сцены).
    /// </summary>
    public void TriggerGameOver()
    {
        if (isGameOver) return;

        isGameOver = true;
        isRunActive = false;
        isSelectingUpgrade = false;
        Time.timeScale = 1f;

        bool isNewRecord = false;
        if (CurrentKills > BestKills)
        {
            BestKills = CurrentKills;
            PlayerPrefs.SetInt(BestKillsPrefKey, BestKills);
            PlayerPrefs.Save();
            isNewRecord = true;
        }

        // Останавливаем всех живых орков на сцене
        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] != null)
            {
                EnemyAttack atk = enemies[i].GetComponent<EnemyAttack>();
                if (atk != null) atk.StopForGameOver();
            }
        }

        if (upgradeMenuCanvas != null) upgradeMenuCanvas.gameObject.SetActive(false);

        if (altarMenuCanvas != null)
        {
            PlaceCanvasInFrontOfPlayer(altarMenuCanvas.transform, 1.65f, -0.05f);
            altarMenuCanvas.gameObject.SetActive(true);
        }

        if (startPanelRoot != null) startPanelRoot.SetActive(false);
        if (gameOverPanelRoot != null) gameOverPanelRoot.SetActive(true);

        if (gameOverStatsText != null)
        {
            string diffName = currentDifficulty switch
            {
                GameDifficulty.Easy => "Лёгкая",
                GameDifficulty.Hardcore => "Хардкор",
                _ => "Нормальная"
            };
            string recordTag = isNewRecord ? " (НОВЫЙ РЕКОРД!)" : "";
            gameOverStatsText.text =
                $"Сложность: {diffName}\n" +
                $"Достигнутый уровень: {CurrentLevel}\n" +
                $"Убито орков за забег: {CurrentKills}\n" +
                $"🏆 Лучший рекорд: {BestKills}{recordTag}";
        }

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
    }

    // =========================================================================
    // 2. СЧЁТЧИК УБИЙСТВ, СПАВН БОССА И ВЫПАДЕНИЕ ЛУТА (EXP + РУНА ЛЕЧЕНИЯ)
    // =========================================================================

    public void RegisterEnemyKill(Vector3 deathPosition, bool wasBoss, int customExpReward = 20, float customRuneChance = -1f)
    {
        CurrentKills++;

        if (CurrentKills > BestKills)
        {
            BestKills = CurrentKills;
            PlayerPrefs.SetInt(BestKillsPrefKey, BestKills);
        }

        // 1. Спавн сфер опыта (1 сфера по 20 EXP для обычного орка, 5 сфер для Босса)
        int orbCount = wasBoss ? Mathf.Max(1, bossExpOrbCount) : 1;
        int expPerOrb = customExpReward > 0 ? customExpReward : baseOrcExpReward;

        for (int i = 0; i < orbCount; i++)
        {
            Vector3 offset = orbCount > 1
                ? new Vector3(Mathf.Cos(i * Mathf.PI * 2f / orbCount) * 0.65f, 0f, Mathf.Sin(i * Mathf.PI * 2f / orbCount) * 0.65f)
                : Vector3.zero;
            SpawnLootOrb(LootOrb.LootType.ExperienceOrb, deathPosition + offset, expPerOrb, 0f, expPickupClip, isBigBossOrb: wasBoss);
        }

        // 2. Шанс 20% на выпадение Руны восполнения здоровья (+30 HP), с Босса — 100%
        float runeChance = customRuneChance >= 0f ? customRuneChance : healthRuneDropChance;
        if (wasBoss || Random.value <= runeChance)
        {
            Vector3 runeOffset = new Vector3(Random.Range(-0.45f, 0.45f), 0.1f, Random.Range(-0.45f, 0.45f));
            SpawnLootOrb(LootOrb.LootType.HealthRune, deathPosition + runeOffset, 0, healthRuneHealAmount, healthRunePickupClip, isBigBossOrb: false);
        }

        // 3. Проверка призыва Босса каждые N убийств (по умолчанию 15)
        if (enemySpawner == null) enemySpawner = Object.FindAnyObjectByType<EnemySpawner>();
        if (enemySpawner != null)
        {
            enemySpawner.NotifyEnemyKilled(CurrentKills);
        }

        RefreshWristAndScoreUI();
    }

    public void SpawnLootOrb(LootOrb.LootType type, Vector3 position, int expVal, float healVal, AudioClip clip, bool isBigBossOrb = false)
    {
        LootOrb orb = null;
        while (lootPool.Count > 0 && orb == null)
        {
            orb = lootPool.Pop();
        }

        if (orb == null)
        {
            GameObject go = new GameObject(type == LootOrb.LootType.ExperienceOrb ? "PooledExpOrb" : "PooledHealthRune");
            orb = go.AddComponent<LootOrb>();
        }

        if (!activeLootOrbs.Contains(orb))
        {
            activeLootOrbs.Add(orb);
        }

        orb.InitLoot(type, position, expVal, healVal, clip, isBigBossOrb);
    }

    public void ReturnLootOrbToPool(LootOrb orb)
    {
        if (orb == null) return;
        activeLootOrbs.Remove(orb);
        lootPool.Push(orb);
    }

    // =========================================================================
    // 3. ОПЫТ (EXP), ПОВЫШЕНИЕ УРОВНЯ И ROGUELIKE ВЫБОР 3 КАРТОЧЕК УЛУЧШЕНИЙ
    // =========================================================================

    public void AddExperience(int amount)
    {
        if (!isRunActive || isGameOver || amount <= 0) return;

        CurrentExp += amount;

        while (CurrentExp >= ExpToNextLevel)
        {
            CurrentExp -= ExpToNextLevel;
            CurrentLevel++;
            ExpToNextLevel += expIncreasePerLevel;
            pendingLevelUps++;
        }

        RefreshWristAndScoreUI();

        if (pendingLevelUps > 0 && !isSelectingUpgrade)
        {
            OpenUpgradeSelectionWindow();
        }
    }

    private void OpenUpgradeSelectionWindow()
    {
        if (pendingLevelUps <= 0) return;
        pendingLevelUps--;

        isSelectingUpgrade = true;
        Time.timeScale = 0f; // Пауза игрового мира, отслеживание головы и рук в VR продолжает работать

        // Выбираем 3 случайных неповторяющихся улучшения из пула 10 улучшений
        PickThreeRandomUpgrades();

        if (upgradeHeaderText != null)
        {
            upgradeHeaderText.text = $"✨ НОВЫЙ УРОВЕНЬ {CurrentLevel}! ВЫБЕРИТЕ УЛУЧШЕНИЕ ✨";
        }

        for (int i = 0; i < 3; i++)
        {
            UpgradeDefinition def = GetUpgradeDef(currentOfferedUpgrades[i]);
            if (upgradeCardTitleTexts[i] != null) upgradeCardTitleTexts[i].text = def.Title;
            if (upgradeCardDescTexts[i] != null) upgradeCardDescTexts[i].text = def.Description;
            if (upgradeCardBgImages[i] != null)
            {
                upgradeCardBgImages[i].color = Color.Lerp(new Color(0.12f, 0.14f, 0.20f, 0.96f), def.AccentColor, 0.25f);
            }
        }

        if (upgradeMenuCanvas != null)
        {
            // Окно улучшений появляется на дистанции 1.5 м перед игроком на уровне глаз
            PlaceCanvasInFrontOfPlayer(upgradeMenuCanvas.transform, 1.5f, 0.0f);
            upgradeMenuCanvas.gameObject.SetActive(true);
        }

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
        while (third == first || third == second)
        {
            third = (third + 1) % total;
        }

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
            if (upgradeMenuCanvas != null)
            {
                upgradeMenuCanvas.gameObject.SetActive(false);
            }
            Time.timeScale = 1f;
        }

        RefreshWristAndScoreUI();
    }

    private void ApplyUpgrade(UpgradeId upgrade)
    {
        ResolveReferences();

        switch (upgrade)
        {
            case UpgradeId.FireballDamage:
                if (gestureCaster != null) gestureCaster.fireballDamageMultiplier *= 1.25f;
                break;

            case UpgradeId.FireballRadius:
                if (gestureCaster != null) gestureCaster.fireballExplosionRadiusMultiplier *= 1.35f;
                break;

            case UpgradeId.DoubleFireball:
                if (gestureCaster != null) gestureCaster.extraFireballCount += 1;
                break;

            case UpgradeId.LightningDamage:
                if (gestureCaster != null) gestureCaster.lightningDamagePerTick *= 1.25f;
                break;

            case UpgradeId.LightningDuration:
                if (gestureCaster != null) gestureCaster.UpgradeLightningDuration(2.0f);
                break;

            case UpgradeId.ChainLightning:
                if (gestureCaster != null) gestureCaster.chainLightningTargets += 2;
                break;

            case UpgradeId.FrostDuration:
                if (gestureCaster != null) gestureCaster.frostFreezeDuration += 2.0f;
                break;

            case UpgradeId.FrostCooldown:
                if (gestureCaster != null) gestureCaster.frostCooldown *= 0.75f;
                break;

            case UpgradeId.MaxHealthAndHeal:
                if (playerHealth != null) playerHealth.UpgradeMaxHealthAndHeal(25f, 50f);
                break;

            case UpgradeId.ShieldDuration:
                if (gestureCaster != null) gestureCaster.shieldDuration += 3.0f;
                break;
        }
    }

    private void RefreshWristAndScoreUI()
    {
        if (playerHealth == null) playerHealth = Object.FindAnyObjectByType<PlayerHealth>();
        if (playerHealth != null)
        {
            float expRatio = ExpToNextLevel > 0 ? (float)CurrentExp / ExpToNextLevel : 0f;
            int bossInterval = enemySpawner != null ? Mathf.Max(1, enemySpawner.killsToSpawnBoss) : 15;
            playerHealth.UpdateProgressionUI(CurrentLevel, expRatio, CurrentKills, bossInterval);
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
    // 4. ЛАЗЕРНЫЙ ЛУЧ ПРАВОЙ РУКИ ДЛЯ МЕНЮ И КАРТОЧЕК (РАБОТАЕТ И ПРИ TIME.TIMESCALE = 0)
    // =========================================================================

    private void EnsurePointerLaser()
    {
        if (pointerLaser != null) return;

        GameObject laserObj = new GameObject("MenuRightHandLaser");
        laserObj.transform.SetParent(transform, false);
        pointerLaser = laserObj.AddComponent<LineRenderer>();
        pointerLaser.useWorldSpace = true;
        pointerLaser.positionCount = 2;
        pointerLaser.startWidth = 0.012f;
        pointerLaser.endWidth = 0.005f;
        pointerLaser.sharedMaterial = ObjectPoolManager.GetAdditiveParticleMaterial();
        pointerLaser.startColor = new Color(1f, 0.85f, 0.25f, 0.95f);
        pointerLaser.endColor = new Color(1f, 0.45f, 0.1f, 0.95f);
        pointerLaser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pointerLaser.receiveShadows = false;
        pointerLaser.enabled = false;
    }

    private void UpdateMenuLaserAndInput()
    {
        bool menuVisible = (upgradeMenuCanvas != null && upgradeMenuCanvas.gameObject.activeInHierarchy) ||
                           (altarMenuCanvas != null && altarMenuCanvas.gameObject.activeInHierarchy);

        if (!menuVisible)
        {
            if (pointerLaser != null && pointerLaser.enabled) pointerLaser.enabled = false;
            wasRightTriggerHeldLastFrame = IsRightTriggerCurrentlyPressed();
            return;
        }

        // Горячие клавиши для быстрого тестирования с клавиатуры в Editor
        if (Keyboard.current != null)
        {
            if (isSelectingUpgrade)
            {
                if (Keyboard.current.digit1Key.wasPressedThisFrame) { SelectUpgradeCard(0); return; }
                if (Keyboard.current.digit2Key.wasPressedThisFrame) { SelectUpgradeCard(1); return; }
                if (Keyboard.current.digit3Key.wasPressedThisFrame) { SelectUpgradeCard(2); return; }
            }
            else if (!isRunActive)
            {
                if (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame)
                {
                    StartNewGameRun();
                    return;
                }
                if (Keyboard.current.digit1Key.wasPressedThisFrame) SelectDifficulty(0);
                if (Keyboard.current.digit2Key.wasPressedThisFrame) SelectDifficulty(1);
                if (Keyboard.current.digit3Key.wasPressedThisFrame) SelectDifficulty(2);
            }
        }

        Ray pointerRay = GetRightHandPointerRay();
        if (pointerLaser != null)
        {
            pointerLaser.enabled = true;
            pointerLaser.SetPosition(0, pointerRay.origin);
            pointerLaser.SetPosition(1, pointerRay.origin + pointerRay.direction * 2.5f);
        }

        bool triggerNow = IsRightTriggerCurrentlyPressed();
        bool triggerJustPressed = triggerNow && !wasRightTriggerHeldLastFrame;
        wasRightTriggerHeldLastFrame = triggerNow;

        if (isSelectingUpgrade)
        {
            int hoveredCard = -1;
            for (int i = 0; i < 3; i++)
            {
                if (IsRayHittingRectTransform(pointerRay, upgradeCardRects[i], out Vector3 hitPt))
                {
                    hoveredCard = i;
                    if (pointerLaser != null) pointerLaser.SetPosition(1, hitPt);
                    break;
                }
            }

            for (int i = 0; i < 3; i++)
            {
                if (upgradeCardRects[i] != null)
                {
                    upgradeCardRects[i].localScale = (i == hoveredCard) ? new Vector3(1.07f, 1.07f, 1f) : Vector3.one;
                }
            }

            if (triggerJustPressed && hoveredCard >= 0)
            {
                SelectUpgradeCard(hoveredCard);
            }
        }
        else if (altarMenuCanvas != null && altarMenuCanvas.gameObject.activeInHierarchy)
        {
            if (startPanelRoot != null && startPanelRoot.activeSelf && startMenuButtonRects != null)
            {
                int hoveredBtn = -1;
                for (int i = 0; i < startMenuButtonRects.Length; i++)
                {
                    if (IsRayHittingRectTransform(pointerRay, startMenuButtonRects[i], out Vector3 hitPt))
                    {
                        hoveredBtn = i;
                        if (pointerLaser != null) pointerLaser.SetPosition(1, hitPt);
                        break;
                    }
                }

                for (int i = 0; i < startMenuButtonRects.Length; i++)
                {
                    if (startMenuButtonRects[i] != null)
                    {
                        startMenuButtonRects[i].localScale = (i == hoveredBtn) ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;
                    }
                }

                if (triggerJustPressed && hoveredBtn >= 0)
                {
                    if (hoveredBtn < 3) SelectDifficulty(hoveredBtn);
                    else if (hoveredBtn == 3) StartNewGameRun();
                }
            }
            else if (gameOverPanelRoot != null && gameOverPanelRoot.activeSelf && retryButtonRect != null)
            {
                bool hovered = IsRayHittingRectTransform(pointerRay, retryButtonRect, out Vector3 hitPt);
                if (hovered && pointerLaser != null) pointerLaser.SetPosition(1, hitPt);
                retryButtonRect.localScale = hovered ? new Vector3(1.07f, 1.07f, 1f) : Vector3.one;

                if (triggerJustPressed && hovered)
                {
                    StartNewGameRun();
                }
            }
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
        {
            return false;
        }

        hitWorldPoint = ray.GetPoint(enterDist);
        Vector3 localPt = rect.InverseTransformPoint(hitWorldPoint);
        return rect.rect.Contains(new Vector2(localPt.x, localPt.y));
    }

    // =========================================================================
    // 5. ГЕНЕРАЦИЯ WORLD SPACE UI АЛТАРЯ И ОКНА КАРТОЧЕК УЛУЧШЕНИЙ
    // =========================================================================

    private void EnsureAltarMenuUI()
    {
        if (altarMenuCanvas != null) return;

        GameObject canvasObj = new GameObject("AltarMenuCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(VRBase.VRCanvas));
        altarMenuCanvas = canvasObj.GetComponent<Canvas>();
        altarMenuCanvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRect = canvasObj.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(680f, 460f);
        canvasRect.localScale = new Vector3(0.0022f, 0.0022f, 0.0022f);

        // Фон свитка/алтаря
        GameObject bgObj = CreateUIImage("AltarBackground", canvasRect, Vector2.zero, new Vector2(680f, 460f), new Color(0.08f, 0.09f, 0.14f, 0.94f));

        // --- Панель СТАРТА ---
        startPanelRoot = new GameObject("StartMenuPanel", typeof(RectTransform));
        RectTransform startRect = startPanelRoot.GetComponent<RectTransform>();
        startRect.SetParent(bgObj.transform, false);
        startRect.sizeDelta = new Vector2(680f, 460f);

        altarTitleText = CreateUIText("TitleText", startRect, new Vector2(0f, 165f), new Vector2(620f, 55f),
            "⚔️ MAGIC VR: АЛТАРЬ МАГА ⚔️", 30, FontStyle.Bold, new Color(1f, 0.85f, 0.35f, 1f));

        altarBestRecordText = CreateUIText("BestRecordText", startRect, new Vector2(0f, 110f), new Vector2(600f, 40f),
            $"🏆 ЛУЧШИЙ РЕКОРД УБИЙСТВ: {BestKills}", 22, FontStyle.Bold, new Color(0.45f, 0.95f, 1f, 1f));

        CreateUIText("DifficultyLabel", startRect, new Vector2(0f, 58f), new Vector2(500f, 32f),
            "Выберите сложность (влияет на HP и скорость орков):", 18, FontStyle.Normal, new Color(0.85f, 0.88f, 0.95f, 1f));

        startMenuButtonRects = new RectTransform[4];
        string[] diffNames = { "ЛЁГКАЯ\n(HP 75%)", "НОРМАЛЬНАЯ\n(HP 100%)", "ХАРДКОР\n(HP 150%)" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            float xPos = (i - 1) * 205f;
            Button btn = CreateUIButton($"DiffBtn_{i}", startRect, new Vector2(xPos, -5f), new Vector2(188f, 74f),
                diffNames[i], 18, new Color(0.18f, 0.20f, 0.26f, 0.95f), () => SelectDifficulty(idx));
            difficultyButtonImages[i] = btn.GetComponent<Image>();
            startMenuButtonRects[i] = btn.GetComponent<RectTransform>();
        }

        Button startBtn = CreateUIButton("StartGameButton", startRect, new Vector2(0f, -125f), new Vector2(360f, 82f),
            "▶ НАЧАТЬ ИГРУ", 26, new Color(0.18f, 0.78f, 0.35f, 1f), StartNewGameRun);
        startMenuButtonRects[3] = startBtn.GetComponent<RectTransform>();

        CreateUIText("HintText", startRect, new Vector2(0f, -195f), new Vector2(640f, 30f),
            "Наведите луч правой руки и нажмите Trigger (на ПК — Пробел)", 15, FontStyle.Italic, new Color(0.7f, 0.75f, 0.82f, 0.9f));

        // --- Панель ПОРАЖЕНИЯ ---
        gameOverPanelRoot = new GameObject("GameOverPanel", typeof(RectTransform));
        RectTransform overRect = gameOverPanelRoot.GetComponent<RectTransform>();
        overRect.SetParent(bgObj.transform, false);
        overRect.sizeDelta = new Vector2(680f, 460f);

        CreateUIText("GameOverTitle", overRect, new Vector2(0f, 155f), new Vector2(600f, 55f),
            "💀 ВЫ ПАЛИ В БОЮ 💀", 32, FontStyle.Bold, new Color(1f, 0.28f, 0.28f, 1f));

        gameOverStatsText = CreateUIText("GameOverStats", overRect, new Vector2(0f, 25f), new Vector2(600f, 150f),
            "", 22, FontStyle.Bold, Color.white);

        Button retryBtn = CreateUIButton("PlayAgainButton", overRect, new Vector2(0f, -125f), new Vector2(360f, 82f),
            "🔄 ИГРАТЬ СНОВА", 26, new Color(0.22f, 0.65f, 0.95f, 1f), StartNewGameRun);
        retryButtonRect = retryBtn.GetComponent<RectTransform>();

        gameOverPanelRoot.SetActive(false);
    }

    private void EnsureUpgradeSelectionUI()
    {
        if (upgradeMenuCanvas != null) return;

        GameObject canvasObj = new GameObject("UpgradeSelectionCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(VRBase.VRCanvas));
        upgradeMenuCanvas = canvasObj.GetComponent<Canvas>();
        upgradeMenuCanvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRect = canvasObj.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(820f, 440f);
        canvasRect.localScale = new Vector3(0.0020f, 0.0020f, 0.0020f);

        GameObject panelBg = CreateUIImage("UpgradeWindowBg", canvasRect, Vector2.zero, new Vector2(820f, 440f), new Color(0.06f, 0.08f, 0.14f, 0.95f));
        RectTransform bgRect = panelBg.GetComponent<RectTransform>();

        upgradeHeaderText = CreateUIText("UpgradeHeader", bgRect, new Vector2(0f, 168f), new Vector2(780f, 50f),
            "✨ НОВЫЙ УРОВЕНЬ! ВЫБЕРИТЕ УЛУЧШЕНИЕ ✨", 26, FontStyle.Bold, new Color(1f, 0.88f, 0.32f, 1f));

        for (int i = 0; i < 3; i++)
        {
            int cardIdx = i;
            float xPos = (i - 1) * 255f;

            Button cardBtn = CreateUIButton($"UpgradeCard_{i}", bgRect, new Vector2(xPos, -5f), new Vector2(236f, 250f),
                "", 18, new Color(0.14f, 0.18f, 0.26f, 0.98f), () => SelectUpgradeCard(cardIdx));

            RectTransform cardRect = cardBtn.GetComponent<RectTransform>();
            upgradeCardRects[i] = cardRect;
            upgradeCardBgImages[i] = cardBtn.GetComponent<Image>();

            upgradeCardTitleTexts[i] = CreateUIText($"CardTitle_{i}", cardRect, new Vector2(0f, 65f), new Vector2(216f, 65f),
                "УЛУЧШЕНИЕ", 20, FontStyle.Bold, new Color(1f, 0.92f, 0.45f, 1f));

            upgradeCardDescTexts[i] = CreateUIText($"CardDesc_{i}", cardRect, new Vector2(0f, -25f), new Vector2(216f, 100f),
                "Описание эффекта", 17, FontStyle.Normal, new Color(0.9f, 0.95f, 1f, 1f));

            CreateUIText($"CardPrompt_{i}", cardRect, new Vector2(0f, -98f), new Vector2(200f, 28f),
                $"[Нажмите Trigger / {i + 1}]", 14, FontStyle.Italic, new Color(0.55f, 0.88f, 1f, 0.9f));
        }

        CreateUIText("UpgradeFooterHint", bgRect, new Vector2(0f, -178f), new Vector2(760f, 32f),
            "Игра на паузе • Наведите луч правой руки на карточку и нажмите курок (Trigger)", 16, FontStyle.Italic, new Color(0.75f, 0.82f, 0.92f, 0.9f));

        upgradeMenuCanvas.gameObject.SetActive(false);
    }

    private GameObject CreateUIImage(string objName, RectTransform parent, Vector2 anchoredPos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        img.sprite = PlayerHealth.GetSolidSprite();
        img.color = color;
        return go;
    }

    private Text CreateUIText(string objName, RectTransform parent, Vector2 anchoredPos, Vector2 size, string content, int fontSize, FontStyle style, Color color)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;

        Text txt = go.GetComponent<Text>();
        txt.font = GetDefaultFont();
        txt.text = content;
        txt.fontSize = fontSize;
        txt.fontStyle = style;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = color;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;
        return txt;
    }

    private Button CreateUIButton(string objName, RectTransform parent, Vector2 anchoredPos, Vector2 size, string label, int fontSize, Color bgColor, UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = CreateUIImage(objName, parent, anchoredPos, size, bgColor);
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = go.GetComponent<Image>();
        if (onClick != null)
        {
            btn.onClick.AddListener(onClick);
        }

        if (!string.IsNullOrEmpty(label))
        {
            CreateUIText("Label", go.GetComponent<RectTransform>(), Vector2.zero, size - new Vector2(12f, 8f),
                label, fontSize, FontStyle.Bold, Color.white);
        }

        return btn;
    }
}
