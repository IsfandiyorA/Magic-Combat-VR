using UnityEngine;

public class EnemyAttack : MonoBehaviour
{
    [Header("Параметры Атаки")]
    public float damage = 20f;
    public float attackRange = 2.2f;
    public float attackCooldown = 1.8f;
    public float moveSpeed = 3.0f;

    [Header("Барьер Щита")]
    public float shieldBarrierRadius = 2.5f;

    [Header("Высота над Землей")]
    public float heightOffset = 0f; // Подберите в Inspector (например, 0.1), если ноги утопают в траве

    private Transform playerTransform;
    private Animator animator;
    private float lastAttackTime;
    private string currentState = "";

    void Start()
    {
        animator = GetComponentInChildren<Animator>();

        if (Camera.main != null)
        {
            playerTransform = Camera.main.transform;
        }
        else
        {
            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null) playerTransform = playerObj.transform;
        }

        PlayAnimation("Idle1");
        SnapToTerrain(); // Сразу ставим на землю при появлении
    }

    void Update()
    {
        if (playerTransform == null) return;

        float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

        // Проверяем щит
        GameObject activeShield = GameObject.Find("Shield FX_ FREE_1(Clone)");
        if (activeShield == null) activeShield = GameObject.FindWithTag("Shield");

        // 1. Остановка у щита
        if (activeShield != null && distanceToPlayer <= shieldBarrierRadius)
        {
            Vector3 lookTarget = new Vector3(playerTransform.position.x, transform.position.y, playerTransform.position.z);
            transform.LookAt(lookTarget);

            PlayAnimation("Idle1");
            SnapToTerrain();
            return;
        }

        // 2. Движение к игроку (по горизонтали)
        if (distanceToPlayer > attackRange)
        {
            Vector3 lookTarget = new Vector3(playerTransform.position.x, transform.position.y, playerTransform.position.z);
            transform.LookAt(lookTarget);

            transform.position += transform.forward * moveSpeed * Time.deltaTime;
            PlayAnimation("Walk");
        }
        // 3. Атака вблизи
        else
        {
            if (Time.time >= lastAttackTime + attackCooldown)
            {
                PlayAnimation("Attack1");
                AttackPlayer();
                lastAttackTime = Time.time;
            }
            else if (Time.time >= lastAttackTime + 1.0f)
            {
                PlayAnimation("Idle1");
            }
        }

        // В конце каждого шага жестко прижимаем координаты Y к рельефу
        SnapToTerrain();
    }

    void SnapToTerrain()
    {
        // 1. Если на сцене используется Terrain — берем точную высоту ландшафта
        if (Terrain.activeTerrain != null)
        {
            float terrainY = Terrain.activeTerrain.SampleHeight(transform.position) + Terrain.activeTerrain.transform.position.y;
            transform.position = new Vector3(transform.position.x, terrainY + heightOffset, transform.position.z);
            return;
        }

        // 2. Запасной вариант через Raycast (если идем по обычной 3D-модели скалы/камня)
        Vector3 rayOrigin = new Vector3(transform.position.x, transform.position.y + 10f, transform.position.z);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;

            transform.position = new Vector3(transform.position.x, hit.point.y + heightOffset, transform.position.z);
            break;
        }
    }

    void PlayAnimation(string stateName)
    {
        if (animator != null && currentState != stateName)
        {
            animator.CrossFade(stateName, 0.15f);
            currentState = stateName;
        }
    }

    void AttackPlayer()
    {
        PlayerHealth playerHealth = playerTransform.GetComponentInParent<PlayerHealth>();
        if (playerHealth == null) playerHealth = playerTransform.GetComponent<PlayerHealth>();

        if (playerHealth != null)
        {
            playerHealth.TakeDamage(damage);
        }
    }
}