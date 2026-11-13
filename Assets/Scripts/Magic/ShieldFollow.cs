using System;
using UnityEngine;

public class ShieldFollow : MonoBehaviour
{
    /// <summary>
    /// Кэшированная ссылка на активный экземпляр щита (без вызовов GameObject.FindWithTag в Update).
    /// </summary>
    public static ShieldFollow ActiveShield { get; private set; }

    /// <summary>
    /// Быстрая проверка активности купола щита (0 аллокаций памяти).
    /// </summary>
    public static bool IsShieldActive => ActiveShield != null && ActiveShield.isActiveAndEnabled;

    /// <summary>
    /// Статическое событие изменения состояния щита (true = включен, false = выключен).
    /// </summary>
    public static event Action<bool> OnShieldStateChanged;

    [Header("Позиционирование")]
    private Transform targetToFollow;
    public Vector3 offset = new Vector3(0f, -0.5f, 0f); // Сдвиг по высоте относительно головы

    [Header("3D Звуки Щита (Spatial Audio)")]
    [Tooltip("Звук активации магического щита")]
    public AudioClip shieldActivateClip;
    [Range(0f, 1f)] public float activateVolume = 0.9f;

    [Tooltip("Фоновый энергетический гул, пока щит активен")]
    public AudioClip shieldLoopClip;
    [Range(0f, 1f)] public float loopVolume = 0.55f;

    [Tooltip("Звук удара врага по куполу щита")]
    public AudioClip shieldBlockHitClip;
    [Range(0f, 1f)] public float blockHitVolume = 0.95f;

    [Header("Визуальный отклик при блокировании")]
    public Color blockFlashColor = new Color(0.25f, 0.78f, 1f, 1f);
    public float blockFlashIntensity = 3.8f;
    public float blockFlashRange = 4.5f;

    private AudioSource loopAudioSource;
    private Vector3 baseScale = new Vector3(2.5f, 2.5f, 2.5f);
    private float pulseTimer;
    private const float PulseDuration = 0.18f;

    private void Awake()
    {
        baseScale = transform.localScale;
        EnsureAudioSource();
    }

    private void EnsureAudioSource()
    {
        if (loopAudioSource == null)
        {
            loopAudioSource = GetComponent<AudioSource>();
            if (loopAudioSource == null)
            {
                loopAudioSource = gameObject.AddComponent<AudioSource>();
            }
            ObjectPoolManager.Configure3DAudioSource(loopAudioSource, loop: true, minDistance: 1.5f, maxDistance: 20f);
        }
    }

    private void OnEnable()
    {
        ActiveShield = this;
        pulseTimer = 0f;
        UpdatePosition();
        StartShieldAudio();
        OnShieldStateChanged?.Invoke(true);
    }

    private void OnDisable()
    {
        if (loopAudioSource != null && loopAudioSource.isPlaying)
        {
            loopAudioSource.Stop();
        }

        if (ActiveShield == this)
        {
            ActiveShield = null;
            OnShieldStateChanged?.Invoke(false);
        }
    }

    private void OnDestroy()
    {
        if (ActiveShield == this)
        {
            ActiveShield = null;
            OnShieldStateChanged?.Invoke(false);
        }
    }

    public void Init(Transform target, Vector3 scale)
    {
        targetToFollow = target;
        baseScale = scale;
        transform.localScale = baseScale;
        UpdatePosition();
        StartShieldAudio();
    }

    public void Init(Transform target)
    {
        Init(target, transform.localScale);
    }

    public void StartShieldAudio()
    {
        EnsureAudioSource();

        if (shieldActivateClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(shieldActivateClip, transform.position, activateVolume, 1f, 1.5f, 22f);
        }

        if (loopAudioSource != null && shieldLoopClip != null)
        {
            loopAudioSource.clip = shieldLoopClip;
            loopAudioSource.volume = loopVolume;
            loopAudioSource.loop = true;
            if (!loopAudioSource.isPlaying)
            {
                loopAudioSource.Play();
            }
        }
    }

    /// <summary>
    /// Визуальный и звуковой отклик при блокировании удара орка щитом.
    /// </summary>
    public void TriggerBlockFeedback(Vector3 hitWorldPoint, AudioClip fallbackBlockClip = null)
    {
        pulseTimer = PulseDuration;

        // Вспышка голубого света в точке удара по барьеру щита
        ObjectPoolManager.SpawnLightFlash(hitWorldPoint, blockFlashColor, blockFlashIntensity, blockFlashRange, 0.28f);

        // 3D-звук удара по магическому щиту
        AudioClip clipToPlay = shieldBlockHitClip != null ? shieldBlockHitClip : fallbackBlockClip;
        if (clipToPlay != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(
                clipToPlay,
                hitWorldPoint,
                blockHitVolume,
                UnityEngine.Random.Range(0.92f, 1.08f),
                minDistance: 1.8f,
                maxDistance: 25f
            );
        }
    }

    private void LateUpdate()
    {
        UpdatePosition();

        if (pulseTimer > 0f)
        {
            pulseTimer -= Time.deltaTime;
            float t = Mathf.Clamp01(pulseTimer / PulseDuration);
            float scaleMul = 1f + 0.045f * Mathf.Sin(t * Mathf.PI);
            transform.localScale = baseScale * scaleMul;
        }
        else
        {
            transform.localScale = baseScale;
        }
    }

    private void UpdatePosition()
    {
        if (targetToFollow != null)
        {
            // Переносим щит в точку игрока, фиксируя поворот вертикально в мире
            transform.SetPositionAndRotation(targetToFollow.position + offset, Quaternion.identity);
        }
    }

    /// <summary>
    /// Проверка, относится ли объект к куполу щита игрока.
    /// </summary>
    public static bool IsShieldObject(GameObject obj)
    {
        if (obj == null) return false;
        if (ActiveShield != null && (obj == ActiveShield.gameObject || obj.transform.IsChildOf(ActiveShield.transform)))
        {
            return true;
        }
        return obj.CompareTag("Shield") || obj.GetComponent<ShieldFollow>() != null;
    }
}
