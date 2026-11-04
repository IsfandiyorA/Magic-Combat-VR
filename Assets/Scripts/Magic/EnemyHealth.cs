using UnityEngine;

public class EnemyHealth : MonoBehaviour
{
    [Header("Параметры")]
    public float maxHealth = 100f;
    private float currentHealth;

    [Header("Эффекты")]
    public GameObject deathVFXPrefab; // Префаб эффекта гибели (если есть)

    void Start()
    {
        currentHealth = maxHealth;
    }

    public void TakeDamage(float damage)
    {
        currentHealth -= damage;
        Debug.Log($"[Enemy] {gameObject.name} получил {damage} урона. Осталось HP: {currentHealth}");

        if (currentHealth <= 0f)
        {
            Die();
        }
    }

    void Die()
    {
        if (deathVFXPrefab != null)
        {
            Instantiate(deathVFXPrefab, transform.position, Quaternion.identity);
        }

        Debug.Log($"[Enemy] {gameObject.name} уничтожен!");
        Destroy(gameObject);
    }
}