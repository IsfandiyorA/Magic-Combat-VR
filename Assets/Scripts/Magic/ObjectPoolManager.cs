using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.SceneManagement;

/// <summary>
/// Универсальный менеджер пулов объектов (ObjectPool), 3D-звуков, боевых вспышек света
/// и процедурных VFX (ледяные осколки Shatter и волна Frost Nova) для автономного VR (Meta Quest 2/3, URP).
/// </summary>
public static class ObjectPoolManager
{
    private static readonly Dictionary<GameObject, ObjectPool<GameObject>> poolsByPrefab = new Dictionary<GameObject, ObjectPool<GameObject>>();
    private static readonly Dictionary<GameObject, ObjectPool<GameObject>> poolByInstance = new Dictionary<GameObject, ObjectPool<GameObject>>();
    private static readonly HashSet<GameObject> pooledInstancesInWaiting = new HashSet<GameObject>();

    private static readonly Stack<Pooled3DAudio> audioPool = new Stack<Pooled3DAudio>(16);
    private static readonly Stack<PooledLightFlash> lightFlashPool = new Stack<PooledLightFlash>(8);
    private static readonly Stack<PooledParticleBurst> iceShatterPool = new Stack<PooledParticleBurst>(6);
    private static readonly Stack<PooledParticleBurst> frostNovaPool = new Stack<PooledParticleBurst>(4);
    private static readonly Stack<PooledParticleBurst> steamExplosionPool = new Stack<PooledParticleBurst>(4);
    private static readonly Stack<PooledParticleBurst> healBurstPool = new Stack<PooledParticleBurst>(4);

    private static Material cachedParticleMaterial;
    private static bool isInitialized;

    private static void EnsureInitialized()
    {
        if (isInitialized) return;
        isInitialized = true;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
    }

    private static void OnSceneUnloaded(Scene scene)
    {
        ClearAllPools();
    }

    public static void ClearAllPools()
    {
        poolsByPrefab.Clear();
        poolByInstance.Clear();
        pooledInstancesInWaiting.Clear();
        audioPool.Clear();
        lightFlashPool.Clear();
        iceShatterPool.Clear();
        frostNovaPool.Clear();
        steamExplosionPool.Clear();
        healBurstPool.Clear();
    }

    public static Material GetAdditiveParticleMaterial()
    {
        if (cachedParticleMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            cachedParticleMaterial = new Material(shader);
            cachedParticleMaterial.color = Color.white;
        }
        return cachedParticleMaterial;
    }

    private static ObjectPool<GameObject> GetOrCreatePool(GameObject prefab, int defaultCapacity = 8, int maxSize = 64)
    {
        EnsureInitialized();

        if (!poolsByPrefab.TryGetValue(prefab, out ObjectPool<GameObject> pool))
        {
            pool = new ObjectPool<GameObject>(
                createFunc: () =>
                {
                    GameObject instance = Object.Instantiate(prefab);
                    return instance;
                },
                actionOnGet: instance =>
                {
                    if (instance != null)
                    {
                        pooledInstancesInWaiting.Remove(instance);
                    }
                },
                actionOnRelease: instance =>
                {
                    if (instance != null)
                    {
                        instance.SetActive(false);
                    }
                },
                actionOnDestroy: instance =>
                {
                    if (instance != null)
                    {
                        poolByInstance.Remove(instance);
                        pooledInstancesInWaiting.Remove(instance);
                        Object.Destroy(instance);
                    }
                },
                collectionCheck: false,
                defaultCapacity: defaultCapacity,
                maxSize: maxSize
            );

            poolsByPrefab[prefab] = pool;
        }

        return pool;
    }

    /// <summary>
    /// Предварительное создание объектов в пуле на старте сцены.
    /// </summary>
    public static void Prewarm(GameObject prefab, int count)
    {
        if (prefab == null || count <= 0) return;

        ObjectPool<GameObject> pool = GetOrCreatePool(prefab, Mathf.Max(count, 8), Mathf.Max(count * 4, 64));
        List<GameObject> temp = new List<GameObject>(count);

        for (int i = 0; i < count; i++)
        {
            GameObject instance = GetValidInstance(pool, prefab);
            temp.Add(instance);
        }

        for (int i = 0; i < temp.Count; i++)
        {
            Release(temp[i]);
        }
    }

    private static GameObject GetValidInstance(ObjectPool<GameObject> pool, GameObject prefab)
    {
        GameObject instance = null;
        int safety = 0;

        while (instance == null && safety < 128)
        {
            instance = pool.Get();
            safety++;
        }

        if (instance == null)
        {
            instance = Object.Instantiate(prefab);
        }

        poolByInstance[instance] = pool;
        pooledInstancesInWaiting.Remove(instance);
        return instance;
    }

    /// <summary>
    /// Взять объект из пула, установить его позицию и поворот, и активировать.
    /// </summary>
    public static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null) return null;

        ObjectPool<GameObject> pool = GetOrCreatePool(prefab);
        GameObject instance = GetValidInstance(pool, prefab);

        if (instance.activeSelf)
        {
            instance.SetActive(false);
        }

        Transform tr = instance.transform;
        tr.SetPositionAndRotation(position, rotation);
        instance.SetActive(true);

        return instance;
    }

    /// <summary>
    /// Взять объект из пула и автоматически вернуть его обратно через заданное время (для VFX взрывов и т.п.).
    /// </summary>
    public static GameObject SpawnWithTimeout(GameObject prefab, Vector3 position, Quaternion rotation, float duration)
    {
        GameObject instance = Spawn(prefab, position, rotation);
        if (instance == null) return null;

        TimedPoolRelease releaser = instance.GetComponent<TimedPoolRelease>();
        if (releaser == null)
        {
            releaser = instance.AddComponent<TimedPoolRelease>();
        }
        releaser.Init(duration);

        return instance;
    }

    /// <summary>
    /// Вернуть объект обратно в пул (вместо Destroy).
    /// </summary>
    public static void Release(GameObject instance)
    {
        if (instance == null) return;

        if (pooledInstancesInWaiting.Contains(instance))
        {
            return;
        }

        if (poolByInstance.TryGetValue(instance, out ObjectPool<GameObject> pool))
        {
            pooledInstancesInWaiting.Add(instance);
            pool.Release(instance);
        }
        else
        {
            Object.Destroy(instance);
        }
    }

    // =========================================================================
    // 3D SPATIAL AUDIO HELPER (ПУЛ 3D-ЗВУКОВ БЕЗ GC ALLOC)
    // =========================================================================

    /// <summary>
    /// Настраивает AudioSource для полноценного 3D-позиционирования в VR (Spatial Blend = 1.0).
    /// </summary>
    public static void Configure3DAudioSource(AudioSource source, bool loop = false, float minDistance = 1.5f, float maxDistance = 28f)
    {
        if (source == null) return;
        source.playOnAwake = false;
        source.spatialBlend = 1.0f; // 100% 3D звук
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.dopplerLevel = 0f;
        source.loop = loop;
    }

    /// <summary>
    /// Проигрывает одноразовый 3D-звук в заданной точке мира через пул.
    /// Безопасен к null-ссылкам на AudioClip.
    /// </summary>
    public static void Play3DSoundAtPoint(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f, float minDistance = 1.8f, float maxDistance = 30f)
    {
        if (clip == null) return;
        EnsureInitialized();

        Pooled3DAudio pooledAudio = null;
        while (audioPool.Count > 0 && pooledAudio == null)
        {
            pooledAudio = audioPool.Pop();
        }

        if (pooledAudio == null)
        {
            GameObject go = new GameObject("Pooled3DAudio");
            AudioSource src = go.AddComponent<AudioSource>();
            Configure3DAudioSource(src, false, minDistance, maxDistance);
            pooledAudio = go.AddComponent<Pooled3DAudio>();
            pooledAudio.InitSource(src);
        }

        pooledAudio.Play(clip, position, volume, pitch, minDistance, maxDistance);
    }

    internal static void ReturnAudioToPool(Pooled3DAudio pooledAudio)
    {
        if (pooledAudio == null) return;
        pooledAudio.gameObject.SetActive(false);
        audioPool.Push(pooledAudio);
    }

    // =========================================================================
    // БОЕВЫЕ ВСПЫШКИ СВЕТА (POINT LIGHT FLASH ЧЕРЕЗ ПУЛ)
    // =========================================================================

    public static void SpawnLightFlash(Vector3 position, Color color, float startIntensity = 4.5f, float range = 6f, float duration = 0.32f)
    {
        EnsureInitialized();

        PooledLightFlash flash = null;
        while (lightFlashPool.Count > 0 && flash == null)
        {
            flash = lightFlashPool.Pop();
        }

        if (flash == null)
        {
            GameObject go = new GameObject("PooledCombatLightFlash");
            Light pointLight = go.AddComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.shadows = LightShadows.None;
            pointLight.renderMode = LightRenderMode.ForcePixel;
            flash = go.AddComponent<PooledLightFlash>();
            flash.InitLight(pointLight);
        }

        flash.Trigger(position, color, startIntensity, range, duration);
    }

    internal static void ReturnLightFlashToPool(PooledLightFlash flash)
    {
        if (flash == null) return;
        flash.gameObject.SetActive(false);
        lightFlashPool.Push(flash);
    }

    // =========================================================================
    // ПРОЦЕДУРНЫЕ ЭФФЕКТЫ ЗАМОРОЗКИ И РАСКАЛЫВАНИЯ ЛЬДА (SHATTER / FROST NOVA)
    // =========================================================================

    /// <summary>
    /// Спавнит эффект раскалывания замороженного орка на ледяные осколки (ParticleSystem + вспышка света).
    /// </summary>
    public static void SpawnIceShatterEffect(Vector3 position)
    {
        EnsureInitialized();

        SpawnLightFlash(position + Vector3.up * 1.0f, new Color(0.35f, 0.88f, 1f, 1f), 5.0f, 6.5f, 0.4f);

        PooledParticleBurst burst = null;
        while (iceShatterPool.Count > 0 && burst == null)
        {
            burst = iceShatterPool.Pop();
        }

        if (burst == null)
        {
            burst = CreateIceShatterParticleBurst();
        }

        burst.PlayBurst(position + Vector3.up * 1.0f, 1.3f, isFrostNova: false);
    }

    /// <summary>
    /// Спавнит визуальную ледяную волну (Frost Nova) вокруг точки каста.
    /// </summary>
    public static void SpawnFrostNovaEffect(Vector3 center, float radius)
    {
        EnsureInitialized();

        SpawnLightFlash(center + Vector3.up * 0.5f, new Color(0.3f, 0.85f, 1f, 1f), 5.5f, radius + 2f, 0.55f);

        PooledParticleBurst nova = null;
        while (frostNovaPool.Count > 0 && nova == null)
        {
            nova = frostNovaPool.Pop();
        }

        if (nova == null)
        {
            nova = CreateFrostNovaParticleBurst(radius);
        }

        nova.PlayBurst(center + Vector3.up * 0.15f, 1.4f, isFrostNova: true);
    }

    /// <summary>
    /// Спавнит взрыв горячего пара по площади (Комбо «Термический шок»: Заморозка + Фаербол).
    /// </summary>
    public static void SpawnSteamExplosionEffect(Vector3 center, float radius = 3.0f)
    {
        EnsureInitialized();

        SpawnLightFlash(center + Vector3.up * 0.8f, new Color(0.75f, 0.92f, 1f, 1f), 6.0f, radius + 3.0f, 0.45f);

        PooledParticleBurst steam = null;
        while (steamExplosionPool.Count > 0 && steam == null)
        {
            steam = steamExplosionPool.Pop();
        }

        if (steam == null)
        {
            steam = CreateSteamExplosionParticleBurst(radius);
        }

        steam.PlayBurst(center + Vector3.up * 0.8f, 1.2f, isFrostNova: false, poolCategory: 2);
    }

    /// <summary>
    /// Спавнит эффект исцеления (зелёно-золотые частицы + вспышка света) при подборе Руны лечения.
    /// </summary>
    public static void SpawnHealEffect(Vector3 position)
    {
        EnsureInitialized();

        SpawnLightFlash(position + Vector3.up * 0.5f, new Color(0.25f, 1f, 0.45f, 1f), 4.2f, 5.0f, 0.5f);

        PooledParticleBurst heal = null;
        while (healBurstPool.Count > 0 && heal == null)
        {
            heal = healBurstPool.Pop();
        }

        if (heal == null)
        {
            heal = CreateHealParticleBurst();
        }

        heal.PlayBurst(position, 1.15f, isFrostNova: false, poolCategory: 3);
    }

    internal static void ReturnParticleBurstToPool(PooledParticleBurst burst, bool isFrostNova, int poolCategory = 0)
    {
        if (burst == null) return;
        burst.gameObject.SetActive(false);
        if (poolCategory == 2)
            steamExplosionPool.Push(burst);
        else if (poolCategory == 3)
            healBurstPool.Push(burst);
        else if (isFrostNova)
            frostNovaPool.Push(burst);
        else
            iceShatterPool.Push(burst);
    }

    private static PooledParticleBurst CreateIceShatterParticleBurst()
    {
        GameObject go = new GameObject("PooledIceShatterVFX");
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1.0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.gravityModifier = 1.4f;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.55f, 0.92f, 1f, 1f),
            new Color(0.85f, 0.98f, 1f, 1f)
        );
        main.maxParticles = 60;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 38, 48) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.45f;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Mesh;
        GameObject tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Mesh cubeMesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
        Object.Destroy(tempCube);
        psr.mesh = cubeMesh;
        psr.sharedMaterial = GetAdditiveParticleMaterial();

        PooledParticleBurst burst = go.AddComponent<PooledParticleBurst>();
        burst.Init(ps);
        return burst;
    }

    private static PooledParticleBurst CreateFrostNovaParticleBurst(float radius)
    {
        GameObject go = new GameObject("PooledFrostNovaVFX");
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1.1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.1f, radius * 1.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
        main.gravityModifier = -0.1f;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.35f, 0.85f, 1f, 0.95f),
            new Color(0.8f, 0.96f, 1f, 0.95f)
        );
        main.maxParticles = 80;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 55, 70) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.35f;
        shape.rotation = new Vector3(90f, 0f, 0f);

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = GetAdditiveParticleMaterial();

        PooledParticleBurst burst = go.AddComponent<PooledParticleBurst>();
        burst.Init(ps);
        return burst;
    }

    private static PooledParticleBurst CreateSteamExplosionParticleBurst(float radius)
    {
        GameObject go = new GameObject("PooledThermalShockSteamVFX");
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1.0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.4f, radius * 2.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        main.gravityModifier = -0.35f;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.75f, 0.95f, 1f, 0.85f),
            new Color(1f, 0.85f, 0.65f, 0.85f)
        );
        main.maxParticles = 70;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 45, 60) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.5f;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 0f));

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = GetAdditiveParticleMaterial();

        PooledParticleBurst burst = go.AddComponent<PooledParticleBurst>();
        burst.Init(ps);
        return burst;
    }

    private static PooledParticleBurst CreateHealParticleBurst()
    {
        GameObject go = new GameObject("PooledHealRuneVFX");
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1.0f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
        main.gravityModifier = -0.6f;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.2f, 1f, 0.45f, 1f),
            new Color(1f, 0.92f, 0.25f, 1f)
        );
        main.maxParticles = 50;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 30, 42) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.4f;

        var sizeOverLifetime = ps.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = GetAdditiveParticleMaterial();

        PooledParticleBurst burst = go.AddComponent<PooledParticleBurst>();
        burst.Init(ps);
        return burst;
    }
}

/// <summary>
/// Компонент пула для воспроизведения 3D-звуков в точке мира.
/// </summary>
public class Pooled3DAudio : MonoBehaviour
{
    private AudioSource audioSource;
    private float timer;
    private bool isPlaying;

    public void InitSource(AudioSource src)
    {
        audioSource = src;
    }

    public void Play(AudioClip clip, Vector3 position, float volume, float pitch, float minDistance, float maxDistance)
    {
        if (audioSource == null) audioSource = GetComponent<AudioSource>();

        transform.position = position;
        gameObject.SetActive(true);

        audioSource.spatialBlend = 1.0f;
        audioSource.minDistance = minDistance;
        audioSource.maxDistance = maxDistance;
        audioSource.volume = Mathf.Clamp01(volume);
        audioSource.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
        audioSource.clip = clip;
        audioSource.Play();

        timer = (clip.length / Mathf.Max(0.1f, Mathf.Abs(audioSource.pitch))) + 0.05f;
        isPlaying = true;
    }

    private void Update()
    {
        if (!isPlaying) return;
        timer -= Time.unscaledDeltaTime;
        if (timer <= 0f)
        {
            isPlaying = false;
            if (audioSource != null) audioSource.Stop();
            ObjectPoolManager.ReturnAudioToPool(this);
        }
    }
}

/// <summary>
/// Компонент пула для плавного затухания боевой вспышки Point Light.
/// </summary>
public class PooledLightFlash : MonoBehaviour
{
    private Light pointLight;
    private float duration;
    private float elapsed;
    private float initialIntensity;
    private bool isActive;

    public void InitLight(Light l)
    {
        pointLight = l;
    }

    public void Trigger(Vector3 position, Color color, float startIntensity, float range, float flashDuration)
    {
        if (pointLight == null) pointLight = GetComponent<Light>();

        transform.position = position;
        gameObject.SetActive(true);

        pointLight.color = color;
        pointLight.range = range;
        pointLight.intensity = startIntensity;

        initialIntensity = startIntensity;
        duration = Mathf.Max(0.05f, flashDuration);
        elapsed = 0f;
        isActive = true;
    }

    private void Update()
    {
        if (!isActive) return;

        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / duration);
        if (pointLight != null)
        {
            float factor = 1f - t;
            pointLight.intensity = initialIntensity * (factor * factor);
        }

        if (t >= 1f)
        {
            isActive = false;
            ObjectPoolManager.ReturnLightFlashToPool(this);
        }
    }
}

/// <summary>
/// Компонент пула для процедурных вспышек частиц (ледяные осколки Shatter и волна Frost Nova).
/// </summary>
public class PooledParticleBurst : MonoBehaviour
{
    private ParticleSystem particleSys;
    private float timer;
    private bool isRunning;
    private bool isFrostNovaEffect;
    private int categoryId;

    public void Init(ParticleSystem ps)
    {
        particleSys = ps;
    }

    public void PlayBurst(Vector3 position, float duration, bool isFrostNova, int poolCategory = 0)
    {
        if (particleSys == null) particleSys = GetComponent<ParticleSystem>();

        transform.position = position;
        gameObject.SetActive(true);

        isFrostNovaEffect = isFrostNova;
        categoryId = poolCategory;
        timer = duration;
        isRunning = true;

        if (particleSys != null)
        {
            particleSys.Clear(true);
            particleSys.Play(true);
        }
    }

    private void Update()
    {
        if (!isRunning) return;
        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            isRunning = false;
            ObjectPoolManager.ReturnParticleBurstToPool(this, isFrostNovaEffect, categoryId);
        }
    }
}

/// <summary>
/// Компонент для автоматического возврата VFX-эффектов в пул по таймеру и перезапуска систем частиц.
/// </summary>
public class TimedPoolRelease : MonoBehaviour
{
    private float timer;
    private bool isRunning;
    private ParticleSystem[] particleSystems;
    private Hun0FX.HunFXController hunFxController;
    private bool cachedComponents;

    private void CacheComponents()
    {
        if (cachedComponents) return;
        cachedComponents = true;
        hunFxController = GetComponent<Hun0FX.HunFXController>();
        particleSystems = GetComponentsInChildren<ParticleSystem>(true);
    }

    public void Init(float duration)
    {
        CacheComponents();
        timer = Mathf.Max(0.1f, duration);
        isRunning = true;

        if (hunFxController != null)
        {
            hunFxController.Play();
        }
        else if (particleSystems != null)
        {
            for (int i = 0; i < particleSystems.Length; i++)
            {
                ParticleSystem ps = particleSystems[i];
                if (ps != null)
                {
                    ps.Clear(false);
                    ps.Play(false);
                }
            }
        }
    }

    private void Update()
    {
        if (!isRunning) return;

        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            isRunning = false;
            ObjectPoolManager.Release(gameObject);
        }
    }

    private void OnDisable()
    {
        isRunning = false;
    }
}
