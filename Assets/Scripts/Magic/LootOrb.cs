using UnityEngine;

/// <summary>
/// Выпадающий лут: Сфера опыта (EXP Orb, 20 EXP) или Руна восполнения здоровья (Health Rune, +30 HP).
/// Парит над землёй, вращается, притягивается к игроку в радиусе 5-7 метров и подбирается с 3D-звуком.
/// </summary>
public class LootOrb : MonoBehaviour
{
    public enum LootType
    {
        ExperienceOrb,
        HealthRune
    }

    [Header("Тип и параметры лута")]
    public LootType lootType = LootType.ExperienceOrb;
    public int expAmount = 20;
    public float healAmount = 30f;

    [Header("Притяжение (Магнит) и Парение")]
    [Tooltip("Радиус притяжения к игроку (5–7 метров для сфер опыта)")]
    public float magnetRadius = 6.2f;
    public float pickupDistance = 0.75f;
    public float maxMagnetSpeed = 14f;
    public float hoverHeight = 0.85f;
    public float bobAmplitude = 0.14f;
    public float bobFrequency = 2.6f;
    public float rotationSpeed = 120f;
    public float lifetime = 35f;

    [Header("3D Звук подбора")]
    public AudioClip pickupSound;
    [Range(0f, 1f)] public float pickupVolume = 0.9f;

    private Vector3 spawnAnchorPos;
    private float spawnTime;
    private float currentPullSpeed;
    private Transform visualRoot;
    private Light orbLight;
    private Renderer orbRenderer;
    private bool isInitialized;

    private static Material expOrbMaterial;
    private static Material healRuneMaterial;
    private static Mesh sharedSphereMesh;
    private static Mesh sharedCubeMesh;

    public void InitLoot(LootType type, Vector3 dropPosition, int expVal, float healVal, AudioClip soundClip, bool isBigBossOrb = false)
    {
        EnsureVisualsCreated();

        lootType = type;
        expAmount = expVal;
        healAmount = healVal;
        if (soundClip != null) pickupSound = soundClip;

        spawnAnchorPos = dropPosition + Vector3.up * hoverHeight;
        transform.position = spawnAnchorPos;
        spawnTime = Time.time;
        currentPullSpeed = 0f;

        ApplyVisualStyle(type, isBigBossOrb);
        gameObject.SetActive(true);
    }

    private void EnsureVisualsCreated()
    {
        if (isInitialized) return;
        isInitialized = true;

        gameObject.layer = 2; // Ignore Raycast

        if (sharedSphereMesh == null)
        {
            GameObject tempSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sharedSphereMesh = tempSphere.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tempSphere);
        }

        if (sharedCubeMesh == null)
        {
            GameObject tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sharedCubeMesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tempCube);
        }

        if (expOrbMaterial == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            expOrbMaterial = new Material(sh);
            expOrbMaterial.color = new Color(0.28f, 0.85f, 1.0f, 1f);
        }

        if (healRuneMaterial == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            healRuneMaterial = new Material(sh);
            healRuneMaterial.color = new Color(0.25f, 1.0f, 0.45f, 1f);
        }

        GameObject meshObj = new GameObject("LootVisualMesh");
        meshObj.layer = 2;
        meshObj.transform.SetParent(transform, false);
        visualRoot = meshObj.transform;

        MeshFilter mf = meshObj.AddComponent<MeshFilter>();
        mf.sharedMesh = sharedSphereMesh;
        orbRenderer = meshObj.AddComponent<MeshRenderer>();
        orbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        orbRenderer.receiveShadows = false;

        GameObject lightObj = new GameObject("LootGlowLight");
        lightObj.layer = 2;
        lightObj.transform.SetParent(transform, false);
        orbLight = lightObj.AddComponent<Light>();
        orbLight.type = LightType.Point;
        orbLight.shadows = LightShadows.None;
        orbLight.range = 2.8f;
        orbLight.intensity = 2.2f;
    }

    private void ApplyVisualStyle(LootType type, bool isBigBossOrb)
    {
        MeshFilter mf = visualRoot != null ? visualRoot.GetComponent<MeshFilter>() : null;

        if (type == LootType.ExperienceOrb)
        {
            magnetRadius = 6.2f;
            if (mf != null) mf.sharedMesh = sharedSphereMesh;
            if (orbRenderer != null) orbRenderer.sharedMaterial = expOrbMaterial;

            float scale = isBigBossOrb ? 0.36f : 0.22f;
            if (visualRoot != null)
            {
                visualRoot.localScale = new Vector3(scale, scale, scale);
                visualRoot.localRotation = Quaternion.identity;
            }

            if (orbLight != null)
            {
                orbLight.color = new Color(0.25f, 0.82f, 1f, 1f);
                orbLight.intensity = isBigBossOrb ? 3.2f : 2.0f;
                orbLight.range = isBigBossOrb ? 3.8f : 2.5f;
            }
        }
        else // HealthRune (Руна восполнения здоровья — светящийся изумрудно-золотой ромб/руна)
        {
            magnetRadius = 5.5f;
            if (mf != null) mf.sharedMesh = sharedCubeMesh;
            if (orbRenderer != null) orbRenderer.sharedMaterial = healRuneMaterial;

            if (visualRoot != null)
            {
                visualRoot.localScale = new Vector3(0.26f, 0.38f, 0.26f);
                visualRoot.localRotation = Quaternion.Euler(45f, 0f, 45f);
            }

            if (orbLight != null)
            {
                orbLight.color = new Color(0.35f, 1f, 0.45f, 1f);
                orbLight.intensity = 2.8f;
                orbLight.range = 3.2f;
            }
        }
    }

    private void Update()
    {
        if (Time.time - spawnTime > lifetime)
        {
            Despawn();
            return;
        }

        // Вращение руны/сферы
        if (visualRoot != null)
        {
            if (lootType == LootType.HealthRune)
            {
                visualRoot.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.World);
            }
            else
            {
                visualRoot.Rotate(Vector3.up, rotationSpeed * 0.6f * Time.deltaTime, Space.World);
            }
        }

        Transform playerTarget = GetPlayerTargetTransform();
        if (playerTarget == null) return;

        Vector3 targetPos = playerTarget.position - Vector3.up * 0.2f;
        Vector3 toPlayer = targetPos - transform.position;
        float dist = toPlayer.magnitude;

        if (dist <= pickupDistance)
        {
            CollectLoot(targetPos);
            return;
        }

        if (dist <= magnetRadius)
        {
            // Притяжение к игроку с плавным ускорением
            float t = 1f - Mathf.Clamp01(dist / magnetRadius);
            currentPullSpeed = Mathf.MoveTowards(currentPullSpeed, maxMagnetSpeed, (16f + t * 22f) * Time.deltaTime);
            transform.position += (toPlayer / dist) * (currentPullSpeed * Time.deltaTime);
        }
        else
        {
            currentPullSpeed = Mathf.MoveTowards(currentPullSpeed, 0f, 10f * Time.deltaTime);
            float bobOffset = Mathf.Sin((Time.time - spawnTime) * bobFrequency) * bobAmplitude;
            Vector3 hoverPos = new Vector3(spawnAnchorPos.x, spawnAnchorPos.y + bobOffset, spawnAnchorPos.z);
            transform.position = Vector3.Lerp(transform.position, hoverPos, 6f * Time.deltaTime);
        }
    }

    private Transform GetPlayerTargetTransform()
    {
        if (Camera.main != null) return Camera.main.transform;
        if (GameProgressionManager.Instance != null && GameProgressionManager.Instance.playerHealth != null)
        {
            return GameProgressionManager.Instance.playerHealth.transform;
        }
        return null;
    }

    private void CollectLoot(Vector3 collectPos)
    {
        if (lootType == LootType.ExperienceOrb)
        {
            if (GameProgressionManager.Instance != null)
            {
                GameProgressionManager.Instance.AddExperience(expAmount);
            }

            ObjectPoolManager.SpawnLightFlash(collectPos, new Color(0.25f, 0.85f, 1f, 1f), 2.8f, 3.5f, 0.22f);
            VRHaptics.SendPulse(UnityEngine.XR.XRNode.RightHand, 0.2f, 0.05f);
        }
        else if (lootType == LootType.HealthRune)
        {
            PlayerHealth ph = GameProgressionManager.Instance != null
                ? GameProgressionManager.Instance.playerHealth
                : Object.FindAnyObjectByType<PlayerHealth>();

            if (ph != null)
            {
                ph.Heal(healAmount);
            }

            ObjectPoolManager.SpawnHealEffect(collectPos);
            VRHaptics.SendBothHandsPulse(0.45f, 0.14f);
        }

        if (pickupSound != null)
        {
            float pitch = lootType == LootType.ExperienceOrb ? Random.Range(1.05f, 1.25f) : Random.Range(0.95f, 1.08f);
            ObjectPoolManager.Play3DSoundAtPoint(pickupSound, collectPos, pickupVolume, pitch, 1.2f, 18f);
        }

        Despawn();
    }

    private void Despawn()
    {
        gameObject.SetActive(false);
        if (GameProgressionManager.Instance != null)
        {
            GameProgressionManager.Instance.ReturnLootOrbToPool(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
