using System.Collections.Generic;
using UnityEngine;

public class FireballImpact : MonoBehaviour
{
    [Header("Боевые параметры")]
    public float damage = 50f;
    public float baseExplosionRadius = 1.6f;
    public float lifetime = 5f;
    public float sphereCastRadius = 0.25f;
    public LayerMask hitLayers = ~(1 << 2); // Все слои, кроме Ignore Raycast (слой 2)

    [Header("Стихийное Комбо: Заморозка + Фаербол = Термический шок")]
    [Tooltip("Радиус взрыва паром по площади при попадании фаербола по замороженному орку (в метрах)")]
    public float thermalShockRadius = 3.0f;
    [Tooltip("Дополнительный урон паром по всем врагам в радиусе Термического шока")]
    public float thermalShockBonusDamage = 45f;
    public AudioClip thermalShockClip;

    [Header("Эффект взрыва и вспышка света")]
    public GameObject explosionEffectPrefab;
    public float explosionDuration = 1.5f;
    public bool enableExplosionLightFlash = true;
    public Color explosionLightColor = new Color(1f, 0.52f, 0.12f, 1f);
    public float explosionLightIntensity = 4.5f;
    public float explosionLightRange = 6f;

    [Header("3D Звуки фаербола (Spatial Audio)")]
    [Tooltip("Зацикленный звук полета фаербола (свист/гудение огня)")]
    public AudioClip flightLoopClip;
    [Range(0f, 1f)] public float flightVolume = 0.75f;

    [Tooltip("Звук взрыва фаербола при попадании")]
    public AudioClip explosionClip;
    [Range(0f, 1f)] public float explosionVolume = 1f;

    private static readonly RaycastHit[] sphereCastHits = new RaycastHit[12];

    private float lifeTimer;
    private bool hasExploded;
    private Vector3 previousPosition;
    private Vector3 initialPrefabScale = Vector3.one;
    private float runtimeDamage;
    private float runtimeExplosionRadius;
    private float runtimeScaleMultiplier = 1f;

    private Rigidbody rb;
    private SphereCollider sphereCollider;
    private AudioSource flightAudioSource;
    private Hun0FX.HunFXController hunFxController;
    private ParticleSystem[] particleSystems;
    private bool componentsCached;

    private void CacheComponents()
    {
        if (componentsCached) return;
        componentsCached = true;

        initialPrefabScale = transform.localScale;
        if (initialPrefabScale.sqrMagnitude < 0.0001f) initialPrefabScale = Vector3.one;

        rb = GetComponent<Rigidbody>();
        sphereCollider = GetComponent<SphereCollider>();
        if (sphereCollider != null && sphereCastRadius <= 0f)
        {
            sphereCastRadius = sphereCollider.radius * Mathf.Max(transform.lossyScale.x, 0.5f);
        }

        flightAudioSource = GetComponent<AudioSource>();
        if (flightAudioSource == null)
        {
            flightAudioSource = gameObject.AddComponent<AudioSource>();
        }
        ObjectPoolManager.Configure3DAudioSource(flightAudioSource, loop: true, minDistance: 1.2f, maxDistance: 25f);

        hunFxController = GetComponent<Hun0FX.HunFXController>();
        particleSystems = GetComponentsInChildren<ParticleSystem>(true);
    }

    private void Awake()
    {
        CacheComponents();
    }

    private void OnEnable()
    {
        CacheComponents();
        lifeTimer = lifetime;
        hasExploded = false;
        previousPosition = transform.position;
        runtimeDamage = damage;
        runtimeExplosionRadius = baseExplosionRadius;
        runtimeScaleMultiplier = 1f;

        if (hunFxController != null)
        {
            hunFxController.Play();
        }
        else if (particleSystems != null)
        {
            for (int i = 0; i < particleSystems.Length; i++)
            {
                ParticleSystem ps = particleSystems[i];
                if (ps != null)
                {
                    ps.Clear(false);
                    ps.Play(false);
                }
            }
        }

        StartFlightSound();
    }

    private void OnDisable()
    {
        if (flightAudioSource != null && flightAudioSource.isPlaying)
        {
            flightAudioSource.Stop();
        }
        if (componentsCached)
        {
            transform.localScale = initialPrefabScale;
        }
    }

    public void StartFlightSound()
    {
        if (flightAudioSource != null && flightLoopClip != null)
        {
            flightAudioSource.clip = flightLoopClip;
            flightAudioSource.volume = flightVolume;
            flightAudioSource.pitch = Random.Range(0.95f, 1.05f);
            flightAudioSource.loop = true;
            if (!flightAudioSource.isPlaying)
            {
                flightAudioSource.Play();
            }
        }
    }

    /// <summary>
    /// Задает начальную позицию, скорость и параметры заряженного/улучшенного снаряда при выстреле из пула.
    /// </summary>
    public void Launch(Vector3 startPos, Vector3 velocity, float totalDamageMultiplier = 1f, float radiusMultiplier = 1f, float scaleMultiplier = 1f)
    {
        CacheComponents();
        previousPosition = startPos;
        hasExploded = false;
        lifeTimer = lifetime;

        runtimeScaleMultiplier = Mathf.Clamp(scaleMultiplier, 0.8f, 2.5f);
        transform.localScale = initialPrefabScale * runtimeScaleMultiplier;

        runtimeDamage = damage * Mathf.Max(0.1f, totalDamageMultiplier);
        runtimeExplosionRadius = baseExplosionRadius * Mathf.Max(0.5f, radiusMultiplier);

        if (rb != null)
        {
            rb.linearVelocity = velocity;
            rb.angularVelocity = Vector3.zero;
        }

        StartFlightSound();
    }

    private void Update()
    {
        if (hasExploded) return;

        // 1. Непрерывная проверка траектории через SphereCast
        Vector3 currentPosition = transform.position;
        Vector3 displacement = currentPosition - previousPosition;
        float distance = displacement.magnitude;

        if (distance > 0.001f)
        {
            Vector3 direction = displacement / distance;
            float castRadius = sphereCastRadius * Mathf.Lerp(1f, runtimeScaleMultiplier, 0.5f);
            int hitCount = Physics.SphereCastNonAlloc(
                previousPosition,
                castRadius,
                direction,
                sphereCastHits,
                distance,
                hitLayers,
                QueryTriggerInteraction.Collide
            );

            if (hitCount > 0)
            {
                int closestIndex = -1;
                float closestDist = float.MaxValue;

                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = sphereCastHits[i].collider;
                    if (ShouldIgnoreCollider(col)) continue;

                    if (sphereCastHits[i].distance < closestDist)
                    {
                        closestDist = sphereCastHits[i].distance;
                        closestIndex = i;
                    }
                }

                if (closestIndex >= 0)
                {
                    RaycastHit bestHit = sphereCastHits[closestIndex];
                    Vector3 impactPoint = bestHit.point != Vector3.zero ? bestHit.point : currentPosition;
                    Explode(bestHit.collider, impactPoint);
                    return;
                }
            }
        }

        previousPosition = currentPosition;

        // 2. Таймер времени жизни (возврат в ObjectPool вместо Destroy)
        lifeTimer -= Time.deltaTime;
        if (lifeTimer <= 0f)
        {
            Despawn();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (hasExploded || ShouldIgnoreCollider(other)) return;
        Explode(other, transform.position);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (hasExploded || collision == null || ShouldIgnoreCollider(collision.collider)) return;
        Vector3 impactPoint = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        Explode(collision.collider, impactPoint);
    }

    private bool ShouldIgnoreCollider(Collider col)
    {
        if (col == null) return true;

        GameObject hitObj = col.gameObject;

        // Игнорируем сам фаербол и другие снаряды
        if (hitObj == gameObject || col.transform.IsChildOf(transform)) return true;
        if (col.GetComponentInParent<FireballImpact>() != null) return true;

        // Игнорируем слои Ignore Raycast (2) и UI (5)
        int layer = hitObj.layer;
        if (layer == 2 || layer == 5) return true;

        // Игнорируем купол щита игрока
        if (ShieldFollow.IsShieldObject(hitObj)) return true;

        // Игнорируем игрока, камеру, руки и волшебную палочку
        if (hitObj.CompareTag("Player") || hitObj.CompareTag("MainCamera")) return true;
        if (col.GetComponentInParent<VRBase.VRRig>() != null || col.GetComponentInParent<PlayerHealth>() != null) return true;

        return false;
    }

    private void Explode(Collider hitCollider, Vector3 impactPoint)
    {
        if (hasExploded) return;
        hasExploded = true;

        EnemyHealth directEnemy = null;
        BossShieldCrystal directCrystal = null;
        if (hitCollider != null)
        {
            directCrystal = hitCollider.GetComponentInParent<BossShieldCrystal>();
            if (directCrystal == null) directCrystal = hitCollider.GetComponent<BossShieldCrystal>();

            directEnemy = hitCollider.GetComponentInParent<EnemyHealth>();
            if (directEnemy == null) directEnemy = hitCollider.GetComponent<EnemyHealth>();
        }

        if (directCrystal != null)
        {
            directCrystal.TakeDamage(runtimeDamage);
        }

        bool triggeredThermalShock = false;
        Vector3 thermalShockCenter = impactPoint;

        if (directEnemy != null)
        {
            if (directEnemy.IsFrozen)
            {
                triggeredThermalShock = true;
                thermalShockCenter = directEnemy.transform.position;
            }
            directEnemy.TakeDamage(runtimeDamage);
        }

        // Splash damage to Boss Shield Crystals in radius
        float splashRadiusSqr = runtimeExplosionRadius * runtimeExplosionRadius;
        List<BossShieldCrystal> crystals = BossShieldCrystal.ActiveCrystals;
        for (int c = crystals.Count - 1; c >= 0; c--)
        {
            if (c >= crystals.Count) continue;
            BossShieldCrystal crystal = crystals[c];
            if (crystal == null || crystal == directCrystal || !crystal.gameObject.activeInHierarchy) continue;

            if ((crystal.transform.position - impactPoint).sqrMagnitude <= splashRadiusSqr + 1.5f)
            {
                crystal.TakeDamage(runtimeDamage * 0.85f);
            }
        }

        // Поражение врагов в радиусе взрыва фаербола (учитывает прокачку радиуса, зарядку и высоту летающих драконов)
        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            EnemyHealth other = enemies[i];
            if (other == null || other == directEnemy || !other.gameObject.activeInHierarchy) continue;

            float dSqr = (other.GetAimCenter() - impactPoint).sqrMagnitude;
            if (dSqr <= splashRadiusSqr + (other.isFlyingEnemy ? 2.5f : 0f))
            {
                if (other.IsFrozen && !triggeredThermalShock)
                {
                    triggeredThermalShock = true;
                    thermalShockCenter = other.transform.position;
                }
                other.TakeDamage(runtimeDamage * 0.75f);
            }
        }

        // ЭЛЕМЕНТАЛЬНОЕ КОМБО: Заморозка + Фаербол = Термический шок (взрыв паром в радиусе 3 м)
        if (triggeredThermalShock)
        {
            TriggerThermalShockCombo(thermalShockCenter);
        }

        // 1. Спавним VFX взрыва через ObjectPool
        if (explosionEffectPrefab != null)
        {
            GameObject vfx = ObjectPoolManager.SpawnWithTimeout(explosionEffectPrefab, impactPoint, Quaternion.identity, explosionDuration);
            if (vfx != null)
            {
                vfx.transform.localScale = Vector3.one * runtimeScaleMultiplier;
            }
        }

        // 2. Спавним динамическую вспышку Point Light с быстрым затуханием
        if (enableExplosionLightFlash)
        {
            ObjectPoolManager.SpawnLightFlash(
                impactPoint + Vector3.up * 0.25f,
                explosionLightColor,
                explosionLightIntensity * runtimeScaleMultiplier,
                explosionLightRange * runtimeScaleMultiplier,
                0.35f
            );
        }

        // 3. Проигрываем 3D-звук взрыва в точке удара
        if (explosionClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(
                explosionClip,
                impactPoint,
                explosionVolume,
                Random.Range(0.92f, 1.08f),
                minDistance: 2.5f,
                maxDistance: 35f
            );
        }

        Despawn();
    }

    /// <summary>
    /// Комбо «Термический шок» (Заморозка + Фаербол): взрыв горячего пара, наносящий урон всем врагам в радиусе 3 метров.
    /// </summary>
    private void TriggerThermalShockCombo(Vector3 center)
    {
        ObjectPoolManager.SpawnSteamExplosionEffect(center, thermalShockRadius);

        AudioClip steamClip = thermalShockClip != null ? thermalShockClip : explosionClip;
        if (steamClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(steamClip, center + Vector3.up * 1.0f, 1.0f, 1.18f, 2.5f, 35f);
        }

        float radiusSqr = thermalShockRadius * thermalShockRadius;
        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            EnemyHealth enemy = enemies[i];
            if (enemy == null || !enemy.gameObject.activeInHierarchy) continue;

            if ((enemy.transform.position - center).sqrMagnitude <= radiusSqr)
            {
                enemy.TakeDamage(thermalShockBonusDamage);
            }
        }
    }

    private void Despawn()
    {
        if (flightAudioSource != null && flightAudioSource.isPlaying)
        {
            flightAudioSource.Stop();
        }

        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        ObjectPoolManager.Release(gameObject);
    }
}
