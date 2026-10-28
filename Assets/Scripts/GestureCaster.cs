using UnityEngine;
using System.Collections.Generic;
using UnityEngine.XR;
using UnityEngine.InputSystem;

[RequireComponent(typeof(LineRenderer))]
public class GestureCaster : MonoBehaviour
{
    public Transform shootPoint;
    public Camera playerCamera;

    [Header("Prefabs заклинаний")]
    public GameObject fireballPrefab;  // Круг
    public GameObject shieldPrefab;    // Квадрат
    public GameObject icePrefab;       // Треугольник
    public GameObject lightningPrefab; // Молния (зигзаг)

    private List<Vector3> drawnPoints = new List<Vector3>();
    private bool isDrawing = false;
    private LineRenderer lineRenderer;

    void Start()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }

        // Настройка отображения линии жеста в воздухе
        lineRenderer = GetComponent<LineRenderer>();
        lineRenderer.startWidth = 0.03f;
        lineRenderer.endWidth = 0.01f;
        lineRenderer.positionCount = 0;
        lineRenderer.enabled = false;
    }

    void Update()
    {
        // Проверяем нажатие: ЛКМ на ПК (через Input System) или Триггер на VR-контроллере
        bool mousePressed = Mouse.current != null && Mouse.current.leftButton.isPressed;
        bool isTriggerPressed = mousePressed || IsVRTriggerPressed();

        // Начало рисования
        if (isTriggerPressed && !isDrawing)
        {
            isDrawing = true;
            drawnPoints.Clear();
            lineRenderer.positionCount = 0;
            lineRenderer.enabled = true;
            Debug.Log("Начали рисовать жест!");
        }

        // Запись точек движения
        if (isDrawing)
        {
            Vector3 currentPos = GetCurrentDrawPosition(mousePressed);

            // Фиксируем точку, если сместились хотя бы на 1 см (0.01f)
            if (drawnPoints.Count == 0 || Vector3.Distance(currentPos, drawnPoints[drawnPoints.Count - 1]) > 0.01f)
            {
                drawnPoints.Add(currentPos);

                lineRenderer.positionCount = drawnPoints.Count;
                lineRenderer.SetPosition(drawnPoints.Count - 1, currentPos);
            }
        }

        // Завершение рисования при отпускании кнопки
        if (!isTriggerPressed && isDrawing)
        {
            isDrawing = false;
            lineRenderer.enabled = false;
            Debug.Log("Закончили жест! Записано точек: " + drawnPoints.Count);
            RecognizeGesture();
        }
    }

    Vector3 GetCurrentDrawPosition(bool isMouse)
    {
        if (isMouse && Mouse.current != null)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            Ray ray = playerCamera.ScreenPointToRay(mousePos);
            return ray.GetPoint(1.5f);
        }

        if (shootPoint != null)
        {
            return shootPoint.position;
        }

        return playerCamera.transform.position + playerCamera.transform.forward;
    }

    bool IsVRTriggerPressed()
    {
        UnityEngine.XR.InputDevice rightController = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
        if (rightController.isValid && rightController.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool pressed))
        {
            return pressed;
        }
        return false;
    }

    void RecognizeGesture()
    {
        if (drawnPoints.Count < 5)
        {
            Debug.Log("Слишком короткий жест. Каст отменен.");
            return;
        }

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
            if (cornerCount >= 1)
            {
                CastSpell(lightningPrefab, "Молния (Зигзаг)", 25f);
            }
            else
            {
                Debug.Log("Разомкнутая линия без углов не распознана.");
            }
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
        if (prefab == null)
        {
            Debug.LogWarning("Префаб для " + spellName + " не назначен в Inspector!");
            return;
        }

        Vector3 spawnPos = shootPoint != null ? shootPoint.position : playerCamera.transform.position + playerCamera.transform.forward;
        Quaternion spawnRot = shootPoint != null ? shootPoint.rotation : playerCamera.transform.rotation;

        GameObject spell = Instantiate(prefab, spawnPos, spawnRot);

        Rigidbody rb = spell.GetComponent<Rigidbody>();
        if (rb != null && speed > 0)
        {
            rb.linearVelocity = (shootPoint != null ? shootPoint.forward : playerCamera.transform.forward) * speed;
        }

        Debug.Log("Каст успешно выполнен: " + spellName);
    }
}