using UnityEngine;
using System.Collections.Generic;
using UnityEngine.XR;
using UnityEngine.InputSystem;

[RequireComponent(typeof(LineRenderer))]
public class GestureCaster : MonoBehaviour
{
    public enum LeftControllerButton
    {
        Trigger,
        Grip,
        Primary_X,
        Secondary_Y
    }

    [Header("Точки каста и Камера")]
    public Transform shootPoint;
    public Transform leftHandShootPoint;
    public Camera playerCamera;

    [Header("Prefabs заклинаний")]
    public GameObject fireballPrefab;  // Круг / Зарядка и бросок
    public GameObject shieldPrefab;    // Квадрат
    public GameObject icePrefab;       // Опциональный префаб льда
    public GameObject lightningPrefab; // Опциональный префаб молнии

    [Header("Эффект взрыва снарядов (опционально)")]
    public GameObject defaultExplosionPrefab;

    [Header("1. Способность «Молния» (Левая рука — Star Wars)")]
    [Tooltip("Смещение угла направления луча молнии относительно локальной оси левой руки (по умолчанию 90° вниз по X)")]
    public Vector3 directionOffset = new Vector3(90f, 0f, 0f);
    [Tooltip("Кнопка на левом контроллере Quest для выпуска потока молний (по умолчанию Trigger, на ПК — клавиша Q или ПКМ)")]
    public LeftControllerButton leftLightningButton = LeftControllerButton.Trigger;
    public float lightningRange = 9.5f;
    public float lightningAutoAimAngle = 20f;
    public float lightningDamagePerTick = 15f;
    public float lightningTickInterval = 0.3f;
    public float lightningMaxDuration = 3.0f;
    public float lightningCooldown = 5.0f;
    [Range(2, 4)] public int lightningArcCount = 3;
    public float lightningJitter = 0.16f;
    [Tooltip("Радиус стихийного комбо «Сверхпроводимость» (Заморозка + Молния бьёт всех орков в радиусе 4 м)")]
    public float superconductRadius = 4.0f;

    [Header("2. Способность «Заморозка» (Frost Nova + Shatter)")]
    [Tooltip("Радиус ледяной волны вокруг игрока и перед рукой")]
    public float frostNovaRadius = 6.5f;
    [Tooltip("Длительность полной заморозки орков (в секундах)")]
    public float frostFreezeDuration = 4.0f;
    [Tooltip("Перезарядка способности Заморозка (в секундах)")]
    public float frostCooldown = 8.0f;

    [Header("3. Физическая зарядка Фаербола (Правая рука)")]
    [Tooltip("Перезарядка между выстрелами Фаербола (в секундах), защищает от спама триггером")]
    public float fireballCooldown = 0.2f;
    [Tooltip("Время полной зарядки фаербола в руке до 2x размера (в секундах)")]
    public float fireballMaxChargeTime = 1.5f;
    [Tooltip("Максимальный множитель размера заряженного фаербола")]
    public float fireballMaxScaleMultiplier = 2.0f;
    [Tooltip("Максимальный множитель урона полностью заряженного фаербола")]
    public float fireballMaxChargeDamageMultiplier = 2.0f;

    [Header("4. Бонусы от Roguelike-улучшений (Level-Up)")]
    public float fireballDamageMultiplier = 1.0f;
    public float fireballExplosionRadiusMultiplier = 1.0f;
    public int extraFireballCount = 0;      // Двойной фаербол (+1 снаряд)
    public int chainLightningTargets = 0;   // Цепная молния (+N целей)
    public int bonusArcaneMissiles = 0;     // Arcane Missiles +2 Bolts
    public float windShockwaveForceMultiplier = 1.0f; // Wind Shockwave Force +50%

    [Header("5. Arcane Missiles / Homing Bolts (Right B Button)")]
    public int arcaneMissilesCount = 3;
    public float arcaneMissileDamage = 20f;
    public float arcaneMissileSpeed = 17.5f;
    public float arcaneMissilesCooldown = 3.5f;
    public AudioClip arcaneMissilesCastClip;

    [Header("6. Wind Shockwave (Right Grip)")]
    public float windShockwaveRange = 5.0f;
    public float windShockwaveConeAngle = 65f;
    public float windShockwaveDamage = 15f;
    public float windShockwaveKnockback = 3.5f;
    public float windShockwaveStunDuration = 1.2f;
    public float windShockwaveCooldown = 4.0f;
    public AudioClip windShockwaveClip;

    [Header("3D Звуки Магии (Spatial Audio)")]
    [Tooltip("Звук каста (вылета) фаербола у волшебной палочки")]
    public AudioClip fireballCastClip;
    [Range(0f, 1f)] public float fireballCastVolume = 0.9f;

    [Tooltip("Зацикленный 3D-звук полета фаербола (свист огня на самом снаряде)")]
    public AudioClip fireballFlightLoopClip;

    [Tooltip("3D-звук взрыва фаербола при попадании")]
    public AudioClip fireballExplosionClip;

    [Tooltip("Звук взрыва паром при комбо Термический шок (Заморозка + Фаербол)")]
    public AudioClip thermalShockSteamClip;

    [Tooltip("Звук активации магического щита")]
    public AudioClip shieldActivateClip;

    [Tooltip("Фоновый энергетический гул, пока щит активен")]
    public AudioClip shieldLoopClip;

    [Tooltip("Звук начального разряда Молнии при активации")]
    public AudioClip lightningStartClip;
    [Range(0f, 1f)] public float lightningStartVolume = 0.95f;

    [Tooltip("Зацикленный треск электричества (loop = true), пока Молния активна")]
    public AudioClip lightningLoopClip;
    [Range(0f, 1f)] public float lightningLoopVolume = 0.8f;

    [Tooltip("Звук морозного взрыва (Frost Nova) при касте Заморозки")]
    public AudioClip frostNovaCastClip;
    [Range(0f, 1f)] public float frostCastVolume = 1.0f;

    [Tooltip("Звук звонкого раскалывания льда (Shatter), если замороженный орк погибает")]
    public AudioClip iceShatterClip;

    [Header("Настройки точности жестов")]
    [Tooltip("Минимальный угол в градусах для признания поворота острым углом")]
    public float cornerAngleThreshold = 55f;

    [Tooltip("Максимальное расстояние между началом и концом линии, чтобы фигура считалась замкнутой")]
    public float closedDistanceThreshold = 1.3f;

    [Header("Настройки Щита")]
    public Vector3 shieldScale = new Vector3(2.5f, 2.5f, 2.5f);
    public float shieldDistance = 1.5f;

    [Header("КД и Время действия Щита")]
    public float shieldDuration = 6f;   // Сколько секунд висит щит перед исчезновением
    public float shieldCooldown = 10f;  // Перезарядка щита (кд) в секундах

    private float baseLightningDamagePerTick;
    private float baseLightningMaxDuration;
    private float baseFrostFreezeDuration;
    private float baseFrostCooldown;
    private float baseShieldDuration;

    private float currentShieldCooldown = 0f;
    private float currentFireballCooldown = 0f;
    private float currentArcaneMissilesCooldown = 0f;
    private float currentWindShockwaveCooldown = 0f;
    private bool wasRightSecondaryHeld = false;
    private bool wasRightGripHeld = false;
    private LineRenderer windShockwaveRing;
    private float windRingAnimTimer = 0f;
    private Vector3 windRingOrigin;
    private Vector3 windRingForward;
    private float windRingMaxRange = 5f;
    private float activeShieldTimer = 0f;
    private GameObject pooledShieldInstance = null;

    // Состояние потоковой Молнии (Левая рука) + вторичные дуги Сверхпроводимости / Цепной молнии
    private float currentLightningCharge;
    private float currentLightningCooldown = 0f;
    private float lightningDamageTimer = 0f;
    private bool isCastingLightning = false;
    private LineRenderer[] lightningArcs;
    private LineRenderer[] secondaryChainArcs;
    private const int MaxSecondaryArcs = 5;
    private Light lightningHandLight;
    private Light lightningHitLight;
    private AudioSource lightningAudioSource;
    private Material lightningMaterial;
    private const int ArcSegments = 14;
    private readonly List<EnemyHealth> chainTargetsBuffer = new List<EnemyHealth>(8);

    // Состояние Заморозки (Frost Nova)
    private float currentFrostCooldown = 0f;
    private LineRenderer frostRingRenderer;
    private float frostRingAnimTimer = 0f;
    private Vector3 frostRingCenter;

    // Состояние физической зарядки фаербола в правой руке
    private float fireballChargeTimer = 0f;
    private Transform chargingOrbVisual;
    private Light chargingOrbLight;
    private Renderer chargingOrbRenderer;
    private Material chargingOrbMaterial;

    private PlayerHealth playerHealth;

    private readonly List<Vector3> drawnPoints = new List<Vector3>(128);
    private readonly List<Vector2> raw2DBuffer = new List<Vector2>(128);
    private readonly List<Vector2> simplified2DBuffer = new List<Vector2>(64);

    private bool isDrawing = false;
    private LineRenderer gestureLineRenderer;

    void Awake()
    {
        baseLightningDamagePerTick = lightningDamagePerTick;
        baseLightningMaxDuration = lightningMaxDuration;
        baseFrostFreezeDuration = frostFreezeDuration;
        baseFrostCooldown = frostCooldown;
        baseShieldDuration = shieldDuration;
    }

    void Start()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }

        FindLeftHandAndPlayerHealth();

        gestureLineRenderer = GetComponent<LineRenderer>();
        gestureLineRenderer.startWidth = 0.03f;
        gestureLineRenderer.endWidth = 0.01f;
        gestureLineRenderer.positionCount = 0;
        gestureLineRenderer.enabled = false;

        currentLightningCharge = lightningMaxDuration;
        InitializeLightningVisualsAndAudio();
        InitializeFrostRingVisual();
        InitializeChargingFireballVisual();

        // Предварительный прогрев пула снарядов и взрывов
        if (fireballPrefab != null)
        {
            ObjectPoolManager.Prewarm(fireballPrefab, 6);
            FireballImpact fbImpact = fireballPrefab.GetComponent<FireballImpact>();
            if (fbImpact != null && fbImpact.explosionEffectPrefab != null)
            {
                ObjectPoolManager.Prewarm(fbImpact.explosionEffectPrefab, 6);
            }
        }

        if (defaultExplosionPrefab != null)
        {
            ObjectPoolManager.Prewarm(defaultExplosionPrefab, 6);
        }
    }

    public void ResetUpgradesForNewRun()
    {
        fireballDamageMultiplier = 1.0f;
        fireballExplosionRadiusMultiplier = 1.0f;
        extraFireballCount = 0;
        chainLightningTargets = 0;

        lightningDamagePerTick = baseLightningDamagePerTick;
        lightningMaxDuration = baseLightningMaxDuration;
        frostFreezeDuration = baseFrostFreezeDuration;
        frostCooldown = baseFrostCooldown;
        shieldDuration = baseShieldDuration;

        currentLightningCooldown = 0f;
        currentLightningCharge = lightningMaxDuration;
        currentFrostCooldown = 0f;
        currentShieldCooldown = 0f;
        currentFireballCooldown = 0f;
        currentArcaneMissilesCooldown = 0f;
        currentWindShockwaveCooldown = 0f;
        bonusArcaneMissiles = 0;
        windShockwaveForceMultiplier = 1.0f;
    }

    public void UpgradeLightningDuration(float bonusSeconds)
    {
        lightningMaxDuration += bonusSeconds;
        currentLightningCharge = Mathf.Min(lightningMaxDuration, currentLightningCharge + bonusSeconds);
    }

    private void FindLeftHandAndPlayerHealth()
    {
        if (playerHealth == null)
        {
            playerHealth = Object.FindAnyObjectByType<PlayerHealth>();
        }

        if (leftHandShootPoint == null)
        {
            if (playerHealth != null)
            {
                Transform lh = playerHealth.transform.Find("Left Hand/Sphere");
                if (lh == null) lh = playerHealth.transform.Find("Left Hand");
                if (lh != null) leftHandShootPoint = lh;
            }

            if (leftHandShootPoint == null)
            {
                GameObject lhObj = GameObject.Find("Left Hand");
                if (lhObj != null) leftHandShootPoint = lhObj.transform;
            }
        }
    }

    private void InitializeLightningVisualsAndAudio()
    {
        Shader unlitShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
        lightningMaterial = new Material(unlitShader);
        lightningMaterial.color = new Color(0.55f, 0.9f, 1.0f, 1.0f);

        int count = Mathf.Clamp(lightningArcCount, 2, 4);
        lightningArcs = new LineRenderer[count];

        for (int i = 0; i < count; i++)
        {
            GameObject arcObj = new GameObject($"LightningArc_{i}");
            arcObj.transform.SetParent(transform, false);
            LineRenderer lr = arcObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = ArcSegments;
            lr.startWidth = i == 0 ? 0.032f : 0.018f;
            lr.endWidth = i == 0 ? 0.02f : 0.01f;
            lr.sharedMaterial = lightningMaterial;
            lr.startColor = new Color(0.65f, 0.92f, 1f, 1f);
            lr.endColor = new Color(0.3f, 0.7f, 1f, 0.95f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            lightningArcs[i] = lr;
        }

        // Дополнительные дуги для Сверхпроводимости (Заморозка + Молния) и Цепной молнии
        secondaryChainArcs = new LineRenderer[MaxSecondaryArcs];
        for (int i = 0; i < MaxSecondaryArcs; i++)
        {
            GameObject secObj = new GameObject($"SecondaryChainArc_{i}");
            secObj.transform.SetParent(transform, false);
            LineRenderer lr = secObj.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 8;
            lr.startWidth = 0.024f;
            lr.endWidth = 0.012f;
            lr.sharedMaterial = lightningMaterial;
            lr.startColor = new Color(0.5f, 0.95f, 1f, 1f);
            lr.endColor = new Color(0.35f, 0.75f, 1f, 0.9f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            secondaryChainArcs[i] = lr;
        }

        // Точечный голубой свет на кончике левой руки
        GameObject handLightObj = new GameObject("LightningHandPointLight");
        handLightObj.transform.SetParent(transform, false);
        lightningHandLight = handLightObj.AddComponent<Light>();
        lightningHandLight.type = LightType.Point;
        lightningHandLight.color = new Color(0.35f, 0.82f, 1f, 1f);
        lightningHandLight.range = 3.2f;
        lightningHandLight.intensity = 3.0f;
        lightningHandLight.shadows = LightShadows.None;
        lightningHandLight.enabled = false;

        // Точечный голубой свет в точке попадания молнии
        GameObject hitLightObj = new GameObject("LightningHitPointLight");
        hitLightObj.transform.SetParent(transform, false);
        lightningHitLight = hitLightObj.AddComponent<Light>();
        lightningHitLight.type = LightType.Point;
        lightningHitLight.color = new Color(0.35f, 0.85f, 1f, 1f);
        lightningHitLight.range = 4.5f;
        lightningHitLight.intensity = 4.2f;
        lightningHitLight.shadows = LightShadows.None;
        lightningHitLight.enabled = false;

        // 3D AudioSource для зацикленного треска молнии на левой руке
        GameObject audioObj = new GameObject("Lightning3DAudioSource");
        if (leftHandShootPoint != null)
        {
            audioObj.transform.SetParent(leftHandShootPoint, false);
        }
        else
        {
            audioObj.transform.SetParent(transform, false);
        }
        lightningAudioSource = audioObj.AddComponent<AudioSource>();
        ObjectPoolManager.Configure3DAudioSource(lightningAudioSource, loop: true, minDistance: 1.2f, maxDistance: 25f);
    }

    private void InitializeFrostRingVisual()
    {
        GameObject ringObj = new GameObject("FrostNovaWaveRing");
        ringObj.transform.SetParent(transform, false);
        frostRingRenderer = ringObj.AddComponent<LineRenderer>();
        frostRingRenderer.useWorldSpace = true;
        frostRingRenderer.loop = true;
        frostRingRenderer.positionCount = 32;
        frostRingRenderer.startWidth = 0.14f;
        frostRingRenderer.endWidth = 0.14f;
        frostRingRenderer.sharedMaterial = lightningMaterial;
        frostRingRenderer.startColor = new Color(0.45f, 0.92f, 1f, 0.95f);
        frostRingRenderer.endColor = new Color(0.45f, 0.92f, 1f, 0.95f);
        frostRingRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        frostRingRenderer.receiveShadows = false;
        frostRingRenderer.enabled = false;
    }

    private void InitializeChargingFireballVisual()
    {
        GameObject orbObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orbObj.name = "ChargingFireballPreview";
        orbObj.layer = 2; // Ignore Raycast
        Collider col = orbObj.GetComponent<Collider>();
        if (col != null) Destroy(col);

        chargingOrbVisual = orbObj.transform;
        chargingOrbVisual.SetParent(transform, false);
        chargingOrbVisual.localScale = Vector3.one * 0.08f;

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        chargingOrbMaterial = new Material(sh);
        chargingOrbMaterial.color = new Color(1f, 0.48f, 0.12f, 0.95f);

        chargingOrbRenderer = orbObj.GetComponent<Renderer>();
        chargingOrbRenderer.sharedMaterial = chargingOrbMaterial;
        chargingOrbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        chargingOrbRenderer.receiveShadows = false;

        GameObject lightGo = new GameObject("ChargingFireballLight");
        lightGo.transform.SetParent(chargingOrbVisual, false);
        chargingOrbLight = lightGo.AddComponent<Light>();
        chargingOrbLight.type = LightType.Point;
        chargingOrbLight.color = new Color(1f, 0.52f, 0.15f, 1f);
        chargingOrbLight.shadows = LightShadows.None;
        chargingOrbLight.range = 2.5f;
        chargingOrbLight.intensity = 2.0f;

        orbObj.SetActive(false);
    }

    void Update()
    {
        // Если открыто стартовое меню алтаря, экран поражения или окно выбора улучшений — боевой каст на паузе
        if (!GameProgressionManager.IsGameActive || GameProgressionManager.IsUpgradeMenuOpen)
        {
            if (isCastingLightning) StopLightningStream();
            if (isDrawing)
            {
                isDrawing = false;
                if (gestureLineRenderer != null) gestureLineRenderer.enabled = false;
                if (chargingOrbVisual != null) chargingOrbVisual.gameObject.SetActive(false);
            }
            return;
        }

        // 1. Таймеры Щита, Фаербола, Arcane Missiles и Wind Shockwave (пауза при Time.timeScale == 0)
        if (currentFireballCooldown > 0f)
        {
            currentFireballCooldown = Mathf.Max(0f, currentFireballCooldown - Time.deltaTime);
        }

        if (currentArcaneMissilesCooldown > 0f)
        {
            currentArcaneMissilesCooldown = Mathf.Max(0f, currentArcaneMissilesCooldown - Time.deltaTime);
        }

        if (currentWindShockwaveCooldown > 0f)
        {
            currentWindShockwaveCooldown = Mathf.Max(0f, currentWindShockwaveCooldown - Time.deltaTime);
        }

        UpdateRightHandBonusSpells();

        if (currentShieldCooldown > 0f)
        {
            currentShieldCooldown -= Time.deltaTime;
        }

        if (activeShieldTimer > 0f)
        {
            activeShieldTimer -= Time.deltaTime;
            if (activeShieldTimer <= 0f && pooledShieldInstance != null && pooledShieldInstance.activeSelf)
            {
                pooledShieldInstance.SetActive(false);
            }
        }

        // 2. Обновление потоковой способности «Молния» (Левая рука)
        UpdateLeftHandLightning();

        // 3. Обновление способности «Заморозка» (Frost Nova)
        UpdateFrostNovaAbility();

        // 4. Обновление UI индикации способностей на левом запястье
        UpdateWristAbilityUI();

        // 5. Жестовое рисование и физическая зарядка фаербола правой рукой
        bool mousePressed = Mouse.current != null && Mouse.current.leftButton.isPressed;
        bool isRightTriggerPressed = mousePressed || IsRightVRTriggerPressed();

        if (isRightTriggerPressed && !isDrawing)
        {
            isDrawing = true;
            fireballChargeTimer = 0f;
            drawnPoints.Clear();
            gestureLineRenderer.positionCount = 0;
            gestureLineRenderer.enabled = true;

            if (chargingOrbVisual != null)
            {
                chargingOrbVisual.gameObject.SetActive(true);
            }
        }

        if (isDrawing)
        {
            fireballChargeTimer += Time.deltaTime;
            float chargeRatio01 = Mathf.Clamp01(fireballChargeTimer / Mathf.Max(0.1f, fireballMaxChargeTime));

            // Обновление визуальной сферы заряда в руке (рост до 2x за 1.5 сек + усиление свечения)
            UpdateChargingFireballInHand(chargeRatio01, mousePressed);

            // Нарастающая лёгкая тактильная вибрация в правой руке при зарядке фаербола
            VRHaptics.PulseRightHandCharge(chargeRatio01);

            Vector3 currentPos = GetCurrentDrawPosition(mousePressed);
            if (drawnPoints.Count == 0 || (currentPos - drawnPoints[drawnPoints.Count - 1]).sqrMagnitude > 0.0001f)
            {
                drawnPoints.Add(currentPos);
                gestureLineRenderer.positionCount = drawnPoints.Count;
                gestureLineRenderer.SetPosition(drawnPoints.Count - 1, currentPos);
            }
        }

        if (!isRightTriggerPressed && isDrawing)
        {
            isDrawing = false;
            gestureLineRenderer.enabled = false;
            if (chargingOrbVisual != null)
            {
                chargingOrbVisual.gameObject.SetActive(false);
            }

            float finalCharge01 = Mathf.Clamp01(fireballChargeTimer / Mathf.Max(0.1f, fireballMaxChargeTime));
            RecognizeGestureOrThrowChargedFireball(finalCharge01);
        }
    }

    private void UpdateChargingFireballInHand(float charge01, bool isMouse)
    {
        if (chargingOrbVisual == null) return;

        Vector3 handPos = GetCurrentDrawPosition(isMouse);
        chargingOrbVisual.position = handPos;

        float baseSize = 0.075f;
        float currentScale = baseSize * Mathf.Lerp(1.0f, fireballMaxScaleMultiplier, charge01);
        chargingOrbVisual.localScale = new Vector3(currentScale, currentScale, currentScale);

        if (chargingOrbMaterial != null)
        {
            chargingOrbMaterial.color = Color.Lerp(
                new Color(1f, 0.42f, 0.10f, 0.92f),
                new Color(1f, 0.88f, 0.35f, 1.0f),
                charge01
            );
        }

        if (chargingOrbLight != null)
        {
            chargingOrbLight.intensity = Mathf.Lerp(1.6f, 5.0f, charge01);
            chargingOrbLight.range = Mathf.Lerp(1.8f, 4.2f, charge01);
        }
    }

    // =========================================================================
    // СПОСОБНОСТЬ 1: ПОТОКОВАЯ «МОЛНИЯ» С ЛЕВОЙ РУКИ (STAR WARS) + СВЕРХПРОВОДИМОСТЬ
    // =========================================================================

    private void UpdateLeftHandLightning()
    {
        if (currentLightningCooldown > 0f)
        {
            currentLightningCooldown -= Time.deltaTime;
            if (currentLightningCooldown <= 0f)
            {
                currentLightningCooldown = 0f;
                currentLightningCharge = lightningMaxDuration;
            }
        }

        bool buttonHeld = IsLeftHandLightningButtonHeld();

        if (buttonHeld && currentLightningCooldown <= 0f && currentLightningCharge > 0f)
        {
            if (!isCastingLightning)
            {
                StartLightningStream();
            }

            currentLightningCharge -= Time.deltaTime;
            if (currentLightningCharge <= 0f)
            {
                currentLightningCharge = 0f;
                currentLightningCooldown = lightningCooldown; // Уходит на КД 5 секунд
                StopLightningStream();
                return;
            }

            UpdateActiveLightningStream();
        }
        else
        {
            if (isCastingLightning)
            {
                StopLightningStream();
            }

            // Плавное восстановление заряда, если не ушли в полный перегрев (КД)
            if (currentLightningCooldown <= 0f && currentLightningCharge < lightningMaxDuration)
            {
                currentLightningCharge = Mathf.Min(lightningMaxDuration, currentLightningCharge + Time.deltaTime * 0.75f);
            }
        }
    }

    private void StartLightningStream()
    {
        isCastingLightning = true;
        lightningDamageTimer = 0f;

        Vector3 origin = GetLeftHandOrigin(out _);

        // Звук начального разряда
        if (lightningStartClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(
                lightningStartClip,
                origin,
                lightningStartVolume,
                Random.Range(0.95f, 1.08f),
                minDistance: 1.5f,
                maxDistance: 25f
            );
        }

        // Зацикленный 3D-треск электричества
        if (lightningAudioSource != null && lightningLoopClip != null)
        {
            lightningAudioSource.clip = lightningLoopClip;
            lightningAudioSource.volume = lightningLoopVolume;
            lightningAudioSource.loop = true;
            if (!lightningAudioSource.isPlaying)
            {
                lightningAudioSource.Play();
            }
        }

        if (lightningArcs != null)
        {
            for (int i = 0; i < lightningArcs.Length; i++)
            {
                if (lightningArcs[i] != null) lightningArcs[i].enabled = true;
            }
        }

        if (lightningHandLight != null) lightningHandLight.enabled = true;
        if (lightningHitLight != null) lightningHitLight.enabled = true;
    }

    private void StopLightningStream()
    {
        isCastingLightning = false;

        if (lightningAudioSource != null && lightningAudioSource.isPlaying)
        {
            lightningAudioSource.Stop();
        }

        if (lightningArcs != null)
        {
            for (int i = 0; i < lightningArcs.Length; i++)
            {
                if (lightningArcs[i] != null) lightningArcs[i].enabled = false;
            }
        }

        DisableAllSecondaryChainArcs();

        if (lightningHandLight != null) lightningHandLight.enabled = false;
        if (lightningHitLight != null) lightningHitLight.enabled = false;
    }

    private void DisableAllSecondaryChainArcs()
    {
        if (secondaryChainArcs == null) return;
        for (int i = 0; i < secondaryChainArcs.Length; i++)
        {
            if (secondaryChainArcs[i] != null) secondaryChainArcs[i].enabled = false;
        }
    }

    private void UpdateActiveLightningStream()
    {
        // Непрерывная высокочастотная вибрация в левой руке во время каста молнии
        VRHaptics.PulseLeftHandLightning();

        Vector3 startPos = GetLeftHandOrigin(out Vector3 forwardDir);

        // 1. Поиск ближайшего орка в конусе 20 градусов перед левой рукой
        // 1. Поиск цели (орки, летающие драконы или защитные кристаллы Босса) в конусе автонаведения
        BossShieldCrystal targetCrystal = FindAutoAimCrystalInCone(startPos, forwardDir, lightningRange + 4f, lightningAutoAimAngle);
        EnemyHealth targetEnemy = targetCrystal == null
            ? FindAutoAimTargetInCone(startPos, forwardDir, lightningRange + 4f, lightningAutoAimAngle)
            : null;
        Vector3 endPos;

        if (targetCrystal != null)
        {
            endPos = targetCrystal.transform.position;
        }
        else if (targetEnemy != null)
        {
            endPos = targetEnemy.GetAimCenter();
        }
        else if (Physics.Raycast(startPos, forwardDir, out RaycastHit hit, lightningRange, ~(1 << 2), QueryTriggerInteraction.Ignore))
        {
            endPos = hit.point;
            targetCrystal = hit.collider.GetComponentInParent<BossShieldCrystal>();
            if (targetCrystal == null)
            {
                targetEnemy = hit.collider.GetComponentInParent<EnemyHealth>();
            }
        }
        else
        {
            endPos = startPos + forwardDir * lightningRange;
        }

        // 2. Обновляем основные извилистые дуги LineRenderer каждый кадр
        RenderProceduralLightningArcs(startPos, endPos);

        // 3. Поиск вторичных целей для комбо «Сверхпроводимость» (Заморозка + Молния = 4м по всем) или «Цепная молния»
        CollectSecondaryChainTargets(targetEnemy);
        RenderSecondaryChainArcs(endPos);

        // 4. Обновляем Point Light на руке и в точке попадания
        if (lightningHandLight != null)
        {
            lightningHandLight.transform.position = startPos;
            lightningHandLight.intensity = Random.Range(2.2f, 3.8f);
        }
        if (lightningHitLight != null)
        {
            lightningHitLight.transform.position = endPos;
            lightningHitLight.intensity = Random.Range(3.2f, 5.5f);
        }
        if (lightningAudioSource != null)
        {
            lightningAudioSource.transform.position = startPos;
        }

        // 5. Периодический урон: 15 урона каждые 0.3 секунды (+ поражение целей Сверхпроводимости / Цепной молнии / кристаллов Босса)
        lightningDamageTimer -= Time.deltaTime;
        if (lightningDamageTimer <= 0f)
        {
            lightningDamageTimer = lightningTickInterval;
            if (targetCrystal != null)
            {
                targetCrystal.TakeDamage(lightningDamagePerTick);
            }
            else if (targetEnemy != null)
            {
                targetEnemy.TakeDamage(lightningDamagePerTick);

                for (int i = 0; i < chainTargetsBuffer.Count; i++)
                {
                    EnemyHealth secTarget = chainTargetsBuffer[i];
                    if (secTarget != null && secTarget.gameObject.activeInHierarchy)
                    {
                        secTarget.TakeDamage(lightningDamagePerTick * 0.85f);
                    }
                }
            }
        }
    }

    private void CollectSecondaryChainTargets(EnemyHealth primaryTarget)
    {
        chainTargetsBuffer.Clear();
        if (primaryTarget == null || !primaryTarget.gameObject.activeInHierarchy) return;

        bool isSuperconduct = primaryTarget.IsFrozen; // Сверхпроводимость: бьёт по всем ближайшим оркам в радиусе 4 метров
        if (!isSuperconduct && chainLightningTargets <= 0) return;

        float searchRadius = isSuperconduct ? superconductRadius : 4.5f;
        float searchRadiusSqr = searchRadius * searchRadius;
        int maxCount = isSuperconduct ? MaxSecondaryArcs : Mathf.Min(chainLightningTargets, MaxSecondaryArcs);

        Vector3 center = primaryTarget.transform.position;
        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth candidate = enemies[i];
            if (candidate == null || candidate == primaryTarget || !candidate.gameObject.activeInHierarchy) continue;

            if ((candidate.transform.position - center).sqrMagnitude <= searchRadiusSqr)
            {
                chainTargetsBuffer.Add(candidate);
                if (chainTargetsBuffer.Count >= maxCount) break;
            }
        }
    }

    private void RenderSecondaryChainArcs(Vector3 primaryHitPos)
    {
        if (secondaryChainArcs == null) return;

        for (int i = 0; i < secondaryChainArcs.Length; i++)
        {
            LineRenderer lr = secondaryChainArcs[i];
            if (lr == null) continue;

            if (i < chainTargetsBuffer.Count && chainTargetsBuffer[i] != null)
            {
                lr.enabled = true;
                Vector3 targetPos = chainTargetsBuffer[i].transform.position + Vector3.up * 1.1f;
                int segs = lr.positionCount;
                for (int s = 0; s < segs; s++)
                {
                    float t = (float)s / (segs - 1);
                    Vector3 pt = Vector3.Lerp(primaryHitPos, targetPos, t);
                    if (s > 0 && s < segs - 1)
                    {
                        pt += Random.insideUnitSphere * 0.14f;
                    }
                    lr.SetPosition(s, pt);
                }
            }
            else
            {
                lr.enabled = false;
            }
        }
    }

    private BossShieldCrystal FindAutoAimCrystalInCone(Vector3 origin, Vector3 forward, float maxRange, float maxConeAngle)
    {
        BossShieldCrystal bestCrystal = null;
        float bestDistSqr = maxRange * maxRange;

        List<BossShieldCrystal> crystals = BossShieldCrystal.ActiveCrystals;
        for (int i = 0; i < crystals.Count; i++)
        {
            BossShieldCrystal c = crystals[i];
            if (c == null || !c.gameObject.activeInHierarchy) continue;

            Vector3 toTarget = c.transform.position - origin;
            float distSqr = toTarget.sqrMagnitude;
            if (distSqr > bestDistSqr || distSqr < 0.01f) continue;

            if (Vector3.Angle(forward, toTarget) <= maxConeAngle)
            {
                bestDistSqr = distSqr;
                bestCrystal = c;
            }
        }
        return bestCrystal;
    }

    private EnemyHealth FindAutoAimTargetInCone(Vector3 origin, Vector3 forward, float maxRange, float maxConeAngle)
    {
        EnemyHealth bestTarget = null;
        float bestDistSqr = maxRange * maxRange;

        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth enemy = enemies[i];
            if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;

            Vector3 targetCenter = enemy.GetAimCenter();
            Vector3 toTarget = targetCenter - origin;
            float distSqr = toTarget.sqrMagnitude;
            if (distSqr > bestDistSqr || distSqr < 0.01f) continue;

            float angle = Vector3.Angle(forward, toTarget);
            if (angle <= maxConeAngle)
            {
                bestDistSqr = distSqr;
                bestTarget = enemy;
            }
        }

        return bestTarget;
    }

    private void RenderProceduralLightningArcs(Vector3 startPos, Vector3 endPos)
    {
        if (lightningArcs == null) return;

        Vector3 lineDir = endPos - startPos;
        float length = lineDir.magnitude;
        Vector3 ortho1 = Vector3.Cross(lineDir.normalized, Vector3.up);
        if (ortho1.sqrMagnitude < 0.001f) ortho1 = Vector3.right;
        ortho1.Normalize();
        Vector3 ortho2 = Vector3.Cross(lineDir.normalized, ortho1).normalized;

        for (int a = 0; a < lightningArcs.Length; a++)
        {
            LineRenderer lr = lightningArcs[a];
            if (lr == null) continue;

            float arcJitterScale = lightningJitter * (a == 0 ? 0.75f : 1.15f) * Mathf.Clamp(length / 5f, 0.4f, 1.4f);

            for (int i = 0; i < ArcSegments; i++)
            {
                float t = (float)i / (ArcSegments - 1);
                Vector3 basePoint = Vector3.Lerp(startPos, endPos, t);

                if (i > 0 && i < ArcSegments - 1)
                {
                    float envelope = Mathf.Sin(t * Mathf.PI);
                    float offset1 = Random.Range(-1f, 1f) * arcJitterScale * envelope;
                    float offset2 = Random.Range(-1f, 1f) * arcJitterScale * envelope;
                    basePoint += ortho1 * offset1 + ortho2 * offset2;
                }

                lr.SetPosition(i, basePoint);
            }
        }
    }

    private Vector3 GetLeftHandOrigin(out Vector3 forwardDir)
    {
        if (leftHandShootPoint == null)
        {
            FindLeftHandAndPlayerHealth();
        }

        if (leftHandShootPoint != null)
        {
            // Поворачиваем направление луча на directionOffset (по умолчанию 90 градусов вниз по локальной оси X),
            // чтобы молния била ровно вперёд из ладони/пальцев, а не уходила вертикально вверх
            Quaternion offsetRotation = Quaternion.Euler(directionOffset);
            forwardDir = (leftHandShootPoint.rotation * offsetRotation) * Vector3.forward;
            if (forwardDir.sqrMagnitude < 0.001f) forwardDir = leftHandShootPoint.forward;
            forwardDir.Normalize();

            return leftHandShootPoint.position + forwardDir * 0.12f;
        }

        Transform camTr = playerCamera != null ? playerCamera.transform : transform;
        forwardDir = camTr.forward;
        return camTr.position - camTr.right * 0.25f + forwardDir * 0.35f;
    }

    private bool IsLeftHandLightningButtonHeld()
    {
        if (Keyboard.current != null && Keyboard.current.qKey.isPressed) return true;
        if (Mouse.current != null && Mouse.current.rightButton.isPressed) return true;

        VRBase.VRButton mappedBtn = leftLightningButton switch
        {
            LeftControllerButton.Trigger => VRBase.VRButton.Trigger,
            LeftControllerButton.Grip => VRBase.VRButton.Grip,
            LeftControllerButton.Primary_X => VRBase.VRButton.Primary,
            LeftControllerButton.Secondary_Y => VRBase.VRButton.Secondary,
            _ => VRBase.VRButton.Trigger
        };

        try
        {
            if (VRBase.VRInput.IsPressed(VRBase.Hand.Left, mappedBtn))
            {
                return true;
            }
        }
        catch { }

        UnityEngine.XR.InputDevice leftDevice = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
        if (leftDevice.isValid)
        {
            InputFeatureUsage<bool> usage = leftLightningButton switch
            {
                LeftControllerButton.Trigger => UnityEngine.XR.CommonUsages.triggerButton,
                LeftControllerButton.Grip => UnityEngine.XR.CommonUsages.gripButton,
                LeftControllerButton.Primary_X => UnityEngine.XR.CommonUsages.primaryButton,
                LeftControllerButton.Secondary_Y => UnityEngine.XR.CommonUsages.secondaryButton,
                _ => UnityEngine.XR.CommonUsages.triggerButton
            };

            if (leftDevice.TryGetFeatureValue(usage, out bool pressed) && pressed)
            {
                return true;
            }
        }

        return false;
    }

    // =========================================================================
    // СПОСОБНОСТЬ 2: «ЗАМОРОЗКА» (FROST NOVA + КОМБО SHATTER)
    // =========================================================================

    private void UpdateFrostNovaAbility()
    {
        if (currentFrostCooldown > 0f)
        {
            currentFrostCooldown -= Time.deltaTime;
            if (currentFrostCooldown < 0f) currentFrostCooldown = 0f;
        }

        if (frostRingAnimTimer > 0f && frostRingRenderer != null)
        {
            frostRingAnimTimer -= Time.deltaTime;
            float progress = 1f - Mathf.Clamp01(frostRingAnimTimer / 0.45f);
            float currentRadius = Mathf.Lerp(0.4f, frostNovaRadius, progress);
            int count = frostRingRenderer.positionCount;

            for (int i = 0; i < count; i++)
            {
                float angle = (float)i / count * Mathf.PI * 2f;
                Vector3 pos = frostRingCenter + new Vector3(Mathf.Cos(angle) * currentRadius, 0.15f, Mathf.Sin(angle) * currentRadius);
                frostRingRenderer.SetPosition(i, pos);
            }

            if (frostRingAnimTimer <= 0f)
            {
                frostRingRenderer.enabled = false;
            }
        }

        if (WasFrostButtonPressedThisFrame())
        {
            CastFrostNova();
        }
    }

    private bool WasFrostButtonPressedThisFrame()
    {
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            return true;
        }

        try
        {
            // Frost Nova stays strictly on Left X (Primary); Right B is now dedicated to Arcane Missiles
            if (VRBase.VRInput.WasPressed(VRBase.Hand.Left, VRBase.VRButton.Primary))
            {
                return true;
            }
        }
        catch { }

        return false;
    }

    // =========================================================================
    // НОВЫЕ ЗАКЛИНАНИЯ ПРАВОЙ РУКИ: ARCANE MISSILES (B) & WIND SHOCKWAVE (GRIP)
    // =========================================================================

    private void UpdateRightHandBonusSpells()
    {
        // Animate translucent Wind Shockwave air arc
        if (windRingAnimTimer > 0f && windShockwaveRing != null)
        {
            windRingAnimTimer -= Time.deltaTime;
            float progress = 1f - Mathf.Clamp01(windRingAnimTimer / 0.28f);
            float dist = Mathf.Lerp(0.6f, windRingMaxRange, progress);
            float halfAngleRad = (windShockwaveConeAngle * 0.5f) * Mathf.Deg2Rad;
            int pts = windShockwaveRing.positionCount;

            Vector3 rightAxis = Vector3.Cross(Vector3.up, windRingForward).normalized;
            if (rightAxis.sqrMagnitude < 0.001f) rightAxis = Vector3.right;

            for (int i = 0; i < pts; i++)
            {
                float t = (float)i / (pts - 1);
                float a = Mathf.Lerp(-halfAngleRad, halfAngleRad, t);
                Vector3 dir = (windRingForward * Mathf.Cos(a) + rightAxis * Mathf.Sin(a)).normalized;
                windShockwaveRing.SetPosition(i, windRingOrigin + dir * dist);
            }

            float alpha = Mathf.Lerp(0.75f, 0f, progress);
            Color c = new Color(0.82f, 0.96f, 1.0f, alpha);
            windShockwaveRing.startColor = c;
            windShockwaveRing.endColor = c;

            if (windRingAnimTimer <= 0f)
            {
                windShockwaveRing.enabled = false;
            }
        }

        // 1. Arcane Missiles on Right B Button (or C key on PC)
        bool rightBHeld = IsRightSecondaryButtonHeld();
        bool rightBJustPressed = (rightBHeld && !wasRightSecondaryHeld) ||
                                 (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame);
        wasRightSecondaryHeld = rightBHeld;

        if (rightBJustPressed && currentArcaneMissilesCooldown <= 0f)
        {
            CastArcaneMissiles();
        }

        // 2. Wind Shockwave on Right Grip (or V key on PC)
        bool rightGripHeld = IsRightGripHeld();
        bool rightGripJustPressed = (rightGripHeld && !wasRightGripHeld) ||
                                    (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame);
        wasRightGripHeld = rightGripHeld;

        if (rightGripJustPressed && currentWindShockwaveCooldown <= 0f)
        {
            CastWindShockwave();
        }
    }

    private bool IsRightSecondaryButtonHeld()
    {
        try
        {
            if (VRBase.VRInput.IsPressed(VRBase.Hand.Right, VRBase.VRButton.Secondary))
                return true;
        }
        catch { }

        UnityEngine.XR.InputDevice rightDev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (rightDev.isValid && rightDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool pressed) && pressed)
            return true;

        return false;
    }

    private bool IsRightGripHeld()
    {
        try
        {
            if (VRBase.VRInput.IsPressed(VRBase.Hand.Right, VRBase.VRButton.Grip))
                return true;
        }
        catch { }

        UnityEngine.XR.InputDevice rightDev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (rightDev.isValid)
        {
            if (rightDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool gBtn) && gBtn) return true;
            if (rightDev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.grip, out float gVal) && gVal > 0.65f) return true;
        }

        return false;
    }

    public void CastArcaneMissiles()
    {
        if (currentArcaneMissilesCooldown > 0f) return;
        currentArcaneMissilesCooldown = Mathf.Max(0.1f, arcaneMissilesCooldown);

        Vector3 origin = shootPoint != null ? shootPoint.position : (playerCamera != null ? playerCamera.transform.position : transform.position);
        Vector3 forward = shootPoint != null ? shootPoint.forward : (playerCamera != null ? playerCamera.transform.forward : transform.forward);
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();

        int totalBolts = Mathf.Max(1, arcaneMissilesCount + bonusArcaneMissiles);
        for (int i = 0; i < totalBolts; i++)
        {
            float centered = i - (totalBolts - 1) * 0.5f;
            float yawSpread = centered * 11f;
            float pitchSpread = (i % 2 == 0) ? 7f : -3f;
            Vector3 boltDir = (Quaternion.AngleAxis(yawSpread, Vector3.up) * Quaternion.AngleAxis(pitchSpread, Vector3.right) * forward).normalized;
            Vector3 spawnPos = origin + boltDir * 0.35f + Vector3.up * 0.05f;

            ArcaneMissile.Spawn(spawnPos, boltDir, arcaneMissileDamage, arcaneMissileSpeed, arcaneMissilesCastClip);
        }

        ObjectPoolManager.SpawnLightFlash(origin + forward * 0.35f, new Color(0.55f, 0.42f, 1f, 1f), 4.0f, 4.5f, 0.22f);

        if (arcaneMissilesCastClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(arcaneMissilesCastClip, origin, 0.9f, Random.Range(1.05f, 1.18f), 1.2f, 22f);
        }

        VRHaptics.SendPulse(UnityEngine.XR.XRNode.RightHand, 0.55f, 0.12f);
    }

    public void CastWindShockwave()
    {
        if (currentWindShockwaveCooldown > 0f) return;
        currentWindShockwaveCooldown = Mathf.Max(0.1f, windShockwaveCooldown);

        Vector3 origin = shootPoint != null ? shootPoint.position : (playerCamera != null ? playerCamera.transform.position : transform.position);
        Vector3 forward = shootPoint != null ? shootPoint.forward : (playerCamera != null ? playerCamera.transform.forward : transform.forward);
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f && playerCamera != null)
        {
            forward = Vector3.ProjectOnPlane(playerCamera.transform.forward, Vector3.up);
        }
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();

        float effectiveRange = windShockwaveRange * windShockwaveForceMultiplier;
        float effectiveKnockback = windShockwaveKnockback * windShockwaveForceMultiplier;
        float halfCone = windShockwaveConeAngle * 0.5f;
        float rangeSqr = effectiveRange * effectiveRange;

        // Translucent expanding air wave visual
        if (windShockwaveRing == null)
        {
            GameObject ringGo = new GameObject("WindShockwaveArc");
            ringGo.transform.SetParent(transform, false);
            windShockwaveRing = ringGo.AddComponent<LineRenderer>();
            windShockwaveRing.useWorldSpace = true;
            windShockwaveRing.positionCount = 16;
            windShockwaveRing.startWidth = 0.22f;
            windShockwaveRing.endWidth = 0.22f;
            windShockwaveRing.sharedMaterial = ObjectPoolManager.GetAdditiveParticleMaterial();
            windShockwaveRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            windShockwaveRing.receiveShadows = false;
        }
        windRingOrigin = origin;
        windRingForward = forward;
        windRingMaxRange = effectiveRange;
        windRingAnimTimer = 0.28f;
        windShockwaveRing.enabled = true;

        ObjectPoolManager.SpawnLightFlash(origin + forward * 1.2f, new Color(0.80f, 0.96f, 1f, 1f), 4.2f, effectiveRange + 1.5f, 0.25f);

        if (windShockwaveClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(windShockwaveClip, origin, 0.95f, Random.Range(0.92f, 1.06f), 1.5f, 26f);
        }

        VRHaptics.SendPulse(UnityEngine.XR.XRNode.RightHand, 0.78f, 0.16f);

        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            EnemyHealth enemy = enemies[i];
            if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy) continue;

            Vector3 toEnemy = enemy.GetAimCenter() - origin;
            Vector3 toEnemyFlat = new Vector3(toEnemy.x, 0f, toEnemy.z);
            if (toEnemyFlat.sqrMagnitude > rangeSqr || toEnemyFlat.sqrMagnitude < 0.001f) continue;

            if (Vector3.Angle(forward, toEnemyFlat.normalized) <= halfCone)
            {
                enemy.TakeDamage(windShockwaveDamage);
                if (!enemy.IsDead)
                {
                    EnemyAttack orcAtk = enemy.GetComponent<EnemyAttack>();
                    if (orcAtk != null)
                    {
                        orcAtk.ApplyKnockbackAndStun(toEnemyFlat.normalized, effectiveKnockback, windShockwaveStunDuration);
                    }

                    DragonEnemyAI dragonAi = enemy.GetComponent<DragonEnemyAI>();
                    if (dragonAi != null)
                    {
                        dragonAi.ApplyKnockbackAndStun(toEnemyFlat.normalized, effectiveKnockback, windShockwaveStunDuration);
                    }
                }
            }
        }
    }

    public void CastFrostNova()
    {
        if (currentFrostCooldown > 0f)
        {
            return;
        }

        currentFrostCooldown = frostCooldown;

        Transform centerTr = playerCamera != null ? playerCamera.transform : transform;
        Vector3 waveCenter = new Vector3(centerTr.position.x, centerTr.position.y - 0.8f, centerTr.position.z);
        if (Physics.Raycast(centerTr.position, Vector3.down, out RaycastHit groundHit, 5f))
        {
            waveCenter = groundHit.point;
        }

        ObjectPoolManager.SpawnFrostNovaEffect(waveCenter, frostNovaRadius);

        if (icePrefab != null)
        {
            ObjectPoolManager.SpawnWithTimeout(icePrefab, waveCenter + Vector3.up * 0.2f, Quaternion.identity, 2.0f);
        }

        if (frostRingRenderer != null)
        {
            frostRingCenter = waveCenter;
            frostRingAnimTimer = 0.45f;
            frostRingRenderer.enabled = true;
        }

        if (frostNovaCastClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(
                frostNovaCastClip,
                waveCenter + Vector3.up * 0.8f,
                frostCastVolume,
                Random.Range(0.95f, 1.05f),
                minDistance: 2f,
                maxDistance: 30f
            );
        }

        float radiusSqr = frostNovaRadius * frostNovaRadius;
        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyHealth enemy = enemies[i];
            if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;

            Vector2 diffXZ = new Vector2(
                enemy.transform.position.x - centerTr.position.x,
                enemy.transform.position.z - centerTr.position.z
            );

            if (diffXZ.sqrMagnitude <= radiusSqr)
            {
                enemy.ApplyFreeze(frostFreezeDuration, iceShatterClip);
            }
        }
    }

    private void UpdateWristAbilityUI()
    {
        if (playerHealth == null) return;

        bool lightningOnCd = currentLightningCooldown > 0f;
        float lightningRatio = lightningOnCd
            ? 1f - (currentLightningCooldown / Mathf.Max(0.1f, lightningCooldown))
            : currentLightningCharge / Mathf.Max(0.1f, lightningMaxDuration);

        bool frostReady = currentFrostCooldown <= 0f;
        float frostRatio = frostReady
            ? 1f
            : 1f - (currentFrostCooldown / Mathf.Max(0.1f, frostCooldown));

        playerHealth.UpdateAbilityCooldownUI(lightningRatio, lightningOnCd, isCastingLightning, frostRatio, frostReady);
    }

    // =========================================================================
    // РАСПОЗНАВАНИЕ ЖЕСТОВ ПРАВОЙ РУКИ И ЗАРЯЖЕННЫЙ БРОСОК ФАЕРБОЛА
    // =========================================================================

    Vector3 GetCurrentDrawPosition(bool isMouse)
    {
        if (isMouse && Mouse.current != null)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            Ray ray = playerCamera.ScreenPointToRay(mousePos);
            return ray.GetPoint(1.5f);
        }

        if (shootPoint != null)
        {
            return shootPoint.position;
        }

        return playerCamera.transform.position + playerCamera.transform.forward;
    }

    bool IsRightVRTriggerPressed()
    {
        try
        {
            if (VRBase.VRInput.IsPressed(VRBase.Hand.Right, VRBase.VRButton.Trigger))
            {
                return true;
            }
        }
        catch { }

        UnityEngine.XR.InputDevice rightController = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (rightController.isValid && rightController.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool pressed))
        {
            return pressed;
        }
        return false;
    }

    private void RecognizeGestureOrThrowChargedFireball(float charge01)
    {
        if (drawnPoints.Count >= 5)
        {
            raw2DBuffer.Clear();
            Transform camTransform = playerCamera.transform;
            for (int i = 0; i < drawnPoints.Count; i++)
            {
                Vector3 localP = camTransform.InverseTransformPoint(drawnPoints[i]);
                raw2DBuffer.Add(new Vector2(localP.x, localP.y));
            }

            SimplifyPointsNonAlloc(raw2DBuffer, 0.1f, simplified2DBuffer);

            float startEndDist = Vector2.Distance(raw2DBuffer[0], raw2DBuffer[raw2DBuffer.Count - 1]);
            bool isClosed = startEndDist < closedDistanceThreshold;
            int cornerCount = CountCorners(simplified2DBuffer);

            if (cornerCount >= 4)
            {
                CastShield();
                return;
            }
            if (isClosed && cornerCount == 3)
            {
                CastFrostNova();
                return;
            }
        }

        // Если игрок не рисовал щит (квадрат) или заморозку (треугольник), выпускаем заряженный Фаербол!
        CastChargedFireball(charge01);
    }

    void SimplifyPointsNonAlloc(List<Vector2> points, float stepDistance, List<Vector2> output)
    {
        output.Clear();
        output.Add(points[0]);
        float stepSqr = stepDistance * stepDistance;

        for (int i = 1; i < points.Count; i++)
        {
            if ((points[i] - output[output.Count - 1]).sqrMagnitude >= stepSqr)
            {
                output.Add(points[i]);
            }
        }
    }

    int CountCorners(List<Vector2> points)
    {
        int corners = 0;
        for (int i = 1; i < points.Count - 1; i++)
        {
            Vector2 dir1 = (points[i] - points[i - 1]).normalized;
            Vector2 dir2 = (points[i + 1] - points[i]).normalized;

            if (Vector2.Angle(dir1, dir2) >= cornerAngleThreshold)
            {
                corners++;
                i++;
            }
        }
        return corners;
    }

    private void CastChargedFireball(float charge01)
    {
        // Защита от спама: не стреляем, не вибрируем и не играем звук, пока идёт КД Фаербола
        if (currentFireballCooldown > 0f)
        {
            return;
        }

        if (fireballPrefab == null)
        {
            Debug.LogWarning("Префаб Фаербола НЕ назначен в Inspector!");
            return;
        }

        // Запускаем общее КД на весь каст (включая оба снаряда при улучшении Double Fireball)
        currentFireballCooldown = Mathf.Max(0f, fireballCooldown);

        // Резкий тактильный импульс в правой руке при броске фаербола
        VRHaptics.PulseRightHandThrow(charge01);

        Vector3 forwardDir = shootPoint != null ? shootPoint.forward : playerCamera.transform.forward;
        Vector3 basePos = shootPoint != null ? shootPoint.position : playerCamera.transform.position;

        // Smart Aim Assist for both ground Orcs, flying Dragons, and Boss Shield Crystals
        BossShieldCrystal assistCrystal = FindAutoAimCrystalInCone(basePos, forwardDir, 38f, 18f);
        if (assistCrystal != null)
        {
            Vector3 toCrystal = (assistCrystal.transform.position - basePos).normalized;
            forwardDir = Vector3.Slerp(forwardDir, toCrystal, 0.78f).normalized;
        }
        else
        {
            EnemyHealth assistEnemy = FindAutoAimTargetInCone(basePos, forwardDir, 38f, 18f);
            if (assistEnemy != null)
            {
                Vector3 toEnemy = (assistEnemy.GetAimCenter() - basePos).normalized;
                forwardDir = Vector3.Slerp(forwardDir, toEnemy, 0.72f).normalized;
            }
        }

        if (fireballCastClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(
                fireballCastClip,
                basePos,
                fireballCastVolume,
                Mathf.Lerp(1.05f, 0.85f, charge01),
                minDistance: 1.0f,
                maxDistance: 20f
            );
        }

        float scaleMul = Mathf.Lerp(1.0f, fireballMaxScaleMultiplier, charge01);
        float damageMul = Mathf.Lerp(1.0f, fireballMaxChargeDamageMultiplier, charge01) * fireballDamageMultiplier;
        float radiusMul = Mathf.Lerp(1.0f, 1.65f, charge01) * fireballExplosionRadiusMultiplier;
        float speed = Mathf.Lerp(18f, 22f, charge01);

        int totalProjectiles = 1 + Mathf.Max(0, extraFireballCount);
        for (int i = 0; i < totalProjectiles; i++)
        {
            float yawOffset = 0f;
            if (totalProjectiles > 1)
            {
                float centeredIndex = i - (totalProjectiles - 1) * 0.5f;
                yawOffset = centeredIndex * 7.5f;
            }

            Vector3 shotDir = (Quaternion.AngleAxis(yawOffset, Vector3.up) * forwardDir).normalized;
            Vector3 spawnPos = basePos + shotDir * 0.4f;
            Quaternion spawnRot = Quaternion.LookRotation(shotDir);

            SpawnSingleFireball(spawnPos, spawnRot, shotDir * speed, damageMul, radiusMul, scaleMul);
        }
    }

    private void SpawnSingleFireball(Vector3 spawnPos, Quaternion spawnRot, Vector3 velocity, float damageMul, float radiusMul, float scaleMul)
    {
        GameObject spell = ObjectPoolManager.Spawn(fireballPrefab, spawnPos, spawnRot);
        if (spell == null) return;

        FireballImpact impact = spell.GetComponent<FireballImpact>();
        if (impact == null)
        {
            impact = spell.AddComponent<FireballImpact>();
        }

        if (impact.explosionEffectPrefab == null && defaultExplosionPrefab != null)
        {
            impact.explosionEffectPrefab = defaultExplosionPrefab;
        }

        if (fireballFlightLoopClip != null && impact.flightLoopClip == null)
        {
            impact.flightLoopClip = fireballFlightLoopClip;
        }
        if (fireballExplosionClip != null && impact.explosionClip == null)
        {
            impact.explosionClip = fireballExplosionClip;
        }
        if (thermalShockSteamClip != null && impact.thermalShockClip == null)
        {
            impact.thermalShockClip = thermalShockSteamClip;
        }

        impact.Launch(spawnPos, velocity, damageMul, radiusMul, scaleMul);
    }

    void CastShield()
    {
        if (shieldPrefab == null)
        {
            Debug.LogWarning("Префаб Щита еще НЕ назначен в Inspector!");
            return;
        }

        if (ShieldFollow.IsShieldActive || currentShieldCooldown > 0f)
        {
            return;
        }

        Vector3 spawnPosition = playerCamera != null ? playerCamera.transform.position : transform.position;
        Transform targetToFollow = playerCamera != null ? playerCamera.transform : transform;

        if (pooledShieldInstance == null)
        {
            pooledShieldInstance = Instantiate(shieldPrefab, spawnPosition, Quaternion.identity);
        }

        pooledShieldInstance.transform.SetPositionAndRotation(spawnPosition, Quaternion.identity);

        ShieldFollow followScript = pooledShieldInstance.GetComponent<ShieldFollow>();
        if (followScript == null)
        {
            followScript = pooledShieldInstance.AddComponent<ShieldFollow>();
        }

        if (shieldActivateClip != null && followScript.shieldActivateClip == null)
        {
            followScript.shieldActivateClip = shieldActivateClip;
        }
        if (shieldLoopClip != null && followScript.shieldLoopClip == null)
        {
            followScript.shieldLoopClip = shieldLoopClip;
        }

        pooledShieldInstance.SetActive(true);
        followScript.Init(targetToFollow, shieldScale);

        currentShieldCooldown = shieldCooldown;
        activeShieldTimer = shieldDuration;
    }
}
