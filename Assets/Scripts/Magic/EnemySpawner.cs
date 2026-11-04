using UnityEngine;
using System.Collections.Generic;

public class EnemySpawner : MonoBehaviour
{
    [Header("Настройки Префаба и Времени")]
    public GameObject enemyPrefab;       // Префаб врага
    public float spawnInterval = 4f;     // Пауза между спавнами (в секундах)
    public int maxEnemies = 8;           // Максимум врагов на карте одновременно

    [Header("Игрок и Безопасная Зона")]
    public Transform playerTransform;           // Ссылка на трансформ игрока/камеры
    public float minDistanceFromPlayer = 7f;    // Минимальное расстояние от игрока (чтобы не спавнился "на голове")

    [Header("Зона Спавна (Прямоугольник)")]
    public Vector3 areaCenter = Vector3.zero;
    public Vector3 areaSize = new Vector3(40f, 0f, 40f); // Ширина (X) и Длина (Z)

    [Header("Физика Рельефа")]
    public LayerMask terrainLayer;        // Слой Terrain (или Default)

    private List<GameObject> activeEnemies = new List<GameObject>();
    private float timer = 0f;

    void Start()
    {
        // Автоматический поиск игрока, если ссылка не перетащена в Inspector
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
    }

    void Update()
    {
        // Удаляем из списка уничтоженных врагов
        activeEnemies.RemoveAll(enemy => enemy == null);

        timer += Time.deltaTime;

        if (timer >= spawnInterval && activeEnemies.Count < maxEnemies)
        {
            timer = 0f;
            SpawnRandomEnemy();
        }
    }

    void SpawnRandomEnemy()
    {
        if (enemyPrefab == null)
        {
            Debug.LogWarning("Enemy Prefab не назначен в EnemySpawner!");
            return;
        }

        Vector3 validSpawnPoint = Vector3.zero;
        bool foundValidPoint = false;

        // Делаем до 20 попыток найти идеальную точку
        for (int i = 0; i < 20; i++)
        {
            // 1. Генерируем случайную точку в прямоугольнике
            Vector3 currentCenter = transform.position + areaCenter;
            float randomX = Random.Range(currentCenter.x - areaSize.x / 2f, currentCenter.x + areaSize.x / 2f);
            float randomZ = Random.Range(currentCenter.z - areaSize.z / 2f, currentCenter.z + areaSize.z / 2f);

            Vector3 rayOrigin = new Vector3(randomX, areaCenter.y + 100f, randomZ);

            // 2. Пускаем луч вниз
            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 200f, terrainLayer))
            {
                // ПРОВЕРКА 1: Попали строго в Terrain, а не в камень, мост или дерево
                if (hit.collider.GetComponent<Terrain>() != null || hit.collider is TerrainCollider)
                {
                    Vector3 potentialPoint = hit.point;

                    // ПРОВЕРКА 2: Расстояние до игрока больше минимального радиуса
                    if (playerTransform != null)
                    {
                        float distanceToPlayer = Vector3.Distance(potentialPoint, playerTransform.position);
                        if (distanceToPlayer < minDistanceFromPlayer)
                        {
                            continue; // Слишком близко к игроку, пробуем следующую случайную точку
                        }
                    }

                    validSpawnPoint = potentialPoint;
                    foundValidPoint = true;
                    break; // Нашли корректную точку, выходим из цикла
                }
            }
        }

        // 3. Создаем врага, если точка найдена
        if (foundValidPoint)
        {
            GameObject newEnemy = Instantiate(enemyPrefab, validSpawnPoint, Quaternion.identity);
            activeEnemies.Add(newEnemy);
            Debug.Log($"[Spawner] Враг заспавнен на Terrain в точке: {validSpawnPoint}");
        }
        else
        {
            Debug.LogWarning("[Spawner] Не удалось найти валидную точку на Terrain (все точки слишком близко или вне земли).");
        }
    }

    // Отрисовка зон в редакторе (зеленая рамка спавна, красный радиус игрока)
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;
        // Рисуем куб относительно позиции объекта EnemySpawner
        Gizmos.DrawWireCube(transform.position + areaCenter, new Vector3(areaSize.x, 5f, areaSize.z));

        if (playerTransform != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(playerTransform.position, minDistanceFromPlayer);
        }
    }
}