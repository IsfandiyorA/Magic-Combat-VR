using UnityEngine;
using System.Collections.Generic;

public class GestureCaster : MonoBehaviour
{
    public Transform shootPoint;
    public Camera playerCamera; // Главная VR-камера

    [Header("Prefabs заклинаний")]
    public GameObject fireballPrefab;  // Круг
    public GameObject shieldPrefab;    // Квадрат
    public GameObject icePrefab;       // Треугольник
    public GameObject lightningPrefab; // Молния (зигзаг)

    private List<Vector3> drawnPoints = new List<Vector3>();
    private bool isDrawing = false;

    void Start()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }
    }

    void Update()
    {
        // Зажатие кнопки/триггера
        if (Input.GetMouseButtonDown(0))
        {
            isDrawing = true;
            drawnPoints.Clear();
        }

        if (isDrawing && shootPoint != null)
        {
            if (drawnPoints.Count == 0 || Vector3.Distance(shootPoint.position, drawnPoints[drawnPoints.Count - 1]) > 0.04f)
            {
                drawnPoints.Add(shootPoint.position);
            }
        }

        // Отпускание кнопки -> распознавание жеста
        if (Input.GetMouseButtonUp(0))
        {
            isDrawing = false;
            RecognizeGesture();
        }
    }

    void RecognizeGesture()
    {
        if (drawnPoints.Count < 6) return;

        // 1. Проецируем точки в 2D-плоскость взгляда игрока
        List<Vector2> points2D = new List<Vector2>();
        foreach (var p in drawnPoints)
        {
            Vector3 localP = playerCamera.transform.InverseTransformPoint(p);
            points2D.Add(new Vector2(localP.x, localP.y));
        }

        // 2. Проверяем, замкнута ли фигура (начало и конец близко)
        float startEndDist = Vector2.Distance(points2D[0], points2D[points2D.Count - 1]);
        bool isClosed = startEndDist < 0.3f;

        // 3. Считаем количество острых углов (вершин)
        int cornerCount = CountCorners(points2D);

        // 4. Логика выбора заклинания
        if (isClosed)
        {
            if (cornerCount == 3)
            {
                CastSpell(icePrefab, "Заморозка (Треугольник)", 12f);
            }
            else if (cornerCount >= 4)
            {
                CastSpell(shieldPrefab, "Щит (Квадрат)", 0f);
            }
            else
            {
                CastSpell(fireballPrefab, "Fireball (Круг)", 18f);
            }
        }
        else
        {
            // Незамкнутая фигура с изгибами -> Молния
            if (cornerCount >= 1)
            {
                CastSpell(lightningPrefab, "Молния (Зигзаг)", 25f);
            }
        }
    }

    // Алгоритм подсчета углов фигуры
    int CountCorners(List<Vector2> points)
    {
        int corners = 0;
        for (int i = 1; i < points.Count - 1; i++)
        {
            Vector2 dir1 = (points[i] - points[i - 1]).normalized;
            Vector2 dir2 = (points[i + 1] - points[i]).normalized;
            float angle = Vector2.Angle(dir1, dir2);

            // Если изгиб больше 40 градусов — фиксируем угол
            if (angle > 40f)
            {
                corners++;
                i += 2; // Пропускаем соседние точки, чтобы не измерять один угол дважды
            }
        }
        return corners;
    }

    void CastSpell(GameObject prefab, string spellName, float speed)
    {
        if (prefab == null || shootPoint == null) return;

        GameObject spell = Instantiate(prefab, shootPoint.position, shootPoint.rotation);

        Rigidbody rb = spell.GetComponent<Rigidbody>();
        if (rb != null && speed > 0)
        {
            rb.linearVelocity = shootPoint.forward * speed;
        }

        Debug.Log("Каст: " + spellName);
    }
}