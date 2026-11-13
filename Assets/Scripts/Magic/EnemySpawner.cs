using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

public class EnemySpawner : MonoBehaviour
{
    [Header("Настройки Префаба и Времени")]
    public GameObject enemyPrefab;       // Префаб обычного орка (Orc_Warrior_Combined1)
    [Tooltip("Префаб Босса (Orc_Boss_Combined3, 500 HP, увеличенный размер и урон)")]
    public GameObject bossPrefab;        // Префаб Босса
    [Tooltip("Через сколько убитых орков появляется Босс (по умолчанию 15)")]
    public int killsToSpawnBoss = 15;
    public float spawnInterval = 4f;     // Пауза между спавнами (в секундах)
    public int maxEnemies = 8;           // Максимум врагов на карте одновременно

    [Header("3D Звук появления Босса")]
    public AudioClip bossSpawnClip;

    [Header("Игрок и Безопасная Зона")]
    public Transform playerTransform;           // Ссылка на трансформ игрока/камеры
    public float minDistanceFromPlayer = 7f;    // Минимальное расстояние от игрока (чтобы не спавнился "на голове")

    [Header("Зона Спавна (Прямоугольник)")]
    public Vector3 areaCenter = Vector3.zero;
    public Vector3 areaSize = new Vector3(40f, 0f, 40f); // Ширина (X) и Длина (Z)

    [Header("Физика Рельефа")]
    public LayerMask terrainLayer;        // Слой Terrain (или Default)

    private readonly List<GameObject> activeEnemies = new List<GameObject>(16);
    private float timer = 0f;
    private int lastBossSpawnKillCount = 0;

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

        // Предварительный прогрев пула врагов для устранения фризов при спавне волн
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
        activeEnemies.Clear();
    }

    /// <summary>
    /// Вызывается из GameProgressionManager при каждом убийстве орка.
    /// Если достигнут порог killsToSpawnBoss (по умолчанию 15) — вызывает Босса.
    /// </summary>
    public void NotifyEnemyKilled(int totalKills)
    {
        int threshold = Mathf.Max(1, killsToSpawnBoss);
        if (totalKills > 0 && totalKills % threshold == 0 && totalKills != lastBossSpawnKillCount)
        {
            lastBossSpawnKillCount = totalKills;
            SpawnBossEnemy();
        }
    }

    void Update()
    {
        // До нажатия «Начать игру» или после поражения спавнер стоит на паузе
        if (!GameProgressionManager.IsGameActive)
        {
            return;
        }

        // Удаляем из списка деактивированных (вернувшихся в пул) или уничтоженных врагов
        for (int i = activeEnemies.Count - 1; i >= 0; i--)
        {
            GameObject enemy = activeEnemies[i];
            if (enemy == null || !enemy.activeInHierarchy)
            {
                activeEnemies.RemoveAt(i);
            }
        }

        timer += Time.deltaTime;

        if (timer >= spawnInterval && activeEnemies.Count < maxEnemies)
        {
            timer = 0f;
            SpawnEnemyFromPrefab(enemyPrefab, isBossSpawn: false);
        }
    }

    public void SpawnBossEnemy()
    {
        GameObject prefabToUse = bossPrefab != null ? bossPrefab : enemyPrefab;
        SpawnEnemyFromPrefab(prefabToUse, isBossSpawn: true);
    }

    private void SpawnEnemyFromPrefab(GameObject prefab, bool isBossSpawn)
    {
        if (prefab == null)
        {
            Debug.LogWarning("Enemy Prefab не назначен в EnemySpawner!");
            return;
        }

        if (!TryFindValidSpawnPoint(out Vector3 validSpawnPoint))
        {
            return;
        }

        GameObject newEnemy = ObjectPoolManager.Spawn(prefab, validSpawnPoint, Quaternion.identity);
        if (newEnemy == null) return;

        EnemyHealth eh = newEnemy.GetComponent<EnemyHealth>();
        if (eh == null) eh = newEnemy.AddComponent<EnemyHealth>();

        if (isBossSpawn)
        {
            eh.ConfigureAsBoss(500f, 30f, 1.45f);
            ObjectPoolManager.SpawnLightFlash(validSpawnPoint + Vector3.up * 1.5f, new Color(1f, 0.45f, 0.1f, 1f), 6.0f, 9.0f, 0.8f);

            AudioClip clip = bossSpawnClip;
            if (clip == null && GameProgressionManager.Instance != null)
            {
                clip = GameProgressionManager.Instance.bossSpawnClip;
            }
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

    private bool TryFindValidSpawnPoint(out Vector3 validSpawnPoint)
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

                    if (playerTransform != null)
                    {
                        if ((potentialPoint - playerTransform.position).sqrMagnitude < minDistSqr)
                        {
                            continue;
                        }
                    }

                    validSpawnPoint = potentialPoint;
                    return true;
                }
            }
        }

        return false;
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
