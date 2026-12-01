using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

public class EnemySpawner : MonoBehaviour
{
    [Header("Forest Arena Settings (Melee Orcs)")]
    public GameObject enemyPrefab;
    [Tooltip("Forest Boss Prefab (Orc_Boss_Combined3, 500 HP)")]
    public GameObject bossPrefab;
    [Tooltip("Kills required for Forest Boss (default 15)")]
    public int killsToSpawnBoss = 15;
    public float spawnInterval = 4f;
    public int maxEnemies = 8;

    [Header("Inferno Arena Settings (Dragons)")]
    public GameObject dragonUsurperPrefab;       // Flying - Fire
    public GameObject dragonTerrorBringerPrefab; // Flying - Poison (3s DoT)
    public GameObject dragonSoulEaterPrefab;     // Flying - Water
    public GameObject dragonNightmarePrefab;     // Wingless Ground - Boulders
    public GameObject infernoBoulderPrefab;      // Stone_001 from Inferno World Free
    public GameObject bossShieldCrystalPrefab;   // Gem_002 from Inferno World Free
    public GameObject smokeDespawnVfxPrefab;     // FX_Smoke_Medium from Inferno World Free

    [Tooltip("Kills in Inferno Arena to trigger Mini-Boss Dragon (1.4x, 350 HP)")]
    public int infernoMiniBossKills = 15;
    [Tooltip("Kills in Inferno Arena to trigger The Inferno Overlord Boss Event (2.4x, 1000 HP)")]
    public int infernoOverlordBossKills = 50;
    public int maxDragons = 5;

    [Header("3D Audio Clips (Boss & Dragon Attacks)")]
    public AudioClip bossSpawnClip;
    public AudioClip dragonFireClip;
    public AudioClip dragonPoisonClip;
    public AudioClip dragonWaterClip;
    public AudioClip boulderThrowClip;
    public AudioClip dragonBossRoarClip;
    public AudioClip crystalBreakClip;

    [Header("Player & Safe Zone")]
    public Transform playerTransform;
    public float minDistanceFromPlayer = 7f;

    [Header("Forest Spawn Area")]
    public Vector3 areaCenter = Vector3.zero;
    public Vector3 areaSize = new Vector3(40f, 0f, 40f);

    [Header("Terrain Physics")]
    public LayerMask terrainLayer;

    private readonly List<GameObject> activeEnemies = new List<GameObject>(16);
    private float timer = 0f;
    private int lastBossSpawnKillCount = 0;
    private bool miniBossSpawned = false;
    private bool overlordEventActive = false;

    void Start()
    {
        if (playerTransform == null)
        {
            if (Camera.main != null)
            {
                playerTransform = Camera.main.transform;
            }
            else
            {
                GameObject playerObj = GameObject.FindWithTag("Player");
                if (playerObj != null) playerTransform = playerObj.transform;
            }
        }

        // Self-healing: if a serialized prefab reference accidentally points to a child bone, resolve to the prefab root
        if (dragonUsurperPrefab != null) dragonUsurperPrefab = dragonUsurperPrefab.transform.root.gameObject;
        if (dragonTerrorBringerPrefab != null) dragonTerrorBringerPrefab = dragonTerrorBringerPrefab.transform.root.gameObject;
        if (dragonSoulEaterPrefab != null) dragonSoulEaterPrefab = dragonSoulEaterPrefab.transform.root.gameObject;
        if (dragonNightmarePrefab != null) dragonNightmarePrefab = dragonNightmarePrefab.transform.root.gameObject;

        if (enemyPrefab != null && maxEnemies > 0)
        {
            ObjectPoolManager.Prewarm(enemyPrefab, maxEnemies);
        }
        if (bossPrefab != null)
        {
            ObjectPoolManager.Prewarm(bossPrefab, 1);
        }
    }

    public void ResetSpawnerForNewRun()
    {
        timer = 0f;
        lastBossSpawnKillCount = 0;
        miniBossSpawned = false;
        overlordEventActive = false;
        activeEnemies.Clear();

        DragonProjectile.ClearAllActive();
        BossShieldCrystal.ClearAllActive();
        if (ArenaManager.Instance != null)
        {
            ArenaManager.Instance.SetBossEventDarkSky(false);
        }
    }

    public void NotifyEnemyKilled(int totalKills)
    {
        bool isInferno = ArenaManager.Instance != null && ArenaManager.Instance.IsInfernoArena;

        if (!isInferno)
        {
            // Forest Arena: Orc Boss every killsToSpawnBoss kills
            int threshold = Mathf.Max(1, killsToSpawnBoss);
            if (totalKills > 0 && totalKills % threshold == 0 && totalKills != lastBossSpawnKillCount)
            {
                lastBossSpawnKillCount = totalKills;
                SpawnForestBossOrc();
            }
            return;
        }

        // Inferno Arena Progression:
        // 1. At infernoMiniBossKills (15): Mini-Boss Dragon (1.4x, 350 HP)
        if (!miniBossSpawned && totalKills >= Mathf.Max(1, infernoMiniBossKills) && totalKills < Mathf.Max(2, infernoOverlordBossKills))
        {
            miniBossSpawned = true;
            SpawnInfernoMiniBoss();
        }

        // 2. At infernoOverlordBossKills (50): Boss Event - The Inferno Overlord (2.4x, 1000 HP)
        if (!overlordEventActive && totalKills >= Mathf.Max(2, infernoOverlordBossKills))
        {
            TriggerInfernoOverlordBossEvent();
        }
    }

    void Update()
    {
        if (!GameProgressionManager.IsGameActive || GameProgressionManager.IsUpgradeMenuOpen)
        {
            return;
        }

        for (int i = activeEnemies.Count - 1; i >= 0; i--)
        {
            GameObject enemy = activeEnemies[i];
            if (enemy == null || !enemy.activeInHierarchy)
            {
                activeEnemies.RemoveAt(i);
            }
        }

        // During the 50-kill Overlord Boss Event in Inferno Arena, regular dragon spawning stops
        bool isInferno = ArenaManager.Instance != null && ArenaManager.Instance.IsInfernoArena;
        if (isInferno && overlordEventActive)
        {
            return;
        }

        timer += Time.deltaTime;
        int cap = isInferno ? maxDragons : maxEnemies;

        if (timer >= spawnInterval && activeEnemies.Count < cap)
        {
            timer = 0f;
            if (isInferno)
            {
                SpawnRandomInfernoDragon();
            }
            else
            {
                SpawnForestOrcFromPrefab(enemyPrefab, isBossSpawn: false);
            }
        }
    }

    // =========================================================================
    // FOREST ARENA SPAWNING (ORCS)
    // =========================================================================

    public void SpawnForestBossOrc()
    {
        GameObject prefabToUse = bossPrefab != null ? bossPrefab : enemyPrefab;
        SpawnForestOrcFromPrefab(prefabToUse, isBossSpawn: true);
    }

    private void SpawnForestOrcFromPrefab(GameObject prefab, bool isBossSpawn)
    {
        if (prefab == null)
        {
            Debug.LogWarning("Enemy Prefab is not assigned in EnemySpawner!");
            return;
        }

        if (!TryFindValidForestSpawnPoint(out Vector3 validSpawnPoint))
        {
            return;
        }

        GameObject newEnemy = ObjectPoolManager.Spawn(prefab, validSpawnPoint, Quaternion.identity);
        if (newEnemy == null) return;

        EnemyHealth eh = newEnemy.GetComponent<EnemyHealth>();
        if (eh == null) eh = newEnemy.AddComponent<EnemyHealth>();
        eh.isFlyingEnemy = false;

        if (isBossSpawn)
        {
            eh.ConfigureAsBoss(500f, 30f, 1.45f);
            ObjectPoolManager.SpawnLightFlash(validSpawnPoint + Vector3.up * 1.5f, new Color(1f, 0.45f, 0.1f, 1f), 6.0f, 9.0f, 0.8f);

            AudioClip clip = bossSpawnClip != null
                ? bossSpawnClip
                : (GameProgressionManager.Instance != null ? GameProgressionManager.Instance.bossSpawnClip : null);
            if (clip != null)
            {
                ObjectPoolManager.Play3DSoundAtPoint(clip, validSpawnPoint + Vector3.up * 1.5f, 1.0f, 0.88f, 3.0f, 45f);
            }
        }
        else if (prefab == enemyPrefab && !eh.isBoss)
        {
            newEnemy.transform.localScale = Vector3.one;
        }

        NavMeshAgent agent = newEnemy.GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.Warp(validSpawnPoint);
            agent.isStopped = false;
        }

        activeEnemies.Add(newEnemy);
    }

    private bool TryFindValidForestSpawnPoint(out Vector3 validSpawnPoint)
    {
        validSpawnPoint = Vector3.zero;
        float minDistSqr = minDistanceFromPlayer * minDistanceFromPlayer;

        for (int i = 0; i < 20; i++)
        {
            Vector3 currentCenter = transform.position + areaCenter;
            float randomX = Random.Range(currentCenter.x - areaSize.x / 2f, currentCenter.x + areaSize.x / 2f);
            float randomZ = Random.Range(currentCenter.z - areaSize.z / 2f, currentCenter.z + areaSize.z / 2f);

            Vector3 rayOrigin = new Vector3(randomX, currentCenter.y + 100f, randomZ);

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 200f, terrainLayer))
            {
                if (hit.collider is TerrainCollider || hit.collider.GetComponent<Terrain>() != null)
                {
                    Vector3 potentialPoint = hit.point;
                    if (playerTransform != null && (potentialPoint - playerTransform.position).sqrMagnitude < minDistSqr)
                    {
                        continue;
                    }

                    validSpawnPoint = potentialPoint;
                    return true;
                }
            }
        }

        return false;
    }

    // =========================================================================
    // INFERNO ARENA SPAWNING (4 DRAGONS + MINI-BOSS AT 15 + OVERLORD AT 50)
    // =========================================================================

    private void SpawnRandomInfernoDragon()
    {
        DragonEnemyAI.DragonKind kind = (DragonEnemyAI.DragonKind)Random.Range(0, 4);
        SpawnDragonOfKind(kind, isMiniBoss: false, isOverlordBoss: false);
    }

    private void SpawnInfernoMiniBoss()
    {
        if (GameProgressionManager.Instance != null)
        {
            GameProgressionManager.Instance.ShowEventBanner("MINI-BOSS APPROACHING!", new Color(1.0f, 0.55f, 0.15f, 1f), 4.5f);
        }

        DragonEnemyAI.DragonKind kind = (DragonEnemyAI.DragonKind)Random.Range(0, 3);
        SpawnDragonOfKind(kind, isMiniBoss: true, isOverlordBoss: false);

        AudioClip roar = dragonBossRoarClip != null ? dragonBossRoarClip : bossSpawnClip;
        if (roar != null && playerTransform != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(roar, playerTransform.position + Vector3.forward * 6f, 1.0f, 0.86f, 3f, 55f);
        }
    }

    private void TriggerInfernoOverlordBossEvent()
    {
        overlordEventActive = true;

        // Despawn all remaining dragons with smoke effect
        for (int i = EnemyHealth.ActiveEnemies.Count - 1; i >= 0; i--)
        {
            EnemyHealth eh = EnemyHealth.ActiveEnemies[i];
            if (eh == null || !eh.gameObject.activeInHierarchy) continue;

            Vector3 puffPos = eh.GetAimCenter();
            if (smokeDespawnVfxPrefab != null)
            {
                ObjectPoolManager.SpawnWithTimeout(smokeDespawnVfxPrefab, puffPos, Quaternion.identity, 2.5f);
            }
            ObjectPoolManager.SpawnSteamExplosionEffect(puffPos, 2.2f);
            ObjectPoolManager.Release(eh.gameObject);
        }
        activeEnemies.Clear();
        DragonProjectile.ClearAllActive();

        // Darken the sky dramatically
        if (ArenaManager.Instance != null)
        {
            ArenaManager.Instance.SetBossEventDarkSky(true);
        }

        // Show Boss Event Banner
        if (GameProgressionManager.Instance != null)
        {
            GameProgressionManager.Instance.ShowEventBanner("BOSS EVENT: THE INFERNO OVERLORD", new Color(1.0f, 0.22f, 0.18f, 1f), 6.0f);
        }

        // Spawn Colossal Overlord Dragon (2.4x scale, 1000 HP, all 4 elements, 3 shield crystals at 50% HP)
        SpawnDragonOfKind(DragonEnemyAI.DragonKind.Usurper, isMiniBoss: false, isOverlordBoss: true);

        AudioClip roar = dragonBossRoarClip != null ? dragonBossRoarClip : bossSpawnClip;
        if (roar != null && playerTransform != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(roar, playerTransform.position + Vector3.forward * 8f, 1.0f, 0.72f, 4f, 65f);
        }

        VRHaptics.SendBothHandsPulse(0.85f, 0.35f);
    }

    private void SpawnDragonOfKind(DragonEnemyAI.DragonKind kind, bool isMiniBoss, bool isOverlordBoss)
    {
        GameObject prefab = kind switch
        {
            DragonEnemyAI.DragonKind.Usurper => dragonUsurperPrefab,
            DragonEnemyAI.DragonKind.TerrorBringer => dragonTerrorBringerPrefab,
            DragonEnemyAI.DragonKind.SoulEater => dragonSoulEaterPrefab,
            _ => dragonNightmarePrefab
        };

        if (prefab == null)
        {
            prefab = dragonUsurperPrefab != null ? dragonUsurperPrefab : enemyPrefab;
        }
        if (prefab == null) return;

        // Always spawn the true prefab root (prevents spawning an empty child bone if scene wasn't reloaded)
        prefab = prefab.transform.root.gameObject;

        Vector3 center = playerTransform != null ? playerTransform.position : Vector3.zero;
        float angleRad = Random.Range(0f, Mathf.PI * 2f);
        float spawnDist = isOverlordBoss ? 28f : Random.Range(20f, 32f);

        if (isOverlordBoss && Camera.main != null)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            angleRad = Mathf.Atan2(fwd.z, fwd.x);
        }

        bool isGround = (kind == DragonEnemyAI.DragonKind.Nightmare && !isOverlordBoss);
        float spawnY = isGround ? 0f : (isOverlordBoss ? 5.2f : Random.Range(2.8f, 5.2f));
        Vector3 spawnPos = new Vector3(center.x + Mathf.Cos(angleRad) * spawnDist, spawnY, center.z + Mathf.Sin(angleRad) * spawnDist);

        Vector3 lookDir = center - spawnPos;
        lookDir.y = 0f;
        Quaternion spawnRot = lookDir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(lookDir.normalized) : Quaternion.identity;

        GameObject dragonObj = ObjectPoolManager.Spawn(prefab, spawnPos, spawnRot);
        if (dragonObj == null) return;

        DragonEnemyAI ai = dragonObj.GetComponent<DragonEnemyAI>();
        if (ai == null) ai = dragonObj.AddComponent<DragonEnemyAI>();

        ai.ConfigureDragon(
            kind,
            isMiniBoss,
            isOverlordBoss,
            infernoBoulderPrefab,
            bossShieldCrystalPrefab,
            dragonFireClip,
            dragonPoisonClip,
            dragonWaterClip,
            boulderThrowClip,
            dragonBossRoarClip != null ? dragonBossRoarClip : bossSpawnClip,
            crystalBreakClip
        );

        activeEnemies.Add(dragonObj);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        Gizmos.DrawWireCube(transform.position + areaCenter, new Vector3(areaSize.x, 5f, areaSize.z));

        if (playerTransform != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(playerTransform.position, minDistanceFromPlayer);
        }
    }
}
