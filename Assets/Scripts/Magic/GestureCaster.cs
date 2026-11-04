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

    [Header("Настройки точности жестов")]
    [Tooltip("Минимальный угол в градусах для признания поворота острым углом")]
    public float cornerAngleThreshold = 55f;

    [Tooltip("Максимальное расстояние между началом и концом линии, чтобы фигура считалась замкнутой")]
    public float closedDistanceThreshold = 1.3f;

    [Header("Настройки Щита")]
    public Vector3 shieldScale = new Vector3(2.5f, 2.5f, 2.5f);
    public float shieldDistance = 1.5f;

    [Header("КД и Время действия Щита")]
    public float shieldDuration = 6f;   // Сколько секунд висит щит перед исчезновением
    public float shieldCooldown = 10f;  // Перезарядка щита (кд) в секундах

    private float currentShieldCooldown = 0f;
    private GameObject activeShieldInstance = null;

    private List<Vector3> drawnPoints = new List<Vector3>();
    private bool isDrawing = false;
    private LineRenderer lineRenderer;

    void Start()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }

        lineRenderer = GetComponent<LineRenderer>();
        lineRenderer.startWidth = 0.03f;
        lineRenderer.endWidth = 0.01f;
        lineRenderer.positionCount = 0;
        lineRenderer.enabled = false;
    }

    void Update()
    {
        // Таймер перезарядки щита
        if (currentShieldCooldown > 0f)
        {
            currentShieldCooldown -= Time.deltaTime;
        }

        bool mousePressed = Mouse.current != null && Mouse.current.leftButton.isPressed;
        bool isTriggerPressed = mousePressed || IsVRTriggerPressed();

        if (isTriggerPressed && !isDrawing)
        {
            isDrawing = true;
            drawnPoints.Clear();
            lineRenderer.positionCount = 0;
            lineRenderer.enabled = true;
        }

        if (isDrawing)
        {
            Vector3 currentPos = GetCurrentDrawPosition(mousePressed);

            if (drawnPoints.Count == 0 || Vector3.Distance(currentPos, drawnPoints[drawnPoints.Count - 1]) > 0.01f)
            {
                drawnPoints.Add(currentPos);
                lineRenderer.positionCount = drawnPoints.Count;
                lineRenderer.SetPosition(drawnPoints.Count - 1, currentPos);
            }
        }

        if (!isTriggerPressed && isDrawing)
        {
            isDrawing = false;
            lineRenderer.enabled = false;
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
        if (drawnPoints.Count < 5) return;

        List<Vector2> raw2D = new List<Vector2>();
        foreach (var p in drawnPoints)
        {
            Vector3 localP = playerCamera.transform.InverseTransformPoint(p);
            raw2D.Add(new Vector2(localP.x, localP.y));
        }

        List<Vector2> simplified2D = SimplifyPoints(raw2D, 0.1f);

        float startEndDist = Vector2.Distance(raw2D[0], raw2D[raw2D.Count - 1]);
        bool isClosed = startEndDist < closedDistanceThreshold;
        int cornerCount = CountCorners(simplified2D);

        if (cornerCount >= 4)
        {
            CastShield();
        }
        else if (isClosed)
        {
            if (cornerCount == 3)
            {
                CastProjectile(icePrefab, "Заморозка (Треугольник)", 12f);
            }
            else
            {
                CastProjectile(fireballPrefab, "Fireball (Круг)", 18f);
            }
        }
        else
        {
            if (cornerCount >= 1)
            {
                CastProjectile(lightningPrefab, "Молния (Зигзаг)", 25f);
            }
        }
    }

    List<Vector2> SimplifyPoints(List<Vector2> points, float stepDistance)
    {
        List<Vector2> result = new List<Vector2> { points[0] };
        for (int i = 1; i < points.Count; i++)
        {
            if (Vector2.Distance(result[result.Count - 1], points[i]) >= stepDistance)
            {
                result.Add(points[i]);
            }
        }
        return result;
    }

    int CountCorners(List<Vector2> points)
    {
        int corners = 0;
        for (int i = 1; i < points.Count - 1; i++)
        {
            Vector2 dir1 = (points[i] - points[i - 1]).normalized;
            Vector2 dir2 = (points[i + 1] - points[i]).normalized;

            if (Vector2.Angle(dir1, dir2) >= cornerAngleThreshold)
            {
                corners++;
                i++;
            }
        }
        return corners;
    }

    void CastProjectile(GameObject prefab, string spellName, float speed)
    {
        if (prefab == null)
        {
            Debug.LogWarning($"Префаб [{spellName}] еще НЕ назначен в Inspector!");
            return;
        }

        Vector3 forwardDir = shootPoint != null ? shootPoint.forward : playerCamera.transform.forward;
        Vector3 basePos = shootPoint != null ? shootPoint.position : playerCamera.transform.position;
        Vector3 spawnPos = basePos + forwardDir * 0.4f;

        Quaternion spawnRot = Quaternion.LookRotation(forwardDir);

        GameObject spell = Instantiate(prefab, spawnPos, spawnRot);

        Rigidbody rb = spell.GetComponent<Rigidbody>();
        if (rb != null && speed > 0)
        {
            rb.linearVelocity = forwardDir * speed;
        }

        Debug.Log("Успешный выстрел: " + spellName);
    }

    void CastShield()
    {
        if (shieldPrefab == null)
        {
            Debug.LogWarning("Префаб Щита еще НЕ назначен в Inspector!");
            return;
        }

        // 1. Проверка: если щит уже висит на игроке
        if (activeShieldInstance != null)
        {
            Debug.Log("Щит уже активирован!");
            return;
        }

        // 2. Проверка: если щит еще на перезарядке
        if (currentShieldCooldown > 0f)
        {
            Debug.Log($"Щит на перезарядке! Осталось: {currentShieldCooldown:F1} сек.");
            return;
        }

        // Определение позиции появления (на уровне ног/тела под камерой)
        Vector3 spawnPosition = playerCamera != null ? playerCamera.transform.position : transform.position;

        // Спавним щит в МИРЕ (без привязки в дочерние объекты камере)
        activeShieldInstance = Instantiate(shieldPrefab, spawnPosition, Quaternion.identity);
        activeShieldInstance.transform.localScale = shieldScale;

        // Вешаем и инициализируем скрипт следования за позицией тела
        ShieldFollow followScript = activeShieldInstance.GetComponent<ShieldFollow>();
        if (followScript == null)
        {
            followScript = activeShieldInstance.AddComponent<ShieldFollow>();
        }

        Transform targetToFollow = playerCamera != null ? playerCamera.transform : transform;
        followScript.Init(targetToFollow);

        // Запуск КД
        currentShieldCooldown = shieldCooldown;

        // Уничтожение щита по истечении shieldDuration
        Destroy(activeShieldInstance, shieldDuration);

        Debug.Log($"Купол-щит активирован на {shieldDuration} сек! КД: {shieldCooldown} сек.");
    }
}