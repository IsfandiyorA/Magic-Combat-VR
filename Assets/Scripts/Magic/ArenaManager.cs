using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Manages the two arenas in MainScene: Arena_Forest (daytime forest with Orcs) and
/// Arena_Inferno (volcanic lava arena built from Inferno World Free with Flying Dragons).
/// Handles instant toggling in the Start Menu, lighting/fog presets, ACES Tonemapping,
/// and Boss Event sky darkening.
/// </summary>
public class ArenaManager : MonoBehaviour
{
    public static ArenaManager Instance { get; private set; }

    public enum ArenaType
    {
        Forest = 0,
        Inferno = 1
    }

    [Header("Active Arena Selection")]
    public ArenaType currentArena = ArenaType.Forest;

    [Header("Arena Root Objects (Single Scene Optimization)")]
    public GameObject arenaForestRoot;
    public GameObject arenaInfernoRoot;

    [Header("Lighting, Skybox & Post-Processing")]
    public Light directionalLight;
    public Volume globalVolume;
    public Material forestSkybox;
    public Material infernoSkybox;
    public Material infernoLavaMaterial;

    [Header("Inferno Arena Builder Prefabs (Inferno World Free)")]
    public GameObject platformStarPrefab;
    public GameObject platformPrefab;
    public GameObject[] cliffPrefabs;
    public GameObject[] cragPrefabs;
    public GameObject[] rockBigPrefabs;
    public GameObject[] ruinColumnPrefabs;
    public GameObject brazierPrefab;
    public GameObject[] crystalPrefabs;
    public GameObject smokeVfxPrefab;

    [Header("Inferno Atmosphere Preset")]
    public Color infernoFogColor = new Color(0.56f, 0.22f, 0.10f, 1f);
    public float infernoFogDensity = 0.0055f;
    public Color infernoSunColor = new Color(1.0f, 0.68f, 0.42f, 1f);
    public float infernoSunIntensity = 1.85f;
    public Vector3 infernoSunEuler = new Vector3(45f, -35f, 0f);

    // Cached Forest lighting defaults (captured from MainScene on Awake)
    private bool cachedForestDefaults;
    private bool forestFogEnabled;
    private FogMode forestFogMode;
    private Color forestFogColor;
    private float forestFogDensity;
    private Color forestAmbientSky;
    private Color forestAmbientEquator;
    private Color forestAmbientGround;
    private float forestAmbientIntensity;
    private Color forestSunColor;
    private float forestSunIntensity;
    private Quaternion forestSunRotation;
    private TonemappingMode forestTonemapMode = TonemappingMode.Neutral;

    private bool infernoBuilt;
    private bool isBossDarkSkyActive;
    private float targetBossDarkness;
    private float currentBossDarkness;

    private Transform xrRigTransform;
    private Vector3 savedForestRigPosition;
    private bool hasSavedForestRigPos;

    public bool IsInfernoArena => currentArena == ArenaType.Inferno;

    public const float InfernoPlatformRadius = 28.5f;

    /// <summary>
    /// Returns true only if worldPos is on the top surface of the raised Inferno battle platform.
    /// </summary>
    public bool IsPointOnInfernoPlatform(Vector3 worldPos)
    {
        float distSqrXZ = worldPos.x * worldPos.x + worldPos.z * worldPos.z;
        return distSqrXZ <= InfernoPlatformRadius * InfernoPlatformRadius && worldPos.y >= -0.35f && worldPos.y <= 1.2f;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        ResolveSceneReferences();
        CacheForestLightingDefaults();
        EnsureInfernoArenaBuilt();
    }

    private void Start()
    {
        ApplyArena(currentArena, force: true);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (Mathf.Abs(currentBossDarkness - targetBossDarkness) > 0.001f)
        {
            currentBossDarkness = Mathf.MoveTowards(currentBossDarkness, targetBossDarkness, Time.unscaledDeltaTime * 0.65f);
            ApplyBossDarkSkyBlend();
        }
    }

    private void ResolveSceneReferences()
    {
        if (directionalLight == null)
        {
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    directionalLight = lights[i];
                    break;
                }
            }
        }

        if (globalVolume == null)
        {
            globalVolume = Object.FindAnyObjectByType<Volume>();
        }

        if (arenaForestRoot == null)
        {
            GameObject found = GameObject.Find("Arena_Forest");
            if (found != null) arenaForestRoot = found;
        }

        if (arenaInfernoRoot == null)
        {
            GameObject found = GameObject.Find("Arena_Inferno");
            if (found != null) arenaInfernoRoot = found;
        }

        if (xrRigTransform == null)
        {
            VRBase.VRRig rig = Object.FindAnyObjectByType<VRBase.VRRig>();
            if (rig != null) xrRigTransform = rig.transform;
            else
            {
                GameObject rigObj = GameObject.Find("XRRig");
                if (rigObj != null) xrRigTransform = rigObj.transform;
            }
        }
    }

    private void CacheForestLightingDefaults()
    {
        if (cachedForestDefaults) return;
        cachedForestDefaults = true;

        forestFogEnabled = RenderSettings.fog;
        forestFogMode = RenderSettings.fogMode;
        forestFogColor = RenderSettings.fogColor;
        forestFogDensity = RenderSettings.fogDensity;
        forestAmbientSky = RenderSettings.ambientSkyColor;
        forestAmbientEquator = RenderSettings.ambientEquatorColor;
        forestAmbientGround = RenderSettings.ambientGroundColor;
        forestAmbientIntensity = RenderSettings.ambientIntensity;

        if (forestSkybox == null)
        {
            forestSkybox = RenderSettings.skybox;
        }

        if (directionalLight != null)
        {
            forestSunColor = directionalLight.color;
            forestSunIntensity = directionalLight.intensity;
            forestSunRotation = directionalLight.transform.rotation;
        }

        if (globalVolume != null && globalVolume.profile != null &&
            globalVolume.profile.TryGet(out Tonemapping tm))
        {
            forestTonemapMode = tm.mode.value;
        }
    }

    public void ToggleArena()
    {
        ArenaType next = currentArena == ArenaType.Forest ? ArenaType.Inferno : ArenaType.Forest;
        ApplyArena(next, force: true);
    }

    public void ApplyArena(ArenaType arena, bool force = false)
    {
        if (!force && currentArena == arena) return;

        ResolveSceneReferences();
        CacheForestLightingDefaults();
        EnsureInfernoArenaBuilt();

        currentArena = arena;
        isBossDarkSkyActive = false;
        targetBossDarkness = 0f;
        currentBossDarkness = 0f;

        bool isInferno = (arena == ArenaType.Inferno);

        if (arenaForestRoot != null)
        {
            arenaForestRoot.SetActive(!isInferno);
        }

        if (arenaInfernoRoot != null)
        {
            arenaInfernoRoot.SetActive(isInferno);
        }

        if (isInferno)
        {
            if (xrRigTransform != null && !hasSavedForestRigPos)
            {
                savedForestRigPosition = xrRigTransform.position;
                hasSavedForestRigPos = true;
            }
            Physics.SyncTransforms();
            TeleportXRRigSafely(new Vector3(0f, 0.5f, 0f));
            ApplyInfernoLightingPreset();
        }
        else
        {
            Physics.SyncTransforms();
            if (hasSavedForestRigPos)
            {
                TeleportXRRigSafely(savedForestRigPosition);
            }
            ApplyForestLightingPreset();
        }
    }

    private void TeleportXRRigSafely(Vector3 targetPosition)
    {
        if (xrRigTransform == null) return;

        CharacterController cc = xrRigTransform.GetComponent<CharacterController>();
        bool wasEnabled = cc != null && cc.enabled;
        if (wasEnabled) cc.enabled = false;

        xrRigTransform.position = targetPosition;

        if (wasEnabled) cc.enabled = true;
    }

    public void SetBossEventDarkSky(bool darken)
    {
        isBossDarkSkyActive = darken && IsInfernoArena;
        targetBossDarkness = isBossDarkSkyActive ? 1f : 0f;
    }

    private void ApplyForestLightingPreset()
    {
        RenderSettings.fog = forestFogEnabled;
        RenderSettings.fogMode = forestFogMode;
        RenderSettings.fogColor = forestFogColor;
        RenderSettings.fogDensity = forestFogDensity;
        RenderSettings.ambientSkyColor = forestAmbientSky;
        RenderSettings.ambientEquatorColor = forestAmbientEquator;
        RenderSettings.ambientGroundColor = forestAmbientGround;
        RenderSettings.ambientIntensity = forestAmbientIntensity;

        if (forestSkybox != null)
        {
            RenderSettings.skybox = forestSkybox;
        }

        if (directionalLight != null)
        {
            directionalLight.color = forestSunColor;
            directionalLight.intensity = forestSunIntensity;
            directionalLight.transform.rotation = forestSunRotation;
        }

        SetTonemappingMode(forestTonemapMode);
        DynamicGI.UpdateEnvironment();
    }

    private void ApplyInfernoLightingPreset()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = infernoFogColor;
        RenderSettings.fogDensity = infernoFogDensity;
        RenderSettings.ambientSkyColor = new Color(0.78f, 0.48f, 0.42f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.58f, 0.26f, 0.16f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.35f, 0.14f, 0.08f, 1f);
        RenderSettings.ambientIntensity = 1.25f;

        if (infernoSkybox != null)
        {
            RenderSettings.skybox = infernoSkybox;
        }

        if (directionalLight != null)
        {
            directionalLight.color = infernoSunColor;
            directionalLight.intensity = infernoSunIntensity;
            directionalLight.transform.rotation = Quaternion.Euler(infernoSunEuler);
        }

        // Enable ACES Tonemapping for high-contrast volcanic lava glow
        SetTonemappingMode(TonemappingMode.ACES);
        DynamicGI.UpdateEnvironment();
    }

    private void ApplyBossDarkSkyBlend()
    {
        if (!IsInfernoArena) return;

        RenderSettings.fogColor = Color.Lerp(infernoFogColor, new Color(0.22f, 0.04f, 0.04f, 1f), currentBossDarkness);
        RenderSettings.fogDensity = Mathf.Lerp(infernoFogDensity, 0.012f, currentBossDarkness);
        RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.78f, 0.48f, 0.42f, 1f), new Color(0.28f, 0.08f, 0.08f, 1f), currentBossDarkness);
        RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.58f, 0.26f, 0.16f, 1f), new Color(0.32f, 0.08f, 0.04f, 1f), currentBossDarkness);

        if (directionalLight != null)
        {
            directionalLight.color = Color.Lerp(infernoSunColor, new Color(0.95f, 0.25f, 0.16f, 1f), currentBossDarkness);
            directionalLight.intensity = Mathf.Lerp(infernoSunIntensity, 0.95f, currentBossDarkness);
        }
    }

    private void SetTonemappingMode(TonemappingMode mode)
    {
        if (globalVolume == null || globalVolume.profile == null) return;
        if (globalVolume.profile.TryGet(out Tonemapping tm))
        {
            tm.active = true;
            tm.mode.overrideState = true;
            tm.mode.value = mode;
        }
    }

    /// <summary>
    /// Populates Arena_Inferno at (0, 0, 0) with obsidian ground, lava sea, volcanic cliffs,
    /// ruins, braziers, glowing crystals, and lava lights if not already populated.
    /// </summary>
    private void EnsureInfernoArenaBuilt()
    {
        if (infernoBuilt) return;

        if (arenaInfernoRoot == null)
        {
            arenaInfernoRoot = new GameObject("Arena_Inferno");
            arenaInfernoRoot.transform.position = Vector3.zero;
        }

        // If Arena_Inferno already has children baked in the scene, don't duplicate
        if (arenaInfernoRoot.transform.childCount > 0)
        {
            infernoBuilt = true;
            return;
        }

        infernoBuilt = true;
        Transform root = arenaInfernoRoot.transform;

        // Match player ground height (XRRig stands around Y ~ 0..1.8; keep walkable obsidian floor at Y = 0.0)
        float floorY = 0.0f;

        // 1. Elevated Walkable Volcanic Battle Platform (diameter 60m, top at Y = 0.0, rising 2.2m above the lava)
        // Placed on Layer 6 (Teleport layer, m_Bits = 64) so player can teleport strictly onto this platform
        GameObject islandObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        islandObj.name = "Inferno_ObsidianBattleIsland";
        islandObj.layer = 6; // Teleport layer
        islandObj.transform.SetParent(root, false);
        islandObj.transform.localPosition = new Vector3(0f, floorY - 1.5f, 0f);
        islandObj.transform.localScale = new Vector3(60f, 1.5f, 60f);

        // Replace default capsule collider with a clean flat-topped MeshCollider matching the cylinder top at Y = 0.0
        Collider defaultCol = islandObj.GetComponent<Collider>();
        if (defaultCol != null) Destroy(defaultCol);
        MeshCollider platformCol = islandObj.AddComponent<MeshCollider>();
        platformCol.convex = true;

        Renderer floorRend = islandObj.GetComponent<Renderer>();
        if (floorRend != null)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");
            Material obsidianMat = new Material(urpLit);
            obsidianMat.color = new Color(0.28f, 0.21f, 0.20f, 1f);
            if (obsidianMat.HasProperty("_BaseColor")) obsidianMat.SetColor("_BaseColor", new Color(0.28f, 0.21f, 0.20f, 1f));
            if (obsidianMat.HasProperty("_Smoothness")) obsidianMat.SetFloat("_Smoothness", 0.22f);
            floorRend.sharedMaterial = obsidianMat;
        }

        // 2. Visible Glowing Lava Sea 2.2 meters BELOW the battle platform (Layer 0 = non-teleportable blocker)
        GameObject lavaPlane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        lavaPlane.name = "Inferno_LavaSea";
        lavaPlane.layer = 0; // Default layer (blocks teleport arc as invalid red target)
        lavaPlane.transform.SetParent(root, false);
        lavaPlane.transform.localPosition = new Vector3(0f, floorY - 2.2f, 0f);
        lavaPlane.transform.localScale = new Vector3(48f, 1f, 48f);
        Renderer lavaRend = lavaPlane.GetComponent<Renderer>();
        if (lavaRend != null)
        {
            if (infernoLavaMaterial != null)
            {
                lavaRend.sharedMaterial = infernoLavaMaterial;
            }
            else
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                Material fallbackLava = new Material(urpLit != null ? urpLit : Shader.Find("Standard"));
                Color lavaColColor = new Color(1.0f, 0.34f, 0.05f, 1f);
                fallbackLava.color = lavaColColor;
                fallbackLava.EnableKeyword("_EMISSION");
                fallbackLava.SetColor("_EmissionColor", lavaColColor * 3.5f);
                lavaRend.sharedMaterial = fallbackLava;
            }
        }

        // 3. Outer Ring of Obsidian Cliffs (2x wider caldera: radius 96-108m, height 38-48m)
        if (cliffPrefabs != null && cliffPrefabs.Length > 0)
        {
            int cliffCount = 16;
            for (int i = 0; i < cliffCount; i++)
            {
                GameObject prefab = cliffPrefabs[i % cliffPrefabs.Length];
                if (prefab == null) continue;
                float angle = i * (360f / cliffCount) * Mathf.Deg2Rad;
                float radius = (i % 2 == 0) ? 96f : 108f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, floorY - 1.0f, Mathf.Sin(angle) * radius);
                GameObject cliff = Instantiate(prefab, root);
                cliff.name = $"Inferno_Cliff_{i + 1}";
                PlaceAndFitProp(cliff, 38f + (i % 3) * 5f, pos, -angle * Mathf.Rad2Deg + 90f);
            }
        }

        // 4. Mid-Ring Ruins, Broken Columns & Crags (2x wider: radius 38-64m)
        if (ruinColumnPrefabs != null && ruinColumnPrefabs.Length > 0)
        {
            int ruinCount = 10;
            for (int i = 0; i < ruinCount; i++)
            {
                GameObject prefab = ruinColumnPrefabs[i % ruinColumnPrefabs.Length];
                if (prefab == null) continue;
                float angle = (i * (360f / ruinCount) + 18f) * Mathf.Deg2Rad;
                float radius = (i % 2 == 0) ? 38f : 46f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, floorY, Mathf.Sin(angle) * radius);
                GameObject ruin = Instantiate(prefab, root);
                ruin.name = $"Inferno_Ruin_{i + 1}";
                PlaceAndFitProp(ruin, 12.0f, pos, i * 36f);
            }
        }

        if (cragPrefabs != null && cragPrefabs.Length > 0)
        {
            for (int i = 0; i < 8; i++)
            {
                GameObject prefab = cragPrefabs[i % cragPrefabs.Length];
                if (prefab == null) continue;
                float angle = (i * 45f + 10f) * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * 64f, floorY - 0.5f, Mathf.Sin(angle) * 64f);
                GameObject crag = Instantiate(prefab, root);
                crag.name = $"Inferno_Crag_{i + 1}";
                PlaceAndFitProp(crag, 18.0f, pos, i * 67f);
            }
        }

        // 5. Braziers, Glowing Crystals, Rocks & Warm Lava Lights around the 2x larger island edge (radius 27-50m)
        for (int i = 0; i < 8; i++)
        {
            float angle = i * 45f * Mathf.Deg2Rad;
            Vector3 brazierPos = new Vector3(Mathf.Cos(angle) * 27.0f, floorY, Mathf.Sin(angle) * 27.0f);

            if (brazierPrefab != null)
            {
                GameObject brazier = Instantiate(brazierPrefab, root);
                brazier.name = $"Inferno_Brazier_{i + 1}";
                PlaceAndFitProp(brazier, 3.2f, brazierPos, i * 45f);
            }

            if (i % 2 == 0)
            {
                GameObject lightGo = new GameObject($"Inferno_LavaLight_{i + 1}");
                lightGo.transform.SetParent(root, false);
                lightGo.transform.localPosition = brazierPos + Vector3.up * 4.5f;
                Light l = lightGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.45f, 0.14f, 1f);
                l.intensity = 12.0f;
                l.range = 42f;
                l.shadows = LightShadows.None;
            }

            if (crystalPrefabs != null && crystalPrefabs.Length > 0)
            {
                GameObject cPrefab = crystalPrefabs[i % crystalPrefabs.Length];
                if (cPrefab != null)
                {
                    float cAngle = angle + 0.39f;
                    Vector3 cPos = new Vector3(Mathf.Cos(cAngle) * 32.0f, floorY, Mathf.Sin(cAngle) * 32.0f);
                    GameObject crystal = Instantiate(cPrefab, root);
                    crystal.name = $"Inferno_Crystal_{i + 1}";
                    PlaceAndFitProp(crystal, 4.2f, cPos, i * 45f);
                }
            }

            if (rockBigPrefabs != null && rockBigPrefabs.Length > 0)
            {
                GameObject rPrefab = rockBigPrefabs[i % rockBigPrefabs.Length];
                if (rPrefab != null)
                {
                    float rAngle = angle + 0.20f;
                    Vector3 rPos = new Vector3(Mathf.Cos(rAngle) * 50f, floorY - 0.3f, Mathf.Sin(rAngle) * 50f);
                    GameObject rock = Instantiate(rPrefab, root);
                    rock.name = $"Inferno_Rock_{i + 1}";
                    PlaceAndFitProp(rock, 8.0f, rPos, i * 57f);
                }
            }
        }

        // 6. Ambient Volcanic Smoke Plumes (spread across 2x larger caldera)
        if (smokeVfxPrefab != null)
        {
            Vector3[] smokePositions =
            {
                new Vector3(32f, floorY + 0.5f, 28f),
                new Vector3(-36f, floorY + 0.5f, -30f)
            };
            for (int i = 0; i < smokePositions.Length; i++)
            {
                GameObject smoke = Instantiate(smokeVfxPrefab, root);
                smoke.name = $"Inferno_Smoke_{i + 1}";
                smoke.transform.localPosition = smokePositions[i];
            }
        }
    }

    /// <summary>
    /// Normalizes any Inferno World Free prefab using its actual Renderer bounds to an exact
    /// desired height, aligns its bottom flush with targetGroundPos.y, and disables decorative
    /// colliders so the player can never get stuck inside rock meshes.
    /// </summary>
    private void PlaceAndFitProp(GameObject instance, float desiredHeight, Vector3 targetGroundPos, float yawDegrees)
    {
        if (instance == null) return;

        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
        instance.transform.localScale = Vector3.one;

        // Disable colliders on decorative arena props so player never clips/traps inside them
        Collider[] cols = instance.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null) cols[i].enabled = false;
        }

        Renderer[] rends = instance.GetComponentsInChildren<Renderer>(true);
        if (rends.Length == 0)
        {
            instance.transform.localPosition = targetGroundPos;
            return;
        }

        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            b.Encapsulate(rends[i].bounds);
        }

        float maxDim = Mathf.Max(b.size.y, 0.25f);
        float uniformScale = Mathf.Clamp(desiredHeight / maxDim, 0.05f, 3.0f);
        instance.transform.localScale = Vector3.one * uniformScale;

        // Re-evaluate bounds after scaling and align bottom-center onto targetGroundPos
        b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            b.Encapsulate(rends[i].bounds);
        }

        Vector3 offsetToCenterBottom = new Vector3(
            targetGroundPos.x - b.center.x,
            targetGroundPos.y - b.min.y,
            targetGroundPos.z - b.center.z
        );
        instance.transform.position += offsetToCenterBottom;
    }
}
