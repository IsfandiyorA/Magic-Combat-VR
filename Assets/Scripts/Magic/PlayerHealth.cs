using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class PlayerHealth : MonoBehaviour
{
    [Header("Параметры Здоровья")]
    public float maxHealth = 100f;
    private float baseStartingMaxHealth = 100f;
    private float currentHealth;

    [Header("UI Игрока (На левом запястье)")]
    public Image playerHealthFill; // Ссылка на Image (Fill) полоски здоровья
    public Color fullHealthColor = new Color(0.15f, 0.9f, 0.25f, 1f);
    public Color lowHealthColor = new Color(0.95f, 0.15f, 0.15f, 1f);

    [Header("UI Индикаторы Способностей, Опыта и Счёта (На левом запястье)")]
    public Image lightningChargeFill; // Полоска заряда/КД Молнии
    public Image frostCooldownFill;   // Полоска готовности/КД Заморозки
    public Image expBarFill;          // Полоска опыта (EXP)
    public Text wristStatsText;       // Счётчик уровня и убийств (Score Bar)
    public Renderer leftHandOrbRenderer; // Кристалл/сфера на левой руке (светится по готовности)

    [Header("Звуки Игрока и Окружения (AudioClips)")]
    [Tooltip("Звук получения урона игроком")]
    public AudioClip playerHurtClip;
    [Range(0f, 1f)] public float hurtVolume = 0.9f;

    [Tooltip("Звук удара орка по магическому щиту (когда щит блокирует урон)")]
    public AudioClip shieldBlockClip;
    [Range(0f, 1f)] public float shieldBlockVolume = 0.95f;

    [Tooltip("Звук исцеления игрока руной или улучшением")]
    public AudioClip playerHealClip;
    [Range(0f, 1f)] public float healVolume = 0.9f;

    [Tooltip("Фоновый эмбиент леса/ветра на сцене (зацикленный)")]
    public AudioClip forestAmbientClip;
    [Range(0f, 1f)] public float ambientVolume = 0.35f;

    private AudioSource ambientAudioSource;
    private MaterialPropertyBlock orbPropertyBlock;
    private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorPropId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorPropId = Shader.PropertyToID("_EmissionColor");

    private static Sprite cachedSolidSprite;

    public static Sprite GetSolidSprite()
    {
        if (cachedSolidSprite == null)
        {
            Texture2D tex = Texture2D.whiteTexture;
            cachedSolidSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        }
        return cachedSolidSprite;
    }

    private void Awake()
    {
        baseStartingMaxHealth = maxHealth;
        orbPropertyBlock = new MaterialPropertyBlock();
        EnsureWristHealthAndAbilityUI();
        SetupAmbientAudio();
        EnsureProgressionManagerExists();
    }

    private void Start()
    {
        currentHealth = maxHealth;
        UpdateHealthUI();
    }

    private void EnsureProgressionManagerExists()
    {
        if (GameProgressionManager.Instance == null && Object.FindAnyObjectByType<GameProgressionManager>() == null)
        {
            GameObject mgrObj = new GameObject("GameProgressionManager");
            GameProgressionManager mgr = mgrObj.AddComponent<GameProgressionManager>();
            mgr.playerHealth = this;
        }
    }

    public void SetupAmbientAudio()
    {
        if (forestAmbientClip == null) return;

        if (ambientAudioSource == null)
        {
            ambientAudioSource = GetComponent<AudioSource>();
            if (ambientAudioSource == null)
            {
                ambientAudioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        ambientAudioSource.clip = forestAmbientClip;
        ambientAudioSource.loop = true;
        ambientAudioSource.playOnAwake = true;
        ambientAudioSource.spatialBlend = 0f; // Общий обволакивающий эмбиент леса/ветра
        ambientAudioSource.volume = ambientVolume;
        if (!ambientAudioSource.isPlaying)
        {
            ambientAudioSource.Play();
        }
    }

    /// <summary>
    /// Восстанавливает здоровье игрока при подборе Руны лечения (+30 HP) со звуком и эффектом.
    /// </summary>
    public void Heal(float healAmount)
    {
        if (healAmount <= 0f || currentHealth <= 0f) return;

        currentHealth = Mathf.Clamp(currentHealth + healAmount, 0f, maxHealth);
        UpdateHealthUI();

        if (playerHealClip != null)
        {
            Vector3 headPos = Camera.main != null ? Camera.main.transform.position : transform.position;
            ObjectPoolManager.Play3DSoundAtPoint(playerHealClip, headPos, healVolume, Random.Range(0.96f, 1.05f), 1.0f, 15f);
        }
    }

    /// <summary>
    /// Улучшение «Жизненная сила»: повышает максимальное HP (+25) и мгновенно лечит игрока.
    /// </summary>
    public void UpgradeMaxHealthAndHeal(float bonusMaxHealth, float instantHealAmount)
    {
        maxHealth += bonusMaxHealth;
        currentHealth = Mathf.Clamp(currentHealth + instantHealAmount, 0f, maxHealth);
        UpdateHealthUI();

        Vector3 headPos = Camera.main != null ? Camera.main.transform.position : transform.position;
        ObjectPoolManager.SpawnHealEffect(headPos - Vector3.up * 0.4f);
    }

    public void ResetPlayerForNewRun()
    {
        maxHealth = baseStartingMaxHealth;
        currentHealth = maxHealth;
        UpdateHealthUI();
    }

    /// <summary>
    /// Обновляет полоску опыта (EXP), уровень и счётчик убийств (Score Bar) на левом запястье.
    /// </summary>
    public void UpdateProgressionUI(int level, float expFillRatio01, int kills, int bossSpawnInterval)
    {
        if (expBarFill != null)
        {
            expBarFill.fillAmount = Mathf.Clamp01(expFillRatio01);
        }

        if (wristStatsText != null)
        {
            int intoCycle = bossSpawnInterval > 0 ? (kills % bossSpawnInterval) : 0;
            wristStatsText.text = $"LVL {level} | УБИТО: {kills} | БОСС: {intoCycle}/{bossSpawnInterval}";
        }
    }

    /// <summary>
    /// Обновляет полоски заряда/перезарядки Молнии и Заморозки на левом запястье и свечение сферы на левой руке.
    /// </summary>
    public void UpdateAbilityCooldownUI(float lightningFillRatio, bool isLightningOnCooldown, bool isCastingLightning, float frostFillRatio, bool isFrostReady)
    {
        if (lightningChargeFill != null)
        {
            lightningChargeFill.fillAmount = Mathf.Clamp01(lightningFillRatio);
            lightningChargeFill.color = isLightningOnCooldown
                ? new Color(0.45f, 0.35f, 0.75f, 0.85f) // Перезарядка (фиолетовый)
                : new Color(0.25f, 0.78f, 1.0f, 1.0f);  // Активный заряд молнии (ярко-голубой)
        }

        if (frostCooldownFill != null)
        {
            frostCooldownFill.fillAmount = Mathf.Clamp01(frostFillRatio);
            frostCooldownFill.color = isFrostReady
                ? new Color(0.4f, 0.95f, 1.0f, 1.0f)    // Заморозка готова (ледяной бирюзовый)
                : new Color(0.2f, 0.5f, 0.65f, 0.75f);  // Перезарядка заморозки
        }

        if (leftHandOrbRenderer != null)
        {
            Color orbColor;
            if (isCastingLightning)
            {
                orbColor = new Color(0.65f, 0.92f, 1.0f, 1f);
            }
            else if (isLightningOnCooldown)
            {
                orbColor = new Color(0.18f, 0.18f, 0.25f, 1f); // Гаснет на время КД
            }
            else if (isFrostReady)
            {
                orbColor = new Color(0.25f, 0.82f, 1.0f, 1f); // Светится при готовности
            }
            else
            {
                orbColor = new Color(0.2f, 0.55f, 0.85f, 1f);
            }

            orbPropertyBlock.Clear();
            orbPropertyBlock.SetColor(BaseColorPropId, orbColor);
            orbPropertyBlock.SetColor(ColorPropId, orbColor);
            orbPropertyBlock.SetColor(EmissionColorPropId, orbColor * (isCastingLightning ? 2.5f : 1.2f));
            leftHandOrbRenderer.SetPropertyBlock(orbPropertyBlock);
        }
    }

    /// <summary>
    /// Вызывается при ударе орка по активному куполу щита (визуальная вспышка + 3D-звук блока + мощная вибрация обеих рук).
    /// </summary>
    public void NotifyShieldBlockedAttack(Vector3 impactWorldPoint)
    {
        // Мощная тактильная отдача обеих рук при блокировании удара щитом
        VRHaptics.PulseShieldBlock();

        if (ShieldFollow.ActiveShield != null)
        {
            ShieldFollow.ActiveShield.TriggerBlockFeedback(impactWorldPoint, shieldBlockClip);
        }
        else if (shieldBlockClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(
                shieldBlockClip,
                impactWorldPoint,
                shieldBlockVolume,
                Random.Range(0.93f, 1.07f),
                minDistance: 1.5f,
                maxDistance: 25f
            );
        }
    }

    public void TakeDamage(float damage)
    {
        if (!GameProgressionManager.IsGameActive) return;

        // Кэшированная проверка активного купола щита (без GameObject.FindWithTag)
        if (ShieldFollow.IsShieldActive)
        {
            Vector3 blockPoint = ShieldFollow.ActiveShield != null
                ? ShieldFollow.ActiveShield.transform.position + Vector3.up * 1.0f
                : transform.position;
            NotifyShieldBlockedAttack(blockPoint);
            return;
        }

        currentHealth = Mathf.Clamp(currentHealth - damage, 0f, maxHealth);
        UpdateHealthUI();

        // Мощная тактильная вибрация обеих рук при получении прямого урона
        VRHaptics.PulsePlayerDamaged();

        // 3D-звук получения урона игроком
        if (playerHurtClip != null)
        {
            Vector3 headPos = Camera.main != null ? Camera.main.transform.position : transform.position;
            ObjectPoolManager.Play3DSoundAtPoint(
                playerHurtClip,
                headPos,
                hurtVolume,
                Random.Range(0.95f, 1.05f),
                minDistance: 1f,
                maxDistance: 15f
            );
        }

        if (currentHealth <= 0f)
        {
            if (GameProgressionManager.Instance != null)
            {
                GameProgressionManager.Instance.TriggerGameOver();
            }
            else
            {
                RestartGame();
            }
        }
    }

    private void EnsureWristHealthAndAbilityUI()
    {
        Transform leftHand = transform.Find("Left Hand");
        if (leftHand != null && leftHandOrbRenderer == null)
        {
            Transform sphereTr = leftHand.Find("Sphere");
            if (sphereTr != null)
            {
                leftHandOrbRenderer = sphereTr.GetComponent<Renderer>();
            }
        }

        Transform canvasTr = leftHand != null ? leftHand.Find("HP player") : null;
        if (playerHealthFill == null && canvasTr != null)
        {
            Transform fillTr = canvasTr.Find("Background/Fill");
            if (fillTr != null)
            {
                playerHealthFill = fillTr.GetComponent<Image>();
            }
        }

        if (playerHealthFill == null && leftHand != null)
        {
            playerHealthFill = CreateWristCanvas(leftHand, out canvasTr);
        }

        if (playerHealthFill != null)
        {
            ConfigureFilledBarImage(playerHealthFill);
        }

        // Создаем компактные полоски индикации Молнии, Заморозки, Опыта (EXP) и Счёта убийств на левом запястье
        if (canvasTr != null)
        {
            RectTransform canvasRect = canvasTr.GetComponent<RectTransform>();
            if (lightningChargeFill == null)
            {
                Transform lTr = canvasTr.Find("LightningBar/Fill");
                if (lTr != null) lightningChargeFill = lTr.GetComponent<Image>();
                else lightningChargeFill = CreateSubBarOnWrist(canvasRect, "LightningBar", new Vector2(0f, -18f), new Vector2(200f, 10f), new Color(0.25f, 0.78f, 1f, 1f));
            }
            if (frostCooldownFill == null)
            {
                Transform fTr = canvasTr.Find("FrostBar/Fill");
                if (fTr != null) frostCooldownFill = fTr.GetComponent<Image>();
                else frostCooldownFill = CreateSubBarOnWrist(canvasRect, "FrostBar", new Vector2(0f, -31f), new Vector2(200f, 10f), new Color(0.4f, 0.95f, 1f, 1f));
            }
            if (expBarFill == null)
            {
                Transform eTr = canvasTr.Find("ExpBar/Fill");
                if (eTr != null) expBarFill = eTr.GetComponent<Image>();
                else expBarFill = CreateSubBarOnWrist(canvasRect, "ExpBar", new Vector2(0f, -44f), new Vector2(200f, 10f), new Color(1f, 0.82f, 0.2f, 1f));
                if (expBarFill != null) expBarFill.fillAmount = 0f;
            }
            if (wristStatsText == null)
            {
                Transform sTr = canvasTr.Find("WristStatsText");
                if (sTr != null) wristStatsText = sTr.GetComponent<Text>();
                else wristStatsText = CreateWristText(canvasRect, "WristStatsText", new Vector2(0f, 22f), new Vector2(260f, 24f));
            }
        }
    }

    private Text CreateWristText(RectTransform parentCanvas, string objName, Vector2 anchoredOffset, Vector2 size)
    {
        GameObject textObj = new GameObject(objName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObj.layer = 2;
        RectTransform rect = textObj.GetComponent<RectTransform>();
        rect.SetParent(parentCanvas, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = anchoredOffset;
        rect.sizeDelta = size;

        Text txt = textObj.GetComponent<Text>();
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        txt.font = f;
        txt.fontSize = 14;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = new Color(1f, 0.95f, 0.7f, 1f);
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;
        txt.text = "LVL 1 | УБИТО: 0 | БОСС: 0/15";
        return txt;
    }

    private static void ConfigureFilledBarImage(Image img)
    {
        if (img == null) return;
        if (img.sprite == null)
        {
            img.sprite = GetSolidSprite();
        }
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Horizontal;
        img.fillOrigin = (int)Image.OriginHorizontal.Left;
        img.raycastTarget = false;
    }

    private Image CreateSubBarOnWrist(RectTransform parentCanvas, string barName, Vector2 anchoredOffset, Vector2 size, Color barColor)
    {
        GameObject bgObj = new GameObject(barName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgObj.layer = 2;
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.SetParent(parentCanvas, false);
        bgRect.anchorMin = new Vector2(0.5f, 0.5f);
        bgRect.anchorMax = new Vector2(0.5f, 0.5f);
        bgRect.anchoredPosition = anchoredOffset;
        bgRect.sizeDelta = size;

        Image bgImage = bgObj.GetComponent<Image>();
        bgImage.sprite = GetSolidSprite();
        bgImage.color = new Color(0.12f, 0.14f, 0.18f, 0.88f);
        bgImage.raycastTarget = false;

        GameObject fillObj = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillObj.layer = 2;
        RectTransform fillRect = fillObj.GetComponent<RectTransform>();
        fillRect.SetParent(bgRect, false);
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.sizeDelta = Vector2.zero;

        Image fillImage = fillObj.GetComponent<Image>();
        fillImage.sprite = GetSolidSprite();
        ConfigureFilledBarImage(fillImage);
        fillImage.fillAmount = 1f;
        fillImage.color = barColor;

        return fillImage;
    }

    private Image CreateWristCanvas(Transform leftHand, out Transform canvasTransform)
    {
        GameObject canvasObj = new GameObject("HP player", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObj.layer = 2; // Ignore Raycast
        canvasTransform = canvasObj.transform;

        RectTransform canvasRect = canvasObj.GetComponent<RectTransform>();
        canvasRect.SetParent(leftHand, false);
        canvasRect.localPosition = new Vector3(0f, 0.08f, -0.05f);
        canvasRect.localRotation = Quaternion.identity;
        canvasRect.localScale = new Vector3(0.001f, 0.001f, 0.001f);
        canvasRect.sizeDelta = new Vector2(200f, 25f);

        Canvas canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        GameObject bgObj = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgObj.layer = 2;
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.SetParent(canvasRect, false);
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.sizeDelta = Vector2.zero;
        Image bgImage = bgObj.GetComponent<Image>();
        bgImage.sprite = GetSolidSprite();
        bgImage.color = new Color(0.18f, 0.18f, 0.18f, 0.9f);
        bgImage.raycastTarget = false;

        GameObject fillObj = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillObj.layer = 2;
        RectTransform fillRect = fillObj.GetComponent<RectTransform>();
        fillRect.SetParent(bgRect, false);
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.sizeDelta = Vector2.zero;

        Image fillImage = fillObj.GetComponent<Image>();
        ConfigureFilledBarImage(fillImage);
        fillImage.fillAmount = 1f;
        fillImage.color = fullHealthColor;

        return fillImage;
    }

    private void UpdateHealthUI()
    {
        if (playerHealthFill != null)
        {
            float ratio = maxHealth > 0f ? currentHealth / maxHealth : 0f;
            playerHealthFill.fillAmount = ratio;
            playerHealthFill.color = Color.Lerp(lowHealthColor, fullHealthColor, ratio);
        }
    }

    public void RestartGame()
    {
        ObjectPoolManager.ClearAllPools();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
