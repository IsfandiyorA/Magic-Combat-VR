using UnityEngine;

public class ShieldFollow : MonoBehaviour
{
    private Transform targetToFollow;
    public Vector3 offset = new Vector3(0, -0.5f, 0); // Сдвиг по высоте относительно головы

    public void Init(Transform target)
    {
        targetToFollow = target;
        UpdatePosition();
    }

    void LateUpdate()
    {
        UpdatePosition();
    }

    void UpdatePosition()
    {
        if (targetToFollow != null)
        {
            // Переносим щит в точку игрока, но заставляем смотреть строго вертикально
            transform.position = targetToFollow.position + offset;
            transform.rotation = Quaternion.identity; // Вращение всегда зафиксировано в мире
        }
    }
}