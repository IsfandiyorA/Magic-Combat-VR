using UnityEngine;

/// <summary>
/// Collectible loot drop: Experience Orb (EXP, 20 EXP) or Health Rune (+30 HP).
/// Uses 3D gem prefabs from "Simple Gems and Items Ultimate Animated Customizable Pack" (BTM_Assets)
/// with URP/Lit material conversion and procedural fallback.
/// </summary>
public class LootOrb : MonoBehaviour
{
    public enum LootType
    {
        ExperienceOrb,
        HealthRune
    }

    public static GameObject DefaultExpGemPrefab;
    public static GameObject DefaultBossExpGemPrefab;
    public static GameObject DefaultHealthRunePrefab;

    [Header("Loot Type & Values")]
    public LootType lootType = LootType.ExperienceOrb;
    public int expAmount = 20;
    public float healAmount = 30f;

    [Header("3D Gem Prefabs (Simple Gems Pack)")]
    public GameObject expGemPrefab;
    public GameObject bossExpGemPrefab;
    public GameObject healthRunePrefab;

    [Header("Magnet & Hover Settings")]
    [Tooltip("Magnet attraction radius toward player (5-7 meters)")]
    public float magnetRadius = 6.2f;
    public float pickupDistance = 0.75f;
    public float maxMagnetSpeed = 14f;
    public float hoverHeight = 0.85f;
    public float bobAmplitude = 0.14f;
    public float bobFrequency = 2.6f;
    public float rotationSpeed = 120f;
    public float lifetime = 35f;

    [Header("3D Pickup Audio")]
    public AudioClip pickupSound;
    [Range(0f, 1f)] public float pickupVolume = 0.9f;

    private Vector3 spawnAnchorPos;
    private float spawnTime;
    private float currentPullSpeed;
    private Transform visualRoot;
    private Light orbLight;
    private Renderer fallbackOrbRenderer;
    private GameObject activeGemInstance;
    private bool isInitialized;

    private static Material expOrbMaterial;
    private static Material healRuneMaterial;
    private static Mesh sharedSphereMesh;
    private static Mesh sharedCubeMesh;
    private static Shader cachedUrpLitShader;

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

        if (cachedUrpLitShader == null)
        {
            cachedUrpLitShader = Shader.Find("Universal Render Pipeline/Lit");
        }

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
            if (sh == null) sh = cachedUrpLitShader;
            if (sh == null) sh = Shader.Find("Sprites/Default");
            expOrbMaterial = new Material(sh);
            expOrbMaterial.color = new Color(0.28f, 0.85f, 1.0f, 1f);
        }

        if (healRuneMaterial == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = cachedUrpLitShader;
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
        fallbackOrbRenderer = meshObj.AddComponent<MeshRenderer>();
        fallbackOrbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fallbackOrbRenderer.receiveShadows = false;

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
        if (activeGemInstance != null)
        {
            Destroy(activeGemInstance);
            activeGemInstance = null;
        }

        GameObject gemPrefab = null;
        if (type == LootType.HealthRune)
        {
            gemPrefab = healthRunePrefab != null ? healthRunePrefab : DefaultHealthRunePrefab;
        }
        else
        {
            if (isBigBossOrb)
            {
                gemPrefab = bossExpGemPrefab != null ? bossExpGemPrefab : DefaultBossExpGemPrefab;
            }
            if (gemPrefab == null)
            {
                gemPrefab = expGemPrefab != null ? expGemPrefab : DefaultExpGemPrefab;
            }
        }

        if (gemPrefab != null && visualRoot != null)
        {
            if (fallbackOrbRenderer != null) fallbackOrbRenderer.enabled = false;

            visualRoot.localScale = Vector3.one;
            visualRoot.localRotation = Quaternion.identity;

            activeGemInstance = Instantiate(gemPrefab, visualRoot);
            activeGemInstance.name = "Gem3DVisual";
            activeGemInstance.layer = 2;
            activeGemInstance.transform.localPosition = Vector3.zero;
            activeGemInstance.transform.localRotation = Quaternion.identity;

            float gemScale = (type == LootType.ExperienceOrb)
                ? (isBigBossOrb ? 0.50f : 0.34f)
                : 0.40f;
            activeGemInstance.transform.localScale = Vector3.one * gemScale;

            // Disable any colliders or built-in SimpleGemsAnim on the instantiated gem model
            Collider[] cols = activeGemInstance.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) cols[i].enabled = false;
            }

            MonoBehaviour[] behaviours = activeGemInstance.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] != null && behaviours[i].GetType().Name == "SimpleGemsAnim")
                {
                    behaviours[i].enabled = false;
                }
            }

            // Ensure all gem materials use Universal Render Pipeline/Lit if any use Standard
            UpgradeRenderersToUrpLit(activeGemInstance);
        }
        else
        {
            // Fallback primitive mesh if prefab is not assigned
            if (fallbackOrbRenderer != null) fallbackOrbRenderer.enabled = true;
            MeshFilter mf = visualRoot != null ? visualRoot.GetComponent<MeshFilter>() : null;

            if (type == LootType.ExperienceOrb)
            {
                if (mf != null) mf.sharedMesh = sharedSphereMesh;
                if (fallbackOrbRenderer != null) fallbackOrbRenderer.sharedMaterial = expOrbMaterial;

                float scale = isBigBossOrb ? 0.36f : 0.22f;
                if (visualRoot != null)
                {
                    visualRoot.localScale = new Vector3(scale, scale, scale);
                    visualRoot.localRotation = Quaternion.identity;
                }
            }
            else
            {
                if (mf != null) mf.sharedMesh = sharedCubeMesh;
                if (fallbackOrbRenderer != null) fallbackOrbRenderer.sharedMaterial = healRuneMaterial;

                if (visualRoot != null)
                {
                    visualRoot.localScale = new Vector3(0.26f, 0.38f, 0.26f);
                    visualRoot.localRotation = Quaternion.Euler(45f, 0f, 45f);
                }
            }
        }

        if (type == LootType.ExperienceOrb)
        {
            magnetRadius = 6.2f;
            if (orbLight != null)
            {
                orbLight.color = new Color(0.25f, 0.82f, 1f, 1f);
                orbLight.intensity = isBigBossOrb ? 3.2f : 2.0f;
                orbLight.range = isBigBossOrb ? 3.8f : 2.5f;
            }
        }
        else
        {
            magnetRadius = 5.5f;
            if (orbLight != null)
            {
                orbLight.color = new Color(0.35f, 1f, 0.45f, 1f);
                orbLight.intensity = 2.8f;
                orbLight.range = 3.2f;
            }
        }
    }

    private static void UpgradeRenderersToUrpLit(GameObject root)
    {
        if (root == null) return;
        if (cachedUrpLitShader == null)
        {
            cachedUrpLitShader = Shader.Find("Universal Render Pipeline/Lit");
        }
        if (cachedUrpLitShader == null) return;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat != null && mat.shader != null && mat.shader.name == "Standard")
                {
                    Color oldColor = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                    mat.shader = cachedUrpLitShader;
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", oldColor);
                }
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
        float streakPitchBonus = 0f;

        if (lootType == LootType.ExperienceOrb)
        {
            if (GameProgressionManager.Instance != null)
            {
                streakPitchBonus = GameProgressionManager.Instance.KillStreakPitchBonus;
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
            float basePitch = lootType == LootType.ExperienceOrb
                ? Random.Range(1.02f, 1.12f) + streakPitchBonus
                : Random.Range(0.95f, 1.08f);
            float finalPitch = Mathf.Clamp(basePitch, 0.8f, 1.95f);
            ObjectPoolManager.Play3DSoundAtPoint(pickupSound, collectPos, pickupVolume, finalPitch, 1.2f, 18f);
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
