using UnityEngine;
using System.Collections.Generic;

public class GestureCaster : MonoBehaviour
{
    public Transform shootPoint;      // Кончик палочки, откуда пишется жест
    public GameObject fireballPrefab; // Префаб файербола для круга
    public GameObject shieldPrefab;   // Префаб щита или другого заклинания

    private List<Vector3> drawnPoints = new List<Vector3>();
    private bool isDrawing = false;

    void Update()
    {
        // Начинаем рисовать (например, при зажатии левой кнопки мыши или кнопки на VR-контроллере)
        if (Input.GetMouseButtonDown(0))
        {
            isDrawing = true;
            drawnPoints.Clear();
        }

        // Записываем точки во время движения
        if (isDrawing && shootPoint != null)
        {
            // Добавляем точку, если палочка сдвинулась достаточно далеко
            if (drawnPoints.Count == 0 || Vector3.Distance(shootPoint.position, drawnPoints[drawnPoints.Count - 1]) > 0.05f)
            {
                drawnPoints.Add(shootPoint.position);
            }
        }

        // Заканчиваем рисовать при отпускании кнопки
        if (Input.GetMouseButtonUp(0))
        {
            isDrawing = false;
            RecognizeGesture();
        }
    }

    void RecognizeGesture()
    {
        if (drawnPoints.Count < 5) return; // Слишком короткий жест

        // Проверяем, замкнута ли фигура (начало и конец близко друг к другу -> похоже на круг)
        float startEndDistance = Vector3.Distance(drawnPoints[0], drawnPoints[drawnPoints.Count - 1]);
        bool isClosedLoop = startEndDistance < 0.2f;

        if (isClosedLoop)
        {
            // Жест похож на круг — запускаем Fireball!
            CastFireball();
        }
        else
        {
            // Иной жест (например, прямая линия или взмах)
            CastShield();
        }
    }

    void CastFireball()
    {
        if (fireballPrefab != null && shootPoint != null)
        {
            GameObject fireball = Instantiate(fireballPrefab, shootPoint.position, shootPoint.rotation);
            // Добавляем скорость полетия вперед
            Rigidbody rb = fireball.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.linearVelocity = shootPoint.forward * 15f;
            }
            Debug.Log("Заклинание: Fireball (Круг распознан)!");
        }
    }

    void CastShield()
    {
        if (shieldPrefab != null && shootPoint != null)
        {
            Instantiate(shieldPrefab, shootPoint.position, shootPoint.rotation);
            Debug.Log("Заклинание: Щит!");
        }
    }
}