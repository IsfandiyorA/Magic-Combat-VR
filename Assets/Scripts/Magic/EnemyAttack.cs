using UnityEngine;

public class EnemyAttack : MonoBehaviour
{
    [Header("Параметры Атаки")]
    public float damage = 20f;           // Урон за один удар
    public float attackRange = 2.2f;     // Дистанция удара (метры)
    public float attackCooldown = 1.8f;  // Пауза между ударами (секунды)
    public float moveSpeed = 3.0f;       // Скорость бега к игроку

    [Header("Барьер Щита")]
    public float shieldBarrierRadius = 2.5f; // Радиус купола, за который враг НЕ может пройти

    private Transform playerTransform;
    private float lastAttackTime;

    void Start()
    {
        // Автоматически находим камеру игрока
        if (Camera.main != null)
        {
            playerTransform = Camera.main.transform;
        }
    }

    void Update()
    {
        if (playerTransform == null) return;

        float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

        // 1. Ищем активный купол Щита на сцене
        GameObject activeShield = GameObject.Find("Shield FX_ FREE_1(Clone)");
        if (activeShield == null)
        {
            activeShield = GameObject.FindWithTag("Shield");
        }

        // 2. БЛОКИРОВКА: Если ЩИТ АКТИВЕН и враг подошел к его стенке
        if (activeShield != null && distanceToPlayer <= shieldBarrierRadius)
        {
            // Разворачиваем врага к игроку, но НЕ даем сделать ни шагу внутрь купола
            Vector3 lookTarget = new Vector3(playerTransform.position.x, transform.position.y, playerTransform.position.z);
            transform.LookAt(lookTarget);

            return; // Прерываем выполнение кода — движение вперед заблокировано
        }

        // 3. ОБЫЧНОЕ ДВИЖЕНИЕ (если щита нет или враг еще не дошел до барьера)
        if (distanceToPlayer > attackRange)
        {
            Vector3 targetPosition = new Vector3(playerTransform.position.x, transform.position.y, playerTransform.position.z);
            transform.LookAt(targetPosition);

            // Движение к игроку
            transform.position += transform.forward * moveSpeed * Time.deltaTime;
        }
        // 4. АТАКА (когда подошел вплотную в отсутствие щита)
        else
        {
            if (Time.time >= lastAttackTime + attackCooldown)
            {
                AttackPlayer();
                lastAttackTime = Time.time;
            }
        }
    }

    void AttackPlayer()
    {
        PlayerHealth playerHealth = playerTransform.GetComponentInParent<PlayerHealth>();
        if (playerHealth == null)
        {
            playerHealth = playerTransform.GetComponent<PlayerHealth>();
        }

        if (playerHealth != null)
        {
            playerHealth.TakeDamage(damage);
        }
    }
}