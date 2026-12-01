using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Homing Arcane Missile bolt fired from the Right Hand (Right B Button).
/// Smoothly tracks the nearest living enemy (ground Orcs, flying Dragons, or Boss Shield Crystals)
/// in 3D space, respects Time.timeScale == 0 pause, and deals damage on impact.
/// </summary>
public class ArcaneMissile : MonoBehaviour
{
    public static readonly List<ArcaneMissile> ActiveMissiles = new List<ArcaneMissile>(32);

    private float damage = 20f;
    private float speed = 17.5f;
    private float turnRateDeg = 320f;
    private float lifetime = 4.5f;
    private float homingDelay = 0.08f;
    private Vector3 velocity;
    private EnemyHealth lockedEnemy;
    private BossShieldCrystal lockedCrystal;
    private AudioClip impactClip;

    private static Material sharedBoltMat;
    private static Material sharedTrailMat;

    public static void Spawn(Vector3 startPos, Vector3 initialDir, float dmg, float boltSpeed, AudioClip hitClip, EnemyHealth preferredTarget = null)
    {
        GameObject go = new GameObject("ArcaneMissileBolt");
        go.layer = 2; // Ignore Raycast
        go.transform.SetPositionAndRotation(startPos, Quaternion.LookRotation(initialDir.sqrMagnitude > 0.001f ? initialDir : Vector3.forward));

        ArcaneMissile bolt = go.AddComponent<ArcaneMissile>();
        bolt.Initialize(initialDir, dmg, boltSpeed, hitClip, preferredTarget);
    }

    public static void ClearAllActive()
    {
        for (int i = ActiveMissiles.Count - 1; i >= 0; i--)
        {
            if (ActiveMissiles[i] != null)
            {
                Destroy(ActiveMissiles[i].gameObject);
            }
        }
        ActiveMissiles.Clear();
    }

    private void OnEnable()
    {
        if (!ActiveMissiles.Contains(this))
            ActiveMissiles.Add(this);
    }

    private void OnDisable()
    {
        ActiveMissiles.Remove(this);
    }

    private void Initialize(Vector3 initialDir, float dmg, float boltSpeed, AudioClip hitClip, EnemyHealth preferredTarget)
    {
        damage = dmg;
        speed = boltSpeed;
        impactClip = hitClip;
        lockedEnemy = preferredTarget;
        velocity = (initialDir.sqrMagnitude > 0.001f ? initialDir.normalized : Vector3.forward) * speed;

        BuildVisual();
    }

    private void BuildVisual()
    {
        Color violetCyan = new Color(0.58f, 0.42f, 1.0f, 1f);
        Color cyanGlow = new Color(0.28f, 0.88f, 1.0f, 1f);

        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "BoltCore";
        core.layer = 2;
        core.transform.SetParent(transform, false);
        core.transform.localScale = new Vector3(0.14f, 0.14f, 0.30f);
        Collider col = core.GetComponent<Collider>();
        if (col != null) Destroy(col);

        if (sharedBoltMat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            sharedBoltMat = new Material(sh);
            sharedBoltMat.color = cyanGlow;
            if (sharedBoltMat.HasProperty("_BaseColor")) sharedBoltMat.SetColor("_BaseColor", cyanGlow);
        }

        Renderer rend = core.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.sharedMaterial = sharedBoltMat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }

        TrailRenderer trail = gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.24f;
        trail.startWidth = 0.11f;
        trail.endWidth = 0.01f;
        trail.startColor = cyanGlow;
        trail.endColor = new Color(violetCyan.r, violetCyan.g, violetCyan.b, 0f);
        if (sharedTrailMat == null)
        {
            sharedTrailMat = ObjectPoolManager.GetAdditiveParticleMaterial();
        }
        trail.sharedMaterial = sharedTrailMat;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;

        GameObject lightGo = new GameObject("BoltLight");
        lightGo.transform.SetParent(transform, false);
        Light l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = violetCyan;
        l.intensity = 2.6f;
        l.range = 3.2f;
        l.shadows = LightShadows.None;
    }

    private void Update()
    {
        if (!GameProgressionManager.IsGameActive)
        {
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return; // Pause-safe (Time.timeScale == 0)

        lifetime -= dt;
        if (lifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        if (homingDelay > 0f)
        {
            homingDelay -= dt;
        }
        else
        {
            UpdateHomingSteering(dt);
        }

        Vector3 prevPos = transform.position;
        Vector3 nextPos = prevPos + velocity * dt;
        transform.position = nextPos;
        if (velocity.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.LookRotation(velocity.normalized);
        }

        // 1. Direct proximity hit against Boss Shield Crystals
        List<BossShieldCrystal> crystals = BossShieldCrystal.ActiveCrystals;
        for (int i = crystals.Count - 1; i >= 0; i--)
        {
            BossShieldCrystal c = crystals[i];
            if (c == null || !c.gameObject.activeInHierarchy) continue;
            if ((c.transform.position - nextPos).sqrMagnitude <= 1.25f * 1.25f)
            {
                c.TakeDamage(damage);
                SpawnImpact(nextPos);
                Destroy(gameObject);
                return;
            }
        }

        // 2. Direct proximity hit against living Orcs & Flying Dragons
        List<EnemyHealth> enemies = EnemyHealth.ActiveEnemies;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            EnemyHealth enemy = enemies[i];
            if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy) continue;

            float hitRad = enemy.isFlyingEnemy ? 2.1f : 1.15f;
            if ((enemy.GetAimCenter() - nextPos).sqrMagnitude <= hitRad * hitRad)
            {
                enemy.TakeDamage(damage);
                SpawnImpact(nextPos);
                Destroy(gameObject);
                return;
            }
        }

        // 3. Environment hit check
        Vector3 step = nextPos - prevPos;
        float dist = step.magnitude;
        if (dist > 0.001f && Physics.Raycast(prevPos, step / dist, out RaycastHit hit, dist + 0.15f, ~(1 << 2)))
        {
            if (hit.collider.CompareTag("Player") || hit.collider.CompareTag("Shield")) return;

            BossShieldCrystal hitCrystal = hit.collider.GetComponentInParent<BossShieldCrystal>();
            if (hitCrystal != null)
            {
                hitCrystal.TakeDamage(damage);
                SpawnImpact(hit.point);
                Destroy(gameObject);
                return;
            }

            EnemyHealth hitEnemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (hitEnemy != null && !hitEnemy.IsDead)
            {
                hitEnemy.TakeDamage(damage);
                SpawnImpact(hit.point);
                Destroy(gameObject);
                return;
            }

            SpawnImpact(hit.point);
            Destroy(gameObject);
        }
    }

    private void UpdateHomingSteering(float dt)
    {
        Vector3? targetPos = null;

        // Prioritize Boss Shield Crystals if active
        if (lockedCrystal != null && lockedCrystal.gameObject.activeInHierarchy)
        {
            targetPos = lockedCrystal.transform.position;
        }
        else if (BossShieldCrystal.ActiveCrystals.Count > 0)
        {
            lockedCrystal = FindNearestCrystal();
            if (lockedCrystal != null) targetPos = lockedCrystal.transform.position;
        }

        if (!targetPos.HasValue)
        {
            if (lockedEnemy == null || lockedEnemy.IsDead || !lockedEnemy.gameObject.activeInHierarchy)
            {
                lockedEnemy = FindNearestEnemy();
            }
            if (lockedEnemy != null)
            {
                targetPos = lockedEnemy.GetAimCenter();
            }
        }

        if (targetPos.HasValue)
        {
            Vector3 desiredDir = (targetPos.Value - transform.position).normalized;
            Vector3 currentDir = velocity.normalized;
            Vector3 newDir = Vector3.RotateTowards(currentDir, desiredDir, turnRateDeg * Mathf.Deg2Rad * dt, 0f);
            velocity = newDir * speed;
        }
    }

    private BossShieldCrystal FindNearestCrystal()
    {
        BossShieldCrystal best = null;
        float bestSqr = 45f * 45f;
        List<BossShieldCrystal> list = BossShieldCrystal.ActiveCrystals;
        for (int i = 0; i < list.Count; i++)
        {
            BossShieldCrystal c = list[i];
            if (c == null || !c.gameObject.activeInHierarchy) continue;
            float d = (c.transform.position - transform.position).sqrMagnitude;
            if (d < bestSqr)
            {
                bestSqr = d;
                best = c;
            }
        }
        return best;
    }

    private EnemyHealth FindNearestEnemy()
    {
        EnemyHealth best = null;
        float bestSqr = 45f * 45f;
        List<EnemyHealth> list = EnemyHealth.ActiveEnemies;
        for (int i = 0; i < list.Count; i++)
        {
            EnemyHealth e = list[i];
            if (e == null || e.IsDead || !e.gameObject.activeInHierarchy) continue;
            float d = (e.GetAimCenter() - transform.position).sqrMagnitude;
            if (d < bestSqr)
            {
                bestSqr = d;
                best = e;
            }
        }
        return best;
    }

    private void SpawnImpact(Vector3 pos)
    {
        ObjectPoolManager.SpawnLightFlash(pos, new Color(0.55f, 0.45f, 1.0f, 1f), 4.0f, 4.5f, 0.22f);
        if (impactClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(impactClip, pos, 0.75f, Random.Range(1.05f, 1.25f), 1.5f, 25f);
        }
    }
}
