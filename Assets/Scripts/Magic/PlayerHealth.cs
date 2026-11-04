using UnityEngine;
using UnityEngine.SceneManagement;

public class PlayerHealth : MonoBehaviour
{
    [Header("Параметры Здоровья")]
    public float maxHealth = 100f;
    private float currentHealth;

    void Start()
    {
        currentHealth = maxHealth;
        Debug.Log($"[Player] Игрок появился. HP: {currentHealth}/{maxHealth}");
    }

    public void TakeDamage(float damage)
    {
        // 1. Проверяем, активен ли в данный момент Магический Щит
        if (IsShieldActive())
        {
            Debug.Log("[Shield] Щит полностью заблокировал урон врага!");
            return; // Урон не проходит сквозь купол
        }

        // 2. Наносим урон, если щита нет
        currentHealth -= damage;
        Debug.Log($"[Player] Игрок получил {damage} урона! Текущее HP: {currentHealth}/{maxHealth}");

        // 3. Проверка на смерть
        if (currentHealth <= 0f)
        {
            Die();
        }
    }

    bool IsShieldActive()
    {
        // Ищем на сцене активный купол щита по имени или тегу
        GameObject shield = GameObject.Find("Shield FX_ FREE_1(Clone)");
        if (shield == null)
        {
            shield = GameObject.FindWithTag("Shield");
        }
        return shield != null;
    }

    void Die()
    {
        Debug.Log("[Player] Игрок погиб! Перезапуск сцены...");
        // Перезапускаем текущую сцену
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}