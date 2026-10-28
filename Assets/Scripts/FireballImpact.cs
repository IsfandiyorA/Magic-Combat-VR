using UnityEngine;

public class FireballImpact : MonoBehaviour
{
    [Header("Эффекты")]
    public GameObject explosionEffectPrefab; // Префаб взрыва/частиц (необязательно)
    public float lifetime = 5f;               // Самоуничтожение через 5 сек, если ни во что не попал

    void Start()
    {
        // Уничтожить фаербол через 5 секунд, если он улетел в небо
        Destroy(gameObject, lifetime);
    }

    // Реакция на физическое столкновение
    private void OnCollisionEnter(Collision collision)
    {
        Explode(collision.gameObject);
    }

    // Реакция на столкновение, если у коллайдера стоит галочка Is Trigger
    private void OnTriggerEnter(Collider other)
    {
        Explode(other.gameObject);
    }

    void Explode(GameObject hitTarget)
    {
        // Игнорируем игрока и контроллер, чтобы фаербол не взрывался в руке
        if (hitTarget.CompareTag("Player") || hitTarget.CompareTag("MainCamera")) return;

        // Создаем эффект взрыва в точке попадания
        if (explosionEffectPrefab != null)
        {
            Instantiate(explosionEffectPrefab, transform.position, Quaternion.identity);
        }

        Debug.Log("Взрыв фаербола при попадании в: " + hitTarget.name);

        // Уничтожаем объект фаербола
        Destroy(gameObject);
    }
}