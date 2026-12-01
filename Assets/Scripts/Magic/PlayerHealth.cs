using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class PlayerHealth : MonoBehaviour
{
    [Header("Health Settings")]
    public float maxHealth = 100f;
    private float baseStartingMaxHealth = 100f;
    private float currentHealth;

    [Header("Player Wrist UI (Left Wrist)")]
    public Image playerHealthFill;
    public Color fullHealthColor = new Color(0.15f, 0.9f, 0.25f, 1f);
    public Color lowHealthColor = new Color(0.95f, 0.15f, 0.15f, 1f);

    [Header("Ability, EXP, Kill Streak & Back-Threat Indicators (Left Wrist)")]
    public Image lightningChargeFill;
    public Image frostCooldownFill;
    public Image expBarFill;
    public Text wristStatsText;
    public Text dangerBehindText;
    public Renderer leftHandOrbRenderer;

    [Header("VR Back-Threat Indicator Settings")]
    [Tooltip("Distance threshold for rear threat detection (2.5m)")]
    public float backThreatDistance = 2.5f;
    [Tooltip("Minimum angle from Main Camera forward to count as behind (110 degrees)")]
    public float backThreatAngleThreshold = 110f;
    [Tooltip("Warning growl played behind player when an orc approaches from behind")]
    public AudioClip backThreatGrowlClip;

    [Header("Player & Environment Audio (AudioClips)")]
    [Tooltip("Player hurt sound")]
    public AudioClip playerHurtClip;
    [Range(0f, 1f)] public float hurtVolume = 0.9f;

    [Tooltip("Sound when an orc hits the active magic shield")]
    public AudioClip shieldBlockClip;
    [Range(0f, 1f)] public float shieldBlockVolume = 0.95f;

    [Tooltip("Sound when player is healed by a Health Rune or upgrade")]
    public AudioClip playerHealClip;
    [Range(0f, 1f)] public float healVolume = 0.9f;

    [Tooltip("Looping forest/wind ambient sound")]
    public AudioClip forestAmbientClip;
    [Range(0f, 1f)] public float ambientVolume = 0.35f;

    private AudioSource ambientAudioSource;
    private MaterialPropertyBlock orbPropertyBlock;
    private float backThreatAlertCooldown = 0f;

    // Poison DoT state (from Dragon the Terror Bringer)
    private float poisonRemainingTime = 0f;
    private float poisonDps = 0f;
    private float poisonTickTimer = 0f;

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

    private void Update()
    {
        UpdateBackThreatIndicator();
        UpdatePoisonDoT();
    }

    public void ApplyPoison(float dps, float duration)
    {
        if (!GameProgressionManager.IsGameActive || currentHealth <= 0f) return;
        poisonDps = Mathf.Max(poisonDps, dps);
        poisonRemainingTime = Mathf.Max(poisonRemainingTime, duration);
    }

    private void UpdatePoisonDoT()
    {
        if (poisonRemainingTime <= 0f) return;
        if (!GameProgressionManager.IsGameActive || GameProgressionManager.IsUpgradeMenuOpen || currentHealth <= 0f) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        poisonRemainingTime -= dt;
        poisonTickTimer -= dt;
        if (poisonTickTimer <= 0f)
        {
            poisonTickTimer = 0.5f;
            float tickDmg = poisonDps * 0.5f;
            currentHealth = Mathf.Clamp(currentHealth - tickDmg, 0f, maxHealth);
            UpdateHealthUI();

            if (currentHealth <= 0f)
            {
                poisonRemainingTime = 0f;
                if (GameProgressionManager.Instance != null)
                    GameProgressionManager.Instance.TriggerGameOver();
                else
                    RestartGame();
            }
        }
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
        ambientAudioSource.spatialBlend = 0f;
        ambientAudioSource.volume = ambientVolume;
        if (!ambientAudioSource.isPlaying)
        {
            ambientAudioSource.Play();
        }
    }

    /// <summary>
    /// VR Back-Threat Indicator: pulses "DANGER BEHIND!" on the wrist HUD, plays a 3D growl behind the player,
    /// and triggers a short haptic pulse when any orc is within 2.5m and >110° from Main Camera forward.
    /// </summary>
    private void UpdateBackThreatIndicator()
    {
        if (backThreatAlertCooldown > 0f)
        {
            backThreatAlertCooldown -= Time.deltaTime;
        }

        if (!GameProgressionManager.IsGameActive || GameProgressionManager.IsUpgradeMenuOpen || currentHealth <= 0f)
        {
            if (dangerBehindText != null && dangerBehindText.gameObject.activeSelf)
            {
                dangerBehindText.gameObject.SetActive(false);
            }
            return;
        }

        Transform head = Camera.main != null ? Camera.main.transform : transform;
        Vector3 headPos = head.position;
        Vector3 headForwardFlat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (headForwardFlat.sqrMagnitude < 0.001f) headForwardFlat = Vector3.forward;
        else headForwardFlat.Normalize();

        float maxDistSqr = backThreatDistance * backThreatDistance;
        bool threatBehind = false;
        Vector3 threatWorldPos = Vector3.zero;
        AudioClip fallbackOrcGrowl = null;

        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth enemy = enemies[i];
            if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;

            Vector3 toOrcFlat = enemy.transform.position - headPos;
            toOrcFlat.y = 0f;
            float distSqr = toOrcFlat.sqrMagnitude;
            if (distSqr <= maxDistSqr && distSqr > 0.001f)
            {
                float angle = Vector3.Angle(headForwardFlat, toOrcFlat.normalized);
                if (angle > backThreatAngleThreshold)
                {
                    threatBehind = true;
                    threatWorldPos = enemy.transform.position;
                    if (backThreatGrowlClip == null)
                    {
                        EnemyAttack atk = enemy.GetComponent<EnemyAttack>();
                        if (atk != null && atk.chaseStepOrGrowlClip != null)
                        {
                            fallbackOrcGrowl = atk.chaseStepOrGrowlClip;
                        }
                    }
                    break;
                }
            }
        }

        if (dangerBehindText != null)
        {
            if (dangerBehindText.gameObject.activeSelf != threatBehind)
            {
                dangerBehindText.gameObject.SetActive(threatBehind);
            }

            if (threatBehind)
            {
                float pulseAlpha = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 8.5f));
                dangerBehindText.color = new Color(1f, 0.16f, 0.16f, pulseAlpha);
            }
        }

        if (threatBehind && backThreatAlertCooldown <= 0f)
        {
            backThreatAlertCooldown = 2.0f;

            AudioClip growl = backThreatGrowlClip != null ? backThreatGrowlClip : fallbackOrcGrowl;
            if (growl != null)
            {
                ObjectPoolManager.Play3DSoundAtPoint(
                    growl,
                    threatWorldPos + Vector3.up * 1.2f,
                    0.95f,
                    Random.Range(0.85f, 0.98f),
                    1.2f,
                    18f
                );
            }

            VRHaptics.SendBothHandsPulse(0.55f, 0.12f);
        }
    }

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
        backThreatAlertCooldown = 0f;
        poisonRemainingTime = 0f;
        poisonTickTimer = 0f;
        if (dangerBehindText != null) dangerBehindText.gameObject.SetActive(false);
        UpdateHealthUI();
    }

    /// <summary>
    /// Updates EXP bar, Level, Kill Counter, and Kill Streak Multiplier on the left wrist HUD (in English).
    /// </summary>
    public void UpdateProgressionUI(int level, float expFillRatio01, int kills, int bossSpawnInterval, int killStreak = 0, float streakMultiplier = 1f)
    {
        if (expBarFill != null)
        {
            expBarFill.fillAmount = Mathf.Clamp01(expFillRatio01);
        }

        if (wristStatsText != null)
        {
            if (killStreak >= 2)
            {
                wristStatsText.text = $"LVL {level} | Kills: {kills} | Streak x{killStreak} ({streakMultiplier:0.##}x EXP)";
            }
            else
            {
                int intoCycle = bossSpawnInterval > 0 ? (kills % bossSpawnInterval) : 0;
                wristStatsText.text = $"LVL {level} | Kills: {kills} | Boss: {intoCycle}/{bossSpawnInterval}";
            }
        }
    }

    public void UpdateAbilityCooldownUI(float lightningFillRatio, bool isLightningOnCooldown, bool isCastingLightning, float frostFillRatio, bool isFrostReady)
    {
        if (lightningChargeFill != null)
        {
            lightningChargeFill.fillAmount = Mathf.Clamp01(lightningFillRatio);
            lightningChargeFill.color = isLightningOnCooldown
                ? new Color(0.45f, 0.35f, 0.75f, 0.85f)
                : new Color(0.25f, 0.78f, 1.0f, 1.0f);
        }

        if (frostCooldownFill != null)
        {
            frostCooldownFill.fillAmount = Mathf.Clamp01(frostFillRatio);
            frostCooldownFill.color = isFrostReady
                ? new Color(0.4f, 0.95f, 1.0f, 1.0f)
                : new Color(0.2f, 0.5f, 0.65f, 0.75f);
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
                orbColor = new Color(0.18f, 0.18f, 0.25f, 1f);
            }
            else if (isFrostReady)
            {
                orbColor = new Color(0.25f, 0.82f, 1.0f, 1f);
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

    public void NotifyShieldBlockedAttack(Vector3 impactWorldPoint)
    {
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

        VRHaptics.PulsePlayerDamaged();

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
                else wristStatsText = CreateWristText(canvasRect, "WristStatsText", new Vector2(0f, 22f), new Vector2(260f, 24f), "LVL 1 | Kills: 0 | Boss: 0/15", 14, new Color(1f, 0.95f, 0.7f, 1f));
            }
            if (dangerBehindText == null)
            {
                Transform dTr = canvasTr.Find("DangerBehindText");
                if (dTr != null) dangerBehindText = dTr.GetComponent<Text>();
                else dangerBehindText = CreateWristText(canvasRect, "DangerBehindText", new Vector2(0f, 42f), new Vector2(260f, 24f), "⚠ DANGER BEHIND! ⚠", 16, new Color(1f, 0.16f, 0.16f, 1f));
                if (dangerBehindText != null) dangerBehindText.gameObject.SetActive(false);
            }
        }
    }

    private Text CreateWristText(RectTransform parentCanvas, string objName, Vector2 anchoredOffset, Vector2 size, string defaultContent, int fontSize, Color textColor)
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
        txt.fontSize = fontSize;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.color = textColor;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;
        txt.text = defaultContent;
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
        canvasObj.layer = 2;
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
