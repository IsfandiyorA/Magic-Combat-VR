using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public class EnemyHealth : MonoBehaviour
{
    /// <summary>
    /// Быстрый список всех живых активных орков на сцене (для автонаведения Молнии и Заморозки без аллокаций).
    /// </summary>
    public static readonly List<EnemyHealth> ActiveEnemies = new List<EnemyHealth>(16);

    [Header("Здоровье и Статус Босса")]
    public bool isBoss = false;
    public float maxHealth = 100f;
    private float runtimeMaxHealth = 100f;
    private float currentHealth;
    private bool isDead;

    [Header("Награда (EXP и Руна лечения)")]
    [Tooltip("Количество опыта в одной сфере (для обычного орка — 20 EXP, с Босса падает 5 сфер)")]
    public int expReward = 20;
    [Tooltip("Шанс выпадения Руны лечения (по умолчанию 0.20 = 20%)")]
    [Range(0f, 1f)] public float healthRuneDropChance = 0.20f;

    [Header("UI HP-бар (Над головой)")]
    public Image healthFillImage;       // Ссылка на Image (Fill)
    public GameObject healthBarCanvas;  // Ссылка на World Space Canvas над головой
    public Vector3 healthBarOffset = new Vector3(0f, 2.25f, 0f);
    public Color fullHealthColor = new Color(0.18f, 0.9f, 0.25f, 1f);
    public Color lowHealthColor = new Color(0.95f, 0.15f, 0.15f, 1f);
    public Color bossFullHealthColor = new Color(1.0f, 0.65f, 0.12f, 1f);
    public Color frozenHealthBarColor = new Color(0.35f, 0.88f, 1f, 1f);

    [Header("Визуальный отклик (Hit Flash и Заморозка)")]
    public Color hitFlashColor = new Color(1f, 0.28f, 0.28f, 1f);
    public float hitFlashDuration = 0.15f;
    public Color frozenTintColor = new Color(0.32f, 0.82f, 1.0f, 1f);

    [Header("3D Звуки Орка (Урон, Смерть, Раскалывание льда)")]
    [Tooltip("Звук получения урона орком (с рандомизацией pitch 0.9 - 1.1)")]
    public AudioClip hitDamageClip;
    [Range(0f, 1f)] public float hitVolume = 0.9f;

    [Tooltip("Звук смерти орка (с рандомизацией pitch 0.9 - 1.1)")]
    public AudioClip deathClip;
    [Range(0f, 1f)] public float deathVolume = 1f;

    [Tooltip("Звук звонкого раскалывания льда (Shatter), если замороженный орк погибает")]
    public AudioClip iceShatterClip;
    [Range(0f, 1f)] public float shatterVolume = 1f;

    /// <summary>
    /// Находится ли орк под действием «Заморозки» (получает +50% урона и раскалывается при смерти).
    /// </summary>
    public bool IsFrozen => freezeTimer > 0f;
    public bool IsDead => isDead;
    public float HealthNormalized => runtimeMaxHealth > 0f ? Mathf.Clamp01(currentHealth / runtimeMaxHealth) : 0f;

    [HideInInspector] public bool isShieldedByCrystals = false;
    [HideInInspector] public bool isFlyingEnemy = false;

    public Vector3 GetAimCenter()
    {
        float yOffset = isFlyingEnemy
            ? 1.4f * Mathf.Max(0.8f, transform.localScale.y)
            : 1.15f * Mathf.Max(0.8f, transform.localScale.y);
        return transform.position + Vector3.up * yOffset;
    }

    private static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorPropId = Shader.PropertyToID("_Color");

    private readonly List<Renderer> bodyRenderers = new List<Renderer>(12);
    private MaterialPropertyBlock propertyBlock;
    private float hitFlashTimer;
    private float freezeTimer;
    private bool hasVisualOverride;
    private EnemyAttack enemyAttack;

    private void Awake()
    {
        enemyAttack = GetComponent<EnemyAttack>();
        CacheRenderers();
        EnsureOverheadHealthBarUI();
    }

    private void CacheRenderers()
    {
        if (bodyRenderers.Count > 0) return;

        propertyBlock = new MaterialPropertyBlock();
        Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < allRenderers.Length; i++)
        {
            Renderer r = allRenderers[i];
            if (r == null || r is ParticleSystemRenderer) continue;
            if (r.gameObject.layer == 2 || r.gameObject.layer == 5) continue; // Пропускаем UI
            bodyRenderers.Add(r);
        }
    }

    private void OnEnable()
    {
        if (!ActiveEnemies.Contains(this))
        {
            ActiveEnemies.Add(this);
        }

        isDead = false;
        float diffMul = GameProgressionManager.Instance != null
            ? GameProgressionManager.Instance.DifficultyHealthMultiplier
            : 1.0f;

        runtimeMaxHealth = Mathf.Max(10f, maxHealth * diffMul);
        currentHealth = runtimeMaxHealth;
        isShieldedByCrystals = false;
        hitFlashTimer = 0f;
        freezeTimer = 0f;

        if (enemyAttack == null) enemyAttack = GetComponent<EnemyAttack>();
        if (enemyAttack != null)
        {
            enemyAttack.SetFrozen(false);
        }

        ClearMaterialOverrides();
        EnsureOverheadHealthBarUI();
        ApplyBossHealthBarScaleIfNeeded();
        UpdateHealthUI();
    }

    /// <summary>
    /// Настраивает орка как Босса (500 HP, увеличенный масштаб, крупный HP-бар над головой, повышенный урон).
    /// </summary>
    public void ConfigureAsBoss(float bossBaseHp = 500f, float bossDamage = 35f, float scaleMultiplier = 1.45f)
    {
        isBoss = true;
        maxHealth = bossBaseHp;

        float diffMul = GameProgressionManager.Instance != null
            ? GameProgressionManager.Instance.DifficultyHealthMultiplier
            : 1.0f;

        runtimeMaxHealth = bossBaseHp * diffMul;
        currentHealth = runtimeMaxHealth;

        transform.localScale = Vector3.one * scaleMultiplier;

        if (enemyAttack == null) enemyAttack = GetComponent<EnemyAttack>();
        if (enemyAttack != null)
        {
            enemyAttack.damage = bossDamage;
            enemyAttack.attackRange = 2.8f;
        }

        EnsureOverheadHealthBarUI();
        ApplyBossHealthBarScaleIfNeeded();
        UpdateHealthUI();
    }

    /// <summary>
    /// Configures Dragon health, boss status, EXP reward, and flying Aim Assist height.
    /// </summary>
    public void ConfigureCustomDragonStats(float baseHp, bool isBossFlag, int expVal, bool isFlying)
    {
        isBoss = isBossFlag;
        isFlyingEnemy = isFlying;
        maxHealth = baseHp;
        expReward = expVal;
        isShieldedByCrystals = false;

        float diffMul = GameProgressionManager.Instance != null
            ? GameProgressionManager.Instance.DifficultyHealthMultiplier
            : 1.0f;

        runtimeMaxHealth = Mathf.Max(20f, baseHp * diffMul);
        currentHealth = runtimeMaxHealth;

        EnsureOverheadHealthBarUI();
        ApplyBossHealthBarScaleIfNeeded();
        UpdateHealthUI();
    }

    private void ApplyBossHealthBarScaleIfNeeded()
    {
        if (healthBarCanvas == null) return;
        RectTransform rect = healthBarCanvas.GetComponent<RectTransform>();
        if (rect == null) return;

        if (isBoss)
        {
            rect.localPosition = new Vector3(0f, 2.55f, 0f);
            rect.localScale = new Vector3(0.0075f, 0.0075f, 0.0075f);
            rect.sizeDelta = new Vector2(240f, 32f);
        }
        else
        {
            rect.localPosition = healthBarOffset;
            rect.localScale = new Vector3(0.005f, 0.005f, 0.005f);
            rect.sizeDelta = new Vector2(160f, 22f);
        }
    }

    private void OnDisable()
    {
        ActiveEnemies.Remove(this);
        hitFlashTimer = 0f;
        freezeTimer = 0f;

        if (enemyAttack != null)
        {
            enemyAttack.SetFrozen(false);
        }

        ClearMaterialOverrides();
    }

    private void Update()
    {
        bool stateChanged = false;

        if (hitFlashTimer > 0f)
        {
            hitFlashTimer -= Time.deltaTime;
            if (hitFlashTimer <= 0f)
            {
                hitFlashTimer = 0f;
                stateChanged = true;
            }
        }

        if (freezeTimer > 0f)
        {
            freezeTimer -= Time.deltaTime;
            if (freezeTimer <= 0f)
            {
                freezeTimer = 0f;
                if (enemyAttack == null) enemyAttack = GetComponent<EnemyAttack>();
                if (enemyAttack != null)
                {
                    enemyAttack.SetFrozen(false);
                }
                stateChanged = true;
                UpdateHealthUI();
            }
        }

        if (stateChanged)
        {
            RefreshMaterialVisualState();
        }
    }

    public void ApplyFreeze(float duration, AudioClip fallbackShatterClip = null)
    {
        if (isDead) return;

        if (fallbackShatterClip != null && iceShatterClip == null)
        {
            iceShatterClip = fallbackShatterClip;
        }

        // На Босса заморозка действует немного короче (70% длительности), но комбо работают полностью
        float effectiveDuration = isBoss ? duration * 0.7f : duration;
        freezeTimer = Mathf.Max(freezeTimer, effectiveDuration);

        if (enemyAttack == null) enemyAttack = GetComponent<EnemyAttack>();
        if (enemyAttack != null)
        {
            enemyAttack.SetFrozen(true);
        }

        RefreshMaterialVisualState();
        UpdateHealthUI();
    }

    public void TakeDamage(float amount)
    {
        if (isDead) return;

        // Inferno Overlord Boss is invulnerable while its 3 Shield Crystals are alive
        if (isShieldedByCrystals)
        {
            ObjectPoolManager.SpawnLightFlash(GetAimCenter(), new Color(0.25f, 0.92f, 1f, 1f), 4.5f, 6.0f, 0.22f);
            return;
        }

        // Синергия (Shatter): замороженный орк получает на 50% больше урона от Фаербола и Молнии
        bool wasFrozen = IsFrozen;
        if (wasFrozen)
        {
            amount *= 1.5f;
        }

        currentHealth = Mathf.Clamp(currentHealth - amount, 0f, runtimeMaxHealth);
        UpdateHealthUI();

        if (currentHealth <= 0f)
        {
            Die(wasFrozen);
        }
        else
        {
            hitFlashTimer = hitFlashDuration;
            RefreshMaterialVisualState();

            if (!wasFrozen)
            {
                if (enemyAttack == null) enemyAttack = GetComponent<EnemyAttack>();
                if (enemyAttack != null)
                {
                    enemyAttack.PlayHitReaction();
                }
            }

            if (hitDamageClip != null)
            {
                ObjectPoolManager.Play3DSoundAtPoint(
                    hitDamageClip,
                    transform.position + Vector3.up * 1.2f,
                    hitVolume,
                    Random.Range(0.9f, 1.1f),
                    minDistance: 1.8f,
                    maxDistance: 28f
                );
            }
        }
    }

    private void RefreshMaterialVisualState()
    {
        CacheRenderers();
        if (bodyRenderers.Count == 0) return;

        if (hitFlashTimer > 0f)
        {
            Color flash = IsFrozen ? Color.Lerp(frozenTintColor, Color.white, 0.75f) : hitFlashColor;
            ApplyColorToRenderers(flash);
        }
        else if (IsFrozen)
        {
            ApplyColorToRenderers(frozenTintColor);
        }
        else
        {
            ClearMaterialOverrides();
        }
    }

    private void ApplyColorToRenderers(Color tint)
    {
        propertyBlock.Clear();
        propertyBlock.SetColor(BaseColorPropId, tint);
        propertyBlock.SetColor(ColorPropId, tint);

        for (int i = 0; i < bodyRenderers.Count; i++)
        {
            Renderer r = bodyRenderers[i];
            if (r != null)
            {
                r.SetPropertyBlock(propertyBlock);
            }
        }
        hasVisualOverride = true;
    }

    private void ClearMaterialOverrides()
    {
        if (!hasVisualOverride) return;
        hasVisualOverride = false;

        for (int i = 0; i < bodyRenderers.Count; i++)
        {
            Renderer r = bodyRenderers[i];
            if (r != null)
            {
                r.SetPropertyBlock(null);
            }
        }
    }

    private void EnsureOverheadHealthBarUI()
    {
        if (healthBarCanvas == null)
        {
            Transform existingCanvas = transform.Find("HealthBarCanvas");
            if (existingCanvas != null)
            {
                healthBarCanvas = existingCanvas.gameObject;
            }
        }

        if (healthFillImage == null && healthBarCanvas != null)
        {
            Transform fillTr = healthBarCanvas.transform.Find("Background/Fill");
            if (fillTr != null)
            {
                healthFillImage = fillTr.GetComponent<Image>();
            }
        }

        if (healthBarCanvas == null || healthFillImage == null)
        {
            CreateOverheadCanvas();
        }
        else
        {
            if (healthBarCanvas.GetComponent<BillboardUI>() == null)
            {
                healthBarCanvas.AddComponent<BillboardUI>();
            }

            if (healthFillImage.sprite == null)
            {
                healthFillImage.sprite = PlayerHealth.GetSolidSprite();
            }

            healthFillImage.type = Image.Type.Filled;
            healthFillImage.fillMethod = Image.FillMethod.Horizontal;
            healthFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            healthFillImage.raycastTarget = false;
        }
    }

    private void CreateOverheadCanvas()
    {
        healthBarCanvas = new GameObject("HealthBarCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(BillboardUI));
        healthBarCanvas.layer = 2; // Ignore Raycast

        RectTransform canvasRect = healthBarCanvas.GetComponent<RectTransform>();
        canvasRect.SetParent(transform, false);
        canvasRect.localPosition = healthBarOffset;
        canvasRect.localRotation = Quaternion.identity;
        canvasRect.localScale = new Vector3(0.005f, 0.005f, 0.005f);
        canvasRect.sizeDelta = new Vector2(160f, 22f);

        Canvas canvas = healthBarCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        GameObject bgObj = new GameObject("Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgObj.layer = 2;
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.SetParent(canvasRect, false);
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.sizeDelta = Vector2.zero;

        Image bgImage = bgObj.GetComponent<Image>();
        bgImage.sprite = PlayerHealth.GetSolidSprite();
        bgImage.color = new Color(0.15f, 0.15f, 0.15f, 0.9f);
        bgImage.raycastTarget = false;

        GameObject fillObj = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillObj.layer = 2;
        RectTransform fillRect = fillObj.GetComponent<RectTransform>();
        fillRect.SetParent(bgRect, false);
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.sizeDelta = Vector2.zero;

        healthFillImage = fillObj.GetComponent<Image>();
        healthFillImage.sprite = PlayerHealth.GetSolidSprite();
        healthFillImage.type = Image.Type.Filled;
        healthFillImage.fillMethod = Image.FillMethod.Horizontal;
        healthFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
        healthFillImage.fillAmount = 1f;
        healthFillImage.color = fullHealthColor;
        healthFillImage.raycastTarget = false;
    }

    private void UpdateHealthUI()
    {
        if (healthFillImage != null)
        {
            float ratio = runtimeMaxHealth > 0f ? currentHealth / runtimeMaxHealth : 0f;
            healthFillImage.fillAmount = ratio;
            Color topColor = isBoss ? bossFullHealthColor : fullHealthColor;
            healthFillImage.color = IsFrozen
                ? frozenHealthBarColor
                : Color.Lerp(lowHealthColor, topColor, ratio);
        }
    }

    private void Die(bool shatteredWhileFrozen)
    {
        if (isDead) return;
        isDead = true;

        freezeTimer = 0f;
        hitFlashTimer = 0f;
        ClearMaterialOverrides();

        if (enemyAttack != null)
        {
            enemyAttack.SetFrozen(false);
        }

        Vector3 deathPos = transform.position;

        if (shatteredWhileFrozen)
        {
            ObjectPoolManager.SpawnIceShatterEffect(deathPos);

            AudioClip clip = iceShatterClip != null ? iceShatterClip : deathClip;
            if (clip != null)
            {
                ObjectPoolManager.Play3DSoundAtPoint(
                    clip,
                    deathPos + Vector3.up * 1.1f,
                    shatterVolume,
                    Random.Range(1.08f, 1.22f),
                    minDistance: 2.2f,
                    maxDistance: 32f
                );
            }
        }
        else if (deathClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(
                deathClip,
                deathPos + Vector3.up * 1.1f,
                deathVolume,
                isBoss ? 0.78f : Random.Range(0.9f, 1.1f),
                minDistance: 2f,
                maxDistance: 30f
            );
        }

        // Регистрируем убийство, начисляем очки, спавним сферы опыта (1 или 5 для Босса) и проверяем шанс Руны лечения (20%)
        if (GameProgressionManager.Instance != null)
        {
            GameProgressionManager.Instance.RegisterEnemyKill(deathPos, isBoss, expReward, healthRuneDropChance);
        }

        // Возвращаем орка в пул вместо Destroy
        ObjectPoolManager.Release(gameObject);
    }
}
