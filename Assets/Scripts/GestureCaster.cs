using UnityEngine;
using System.Collections.Generic;
using UnityEngine.XR;

[RequireComponent(typeof(LineRenderer))]
public class GestureCaster : MonoBehaviour
{
    public Transform shootPoint;
    public Camera playerCamera;

    [Header("Prefabs заклинаний")]
    public GameObject fireballPrefab;  // Круг
    public GameObject shieldPrefab;    // Квадрат
    public GameObject icePrefab;       // Треугольник
    public GameObject lightningPrefab; // Молния

    private List<Vector3> drawnPoints = new List<Vector3>();
    private bool isDrawing = false;
    private LineRenderer lineRenderer;

    void Start()
    {
        if (playerCamera == null) playerCamera = Camera.main;

        // Настройка линии рисования
        lineRenderer = GetComponent<LineRenderer>();
        lineRenderer.startWidth = 0.03f;
        lineRenderer.endWidth = 0.01f;
        lineRenderer.positionCount = 0;
        lineRenderer.enabled = false;
    }

    void Update()
    {
        // Нажатие: ЛКМ на ПК или триггер VR-контроллера
        bool isTriggerPressed = Input.GetMouseButton(0) || IsVRTriggerPressed();

        if (isTriggerPressed && !isDrawing)
        {
            isDrawing = true;
            drawnPoints.Clear();
            lineRenderer.positionCount = 0;
            lineRenderer.enabled = true;
        }

        if (isDrawing)
        {
            // Определяем точку рисования (ShootPoint для VR или позиция перед камерой для мыши)
            Vector3 currentPos = GetCurrentDrawPosition();

            if (drawnPoints.Count == 0 || Vector3.Distance(currentPos, drawnPoints[drawnPoints.Count - 1]) > 0.03f)
            {
                drawnPoints.Add(currentPos);

                // Отображаем точку на линии
                lineRenderer.positionCount = drawnPoints.Count;
                lineRenderer.SetPosition(drawnPoints.Count - 1, currentPos);
            }
        }

        if (!isTriggerPressed && isDrawing)
        {
            isDrawing = false;
            lineRenderer.enabled = false; // Прячем линию после каста
            RecognizeGesture();
        }
    }

    Vector3 GetCurrentDrawPosition()
    {
        // Если играем с мыши на ПК (без VR)
        if (Input.GetMouseButton(0) && (shootPoint == null || !shootPoint.gameObject.activeInHierarchy))
        {
            Ray ray = playerCamera.ScreenPointToRay(Input.mousePosition);
            return ray.GetPoint(1.5f); // Рисуем на расстоянии 1.5 метра перед собой
        }

        // Для VR берем позицию кончика палочки
        return shootPoint != null ? shootPoint.position : transform.position;
    }

    bool IsVRTriggerPressed()
    {
        InputDevice rightController = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (rightController.isValid && rightController.TryGetFeatureValue(CommonUsages.triggerButton, out bool pressed))
        {
            return pressed;
        }
        return false;
    }

    void RecognizeGesture()
    {
        if (drawnPoints.Count < 5) return;

        List<Vector2> points2D = new List<Vector2>();
        foreach (var p in drawnPoints)
        {
            Vector3 localP = playerCamera.transform.InverseTransformPoint(p);
            points2D.Add(new Vector2(localP.x, localP.y));
        }

        float startEndDist = Vector2.Distance(points2D[0], points2D[points2D.Count - 1]);
        bool isClosed = startEndDist < 0.5f;
        int cornerCount = CountCorners(points2D);

        if (isClosed)
        {
            if (cornerCount == 3)
                CastSpell(icePrefab, "Заморозка (Треугольник)", 12f);
            else if (cornerCount >= 4)
                CastSpell(shieldPrefab, "Щит (Квадрат)", 0f);
            else
                CastSpell(fireballPrefab, "Fireball (Круг)", 18f);
        }
        else if (cornerCount >= 1)
        {
            CastSpell(lightningPrefab, "Молния (Зигзаг)", 25f);
        }
    }

    int CountCorners(List<Vector2> points)
    {
        int corners = 0;
        for (int i = 1; i < points.Count - 1; i++)
        {
            Vector2 dir1 = (points[i] - points[i - 1]).normalized;
            Vector2 dir2 = (points[i + 1] - points[i]).normalized;
            if (Vector2.Angle(dir1, dir2) > 40f)
            {
                corners++;
                i += 2;
            }
        }
        return corners;
    }

    void CastSpell(GameObject prefab, string spellName, float speed)
    {
        if (prefab == null) return;
        Vector3 spawnPos = shootPoint != null ? shootPoint.position : playerCamera.transform.position + playerCamera.transform.forward;
        Quaternion spawnRot = shootPoint != null ? shootPoint.rotation : playerCamera.transform.rotation;

        GameObject spell = Instantiate(prefab, spawnPos, spawnRot);
        Rigidbody rb = spell.GetComponent<Rigidbody>();
        if (rb != null && speed > 0)
        {
            rb.linearVelocity = (shootPoint != null ? shootPoint.forward : playerCamera.transform.forward) * speed;
        }

        Debug.Log("Каст: " + spellName);
    }
}