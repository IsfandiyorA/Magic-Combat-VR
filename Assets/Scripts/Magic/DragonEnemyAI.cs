using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// AI controller for Inferno Arena Dragons ("Dragon for Boss Monster : HP"):
/// 1. Usurper: Flying (2.5-5.5m), Fireballs.
/// 2. TerrorBringer: Flying (2.5-5.5m), Poison globs (3s DoT).
/// 3. SoulEater: Flying (2.5-5.5m), Water spheres.
/// 4. Nightmare: Wingless ground dragon (Walk/Run), hurls Inferno World rocks/boulders.
/// Also drives the 15-kill Mini-Boss (1.4x, 350 HP) and 50-kill Inferno Overlord Boss (2.4x, 1000 HP, all 4 elements + 3 shield crystals at 50% HP).
/// </summary>
public class DragonEnemyAI : MonoBehaviour
{
    public enum DragonKind
    {
        Usurper = 0,        // Flying - Fire
        TerrorBringer = 1,  // Flying - Poison
        SoulEater = 2,      // Flying - Water
        Nightmare = 3       // Wingless Ground - Boulders
    }

    public DragonKind dragonKind = DragonKind.Usurper;
    public bool isMiniBoss = false;
    public bool isOverlordBoss = false;

    [Header("Movement & Combat")]
    public float flyMinHeight = 2.5f;
    public float flyMaxHeight = 5.5f;
    public float preferredDistance = 12.5f;
    public float moveSpeed = 4.2f;
    public float attackInterval = 3.2f;
    public float projectileSpeed = 14.0f;
    public float projectileDamage = 14f;

    [Header("Runtime Prefabs & Audio (Assigned by EnemySpawner)")]
    public GameObject boulderPrefab;
    public GameObject shieldCrystalPrefab;
    public AudioClip fireCastClip;
    public AudioClip poisonCastClip;
    public AudioClip waterCastClip;
    public AudioClip boulderThrowClip;
    public AudioClip bossRoarClip;
    public AudioClip crystalBreakClip;

    private Animator anim;
    private EnemyHealth health;
    private Transform playerHead;
    private float targetAltitude;
    private float orbitDirection = 1f;
    private float nextAttackTime;
    private float hoverSeed;
    private int overlordElementCycle = 0;
    private bool crystalsSummoned = false;
    private readonly List<BossShieldCrystal> activeBossCrystals = new List<BossShieldCrystal>(3);
    private string currentAnimState = "";
    private float stunTimer = 0f;
    private float knockbackTimer = 0f;
    private Vector3 knockbackVelocity = Vector3.zero;

    public void ApplyKnockbackAndStun(Vector3 pushDirection, float distance, float stunDuration)
    {
        if (health != null && health.IsDead) return;

        bool isGround = (dragonKind == DragonKind.Nightmare && !isOverlordBoss);
        if (isGround) pushDirection.y = 0f;
        if (pushDirection.sqrMagnitude < 0.001f) pushDirection = -transform.forward;
        else pushDirection.Normalize();

        float pushDuration = 0.22f;
        knockbackTimer = pushDuration;
        knockbackVelocity = pushDirection * (distance / pushDuration);
        stunTimer = Mathf.Max(stunTimer, stunDuration);
        nextAttackTime = Mathf.Max(nextAttackTime, Time.time + stunDuration + 0.4f);

        PlayAnimSafe("Get Hit", forceRestart: true);
    }

    public void ConfigureDragon(
        DragonKind kind,
        bool miniBoss,
        bool overlordBoss,
        GameObject rockPrefab,
        GameObject crystalPrefab,
        AudioClip fireClip,
        AudioClip poisonClip,
        AudioClip waterClip,
        AudioClip rockClip,
        AudioClip roarClip,
        AudioClip shatterClip)
    {
        dragonKind = kind;
        isMiniBoss = miniBoss;
        isOverlordBoss = overlordBoss;

        boulderPrefab = rockPrefab;
        shieldCrystalPrefab = crystalPrefab;
        fireCastClip = fireClip;
        poisonCastClip = poisonClip;
        waterCastClip = waterClip;
        boulderThrowClip = rockClip;
        bossRoarClip = roarClip;
        crystalBreakClip = shatterClip;

        anim = GetComponentInChildren<Animator>();
        health = GetComponent<EnemyHealth>();
        if (health == null) health = gameObject.AddComponent<EnemyHealth>();

        EnsureHitCollider();

        // Prevent SkinnedMeshRenderer frustum culling during Fly animations
        SkinnedMeshRenderer[] skinnedRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skinnedRenderers.Length; i++)
        {
            if (skinnedRenderers[i] != null)
            {
                skinnedRenderers[i].updateWhenOffscreen = true;
            }
        }

        // Disable wing meshes/bones on Nightmare so it is a wingless ground dragon
        if (dragonKind == DragonKind.Nightmare && !isOverlordBoss)
        {
            DisableWingVisuals();
        }

        hoverSeed = Random.Range(0f, 100f);
        orbitDirection = Random.value > 0.5f ? 1f : -1f;
        targetAltitude = Random.Range(flyMinHeight, flyMaxHeight);

        if (isOverlordBoss)
        {
            transform.localScale = Vector3.one * 2.4f;
            preferredDistance = 16.5f;
            attackInterval = 2.3f;
            projectileDamage = 20f;
            targetAltitude = 4.6f;
            health.ConfigureCustomDragonStats(1000f, isBossFlag: true, expVal: 120, isFlying: true);
        }
        else if (isMiniBoss)
        {
            transform.localScale = Vector3.one * 1.4f;
            preferredDistance = 13.5f;
            attackInterval = 2.6f;
            projectileDamage = 18f;
            health.ConfigureCustomDragonStats(350f, isBossFlag: true, expVal: 60, isFlying: dragonKind != DragonKind.Nightmare);
        }
        else
        {
            float baseScale = dragonKind == DragonKind.Nightmare ? 0.85f : 0.78f;
            transform.localScale = Vector3.one * baseScale;
            preferredDistance = dragonKind == DragonKind.Nightmare ? 8.5f : 12.0f;
            attackInterval = 3.4f;
            projectileDamage = 12f;
            health.ConfigureCustomDragonStats(110f, isBossFlag: false, expVal: 25, isFlying: dragonKind != DragonKind.Nightmare);
        }

        crystalsSummoned = false;
        ClearOwnCrystals();
        nextAttackTime = Time.time + Random.Range(1.5f, 2.8f);
        currentAnimState = "";

        if (dragonKind == DragonKind.Nightmare && !isOverlordBoss)
        {
            PlayAnimSafe("Walk");
        }
        else
        {
            PlayAnimSafe("Fly Float");
        }
    }

    private void EnsureHitCollider()
    {
        if (GetComponent<Collider>() == null)
        {
            SphereCollider col = gameObject.AddComponent<SphereCollider>();
            col.center = new Vector3(0f, 1.5f, 0f);
            col.radius = 2.2f;
        }
    }

    private void DisableWingVisuals()
    {
        // Hide any child renderer or mesh containing "Wing" and collapse wing bones if present
        Transform[] allTransforms = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            Transform t = allTransforms[i];
            if (t == null) continue;
            string lower = t.name.ToLowerInvariant();
            if (lower.Contains("wing"))
            {
                Renderer r = t.GetComponent<Renderer>();
                if (r != null) r.enabled = false;
                t.localScale = Vector3.zero;
            }
        }
    }

    private void OnDisable()
    {
        ClearOwnCrystals();
        if (health != null)
        {
            health.isShieldedByCrystals = false;
        }
    }

    private void ClearOwnCrystals()
    {
        for (int i = activeBossCrystals.Count - 1; i >= 0; i--)
        {
            if (activeBossCrystals[i] != null)
            {
                Destroy(activeBossCrystals[i].gameObject);
            }
        }
        activeBossCrystals.Clear();
    }

    private void Update()
    {
        if (!GameProgressionManager.IsGameActive || GameProgressionManager.IsUpgradeMenuOpen) return;
        if (health != null && health.IsDead) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (playerHead == null && Camera.main != null)
        {
            playerHead = Camera.main.transform;
        }
        if (playerHead == null) return;

        // Frozen dragons pause movement and animations
        if (health != null && health.IsFrozen)
        {
            if (anim != null) anim.speed = 0f;
            return;
        }
        if (anim != null && anim.speed == 0f) anim.speed = 1f;

        // Wind Shockwave knockback & stun
        if (knockbackTimer > 0f)
        {
            knockbackTimer -= dt;
            Vector3 nextPos = transform.position + knockbackVelocity * dt;
            if (dragonKind == DragonKind.Nightmare && !isOverlordBoss) nextPos.y = 0f;
            transform.position = nextPos;
        }

        if (stunTimer > 0f)
        {
            stunTimer -= dt;
            return;
        }

        // Overlord Boss 50% HP phase: summon 3 protective crystals
        if (isOverlordBoss && !crystalsSummoned && health != null && health.HealthNormalized <= 0.5f)
        {
            SummonOverlordShieldCrystals();
        }

        float diffSpeed = GameProgressionManager.Instance != null ? GameProgressionManager.Instance.DifficultySpeedMultiplier : 1f;
        float speed = moveSpeed * diffSpeed;

        bool isGroundDragon = (dragonKind == DragonKind.Nightmare && !isOverlordBoss);
        if (isGroundDragon)
        {
            UpdateGroundDragonMovement(dt, speed);
        }
        else
        {
            UpdateFlyingDragonMovement(dt, speed);
        }

        // Ranged elemental attacks
        if (Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + attackInterval * Random.Range(0.85f, 1.15f);
            PerformRangedAttack();
        }
    }

    private void UpdateFlyingDragonMovement(float dt, float speed)
    {
        Vector3 playerPos = playerHead.position;
        Vector3 toDragon = transform.position - playerPos;
        toDragon.y = 0f;
        float horizDist = toDragon.magnitude;
        Vector3 radialDir = horizDist > 0.1f ? toDragon / horizDist : Vector3.forward;

        // Orbit sideways + maintain preferred distance
        Vector3 tangent = Vector3.Cross(Vector3.up, radialDir) * orbitDirection;
        float radialAdjust = 0f;
        if (horizDist > preferredDistance + 2.0f) radialAdjust = -1.0f;
        else if (horizDist < preferredDistance - 2.0f) radialAdjust = 0.8f;

        Vector3 moveDir = (tangent * 0.85f + radialDir * radialAdjust).normalized;
        Vector3 pos = transform.position + moveDir * (speed * dt);

        float bob = Mathf.Sin(Time.time * 1.6f + hoverSeed) * 0.55f;
        float desiredY = Mathf.Clamp(targetAltitude + bob, flyMinHeight, flyMaxHeight + (isOverlordBoss ? 1.5f : 0f));
        pos.y = Mathf.Lerp(pos.y, desiredY, dt * 2.5f);
        transform.position = pos;

        // Face player
        Vector3 lookDir = playerPos - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir.normalized), dt * 4.5f);
        }

        PlayAnimSafe(horizDist > preferredDistance + 3f ? "Fly Forward" : "Fly Float");
    }

    private void UpdateGroundDragonMovement(float dt, float speed)
    {
        Vector3 playerFlat = new Vector3(playerHead.position.x, 0f, playerHead.position.z);
        Vector3 myFlat = new Vector3(transform.position.x, 0f, transform.position.z);
        Vector3 toPlayer = playerFlat - myFlat;
        float dist = toPlayer.magnitude;

        if (dist > 0.05f)
        {
            Quaternion targetRot = Quaternion.LookRotation(toPlayer.normalized);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 5.5f);
        }

        if (dist > preferredDistance)
        {
            Vector3 nextPos = transform.position + toPlayer.normalized * (speed * dt);
            nextPos.y = 0f;
            transform.position = nextPos;
            PlayAnimSafe(dist > preferredDistance + 5f ? "Run" : "Walk");
        }
        else
        {
            Vector3 nextPos = transform.position;
            nextPos.y = 0f;
            transform.position = nextPos;
            PlayAnimSafe("Idle");
        }
    }

    private void PerformRangedAttack()
    {
        DragonProjectile.ElementType elem;
        AudioClip castClip;

        if (isOverlordBoss)
        {
            elem = (DragonProjectile.ElementType)(overlordElementCycle % 4);
            overlordElementCycle++;
        }
        else
        {
            elem = dragonKind switch
            {
                DragonKind.Usurper => DragonProjectile.ElementType.Fire,
                DragonKind.TerrorBringer => DragonProjectile.ElementType.Poison,
                DragonKind.SoulEater => DragonProjectile.ElementType.Water,
                _ => DragonProjectile.ElementType.Boulder
            };
        }

        castClip = elem switch
        {
            DragonProjectile.ElementType.Fire => fireCastClip,
            DragonProjectile.ElementType.Poison => poisonCastClip,
            DragonProjectile.ElementType.Water => waterCastClip,
            _ => boulderThrowClip
        };

        // Play matching attack animation for the dragon controller
        if (dragonKind == DragonKind.Nightmare && !isOverlordBoss)
        {
            PlayAnimSafe("Basic Attack", forceRestart: true);
        }
        else if (dragonKind == DragonKind.SoulEater)
        {
            PlayAnimSafe("Fly Fireball Shoot", forceRestart: true);
        }
        else
        {
            PlayAnimSafe("Fly Flame Attack", forceRestart: true);
        }

        Vector3 mouthPos = transform.position + transform.forward * (1.8f * transform.localScale.x) + Vector3.up * (1.6f * transform.localScale.y);
        Vector3 aimTarget = playerHead.position - Vector3.up * 0.15f;

        DragonProjectile.Spawn(
            elem,
            mouthPos,
            aimTarget,
            projectileSpeed,
            projectileDamage,
            boulderPrefab,
            castClip,
            castClip
        );
    }

    private void SummonOverlordShieldCrystals()
    {
        crystalsSummoned = true;
        if (health != null) health.isShieldedByCrystals = true;

        if (bossRoarClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(bossRoarClip, transform.position + Vector3.up * 2f, 1.0f, 0.80f, 4f, 60f);
        }

        if (GameProgressionManager.Instance != null)
        {
            GameProgressionManager.Instance.ShowEventBanner("DESTROY THE 3 SHIELD CRYSTALS!", new Color(0.25f, 0.92f, 1f, 1f), 4.5f);
        }

        ClearOwnCrystals();
        for (int i = 0; i < 3; i++)
        {
            float angle = i * 120f;
            BossShieldCrystal c = BossShieldCrystal.Spawn(
                transform,
                angle,
                shieldCrystalPrefab,
                crystalBreakClip,
                OnShieldCrystalDestroyed
            );
            activeBossCrystals.Add(c);
        }
    }

    private void OnShieldCrystalDestroyed(BossShieldCrystal crystal)
    {
        activeBossCrystals.Remove(crystal);
        if (activeBossCrystals.Count == 0 && health != null)
        {
            health.isShieldedByCrystals = false;
            if (GameProgressionManager.Instance != null)
            {
                GameProgressionManager.Instance.ShowEventBanner("BOSS SHIELD BROKEN! ATTACK!", new Color(1f, 0.75f, 0.2f, 1f), 3.5f);
            }
        }
    }

    private void PlayAnimSafe(string stateName, bool forceRestart = false)
    {
        if (anim == null || string.IsNullOrEmpty(stateName)) return;
        if (!forceRestart && currentAnimState == stateName) return;

        int hash = Animator.StringToHash(stateName);
        if (anim.HasState(0, hash))
        {
            currentAnimState = stateName;
            anim.CrossFade(hash, 0.15f, 0);
        }
    }
}
