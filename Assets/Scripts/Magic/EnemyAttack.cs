using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class EnemyAttack : MonoBehaviour
{
    [Header("Параметры Атаки")]
    public float damage = 20f;
    public float attackRange = 2.2f;
    public float attackCooldown = 1.8f;

    [Header("Барьер Щита")]
    public float shieldBarrierRadius = 2.5f;

    [Header("3D Звуки Орка (Преследование и Атака)")]
    [Tooltip("Звук шагов или рычания орка при преследовании (рандомизация pitch 0.9 - 1.1)")]
    public AudioClip chaseStepOrGrowlClip;
    [Tooltip("Дополнительные варианты звуков шагов/рычания (необязательно)")]
    public AudioClip[] chaseStepOrGrowlVariants;
    [Range(0f, 1f)] public float chaseSoundVolume = 0.7f;
    public float stepSoundInterval = 0.55f;

    [Tooltip("Звук замаха и удара топором при атаке")]
    public AudioClip axeAttackSwingClip;
    [Range(0f, 1f)] public float attackSoundVolume = 0.95f;

    private static Transform cachedPlayerTransform;
    private static PlayerHealth cachedPlayerHealth;

    private Transform playerTransform;
    private PlayerHealth playerHealth;
    private Animator animator;
    private NavMeshAgent agent;
    private AudioSource enemyAudioSource;

    private float lastAttackTime;
    private float nextPathUpdateTime;
    private float nextStepSoundTime;
    private float hitStaggerEndTime;
    private float baseAgentSpeed = 3.0f;
    private bool isFrozen;
    private string currentState = "";

    private void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        agent = GetComponent<NavMeshAgent>();
        if (agent != null && agent.speed > 0.1f)
        {
            baseAgentSpeed = agent.speed;
        }
        EnsureAudioSource();
    }

    private void EnsureAudioSource()
    {
        if (enemyAudioSource == null)
        {
            enemyAudioSource = GetComponent<AudioSource>();
            if (enemyAudioSource == null)
            {
                enemyAudioSource = gameObject.AddComponent<AudioSource>();
            }
            ObjectPoolManager.Configure3DAudioSource(enemyAudioSource, loop: false, minDistance: 1.5f, maxDistance: 26f);
        }
    }

    private void OnEnable()
    {
        currentState = "";
        nextPathUpdateTime = 0f;
        hitStaggerEndTime = 0f;
        isFrozen = false;
        nextStepSoundTime = Time.time + Random.Range(0.1f, stepSoundInterval);
        EnsurePlayerReferences();
        EnsureAudioSource();

        if (agent != null)
        {
            float speedMul = GameProgressionManager.Instance != null
                ? GameProgressionManager.Instance.DifficultySpeedMultiplier
                : 1.0f;
            agent.speed = baseAgentSpeed * speedMul;
        }

        if (animator != null)
        {
            animator.speed = 1f;
            PlayAnimation("Idle1");
        }
    }

    public void StopForGameOver()
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
        PlayAnimation("Idle1");
    }

    private void Start()
    {
        EnsurePlayerReferences();
        PlayAnimation("Idle1");
    }

    private void EnsurePlayerReferences()
    {
        if (cachedPlayerTransform == null)
        {
            if (Camera.main != null)
            {
                cachedPlayerTransform = Camera.main.transform;
            }
            else
            {
                GameObject playerObj = GameObject.FindWithTag("Player");
                if (playerObj != null) cachedPlayerTransform = playerObj.transform;
            }
        }

        if (cachedPlayerHealth == null && cachedPlayerTransform != null)
        {
            cachedPlayerHealth = cachedPlayerTransform.GetComponentInParent<PlayerHealth>();
            if (cachedPlayerHealth == null)
            {
                cachedPlayerHealth = Object.FindAnyObjectByType<PlayerHealth>();
            }
        }

        playerTransform = cachedPlayerTransform;
        playerHealth = cachedPlayerHealth;
    }

    /// <summary>
    /// Включает или выключает состояние полной заморозки орка (NavMeshAgent.isStopped + animator.speed = 0).
    /// </summary>
    public void SetFrozen(bool frozen)
    {
        isFrozen = frozen;

        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = frozen;
            if (frozen)
            {
                agent.velocity = Vector3.zero;
            }
        }

        if (animator != null)
        {
            animator.speed = frozen ? 0f : 1f;
        }
    }

    /// <summary>
    /// Вызывается из EnemyHealth при попадании для проигрывания анимации Hit.
    /// </summary>
    public void PlayHitReaction()
    {
        if (isFrozen || animator == null) return;

        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
        }

        hitStaggerEndTime = Time.time + 0.35f;
        currentState = "Hit";
        animator.CrossFade("Hit", 0.08f, 0, 0f);
    }

    private void Update()
    {
        if (playerTransform == null)
        {
            EnsurePlayerReferences();
            if (playerTransform == null) return;
        }

        if (agent == null || !agent.isOnNavMesh) return;

        // Если игра еще не началась или игрок погиб — орки стоят в Idle1
        if (!GameProgressionManager.IsGameActive)
        {
            agent.isStopped = true;
            PlayAnimation("Idle1");
            return;
        }

        // Если орк заморожен — полностью останавливаем ИИ и анимацию
        if (isFrozen)
        {
            agent.isStopped = true;
            if (animator != null && animator.speed != 0f)
            {
                animator.speed = 0f;
            }
            return;
        }

        // Пауза на время короткой анимации получения урона (Hit)
        if (Time.time < hitStaggerEndTime)
        {
            return;
        }

        float distanceToPlayer = Vector3.Distance(transform.position, playerTransform.position);

        // 1. Остановка и удары по барьеру активного щита
        if (ShieldFollow.IsShieldActive && distanceToPlayer <= shieldBarrierRadius)
        {
            agent.isStopped = true;
            LookAtPlayer();

            if (Time.time >= lastAttackTime + attackCooldown)
            {
                PlayAnimation("Attack1");
                PlayAttackSwingSound();

                Vector3 dirToOrc = (transform.position - playerTransform.position).normalized;
                Vector3 shieldHitPoint = playerTransform.position + dirToOrc * 1.25f + Vector3.up * 0.2f;

                if (playerHealth != null)
                {
                    playerHealth.NotifyShieldBlockedAttack(shieldHitPoint);
                }
                else if (ShieldFollow.ActiveShield != null)
                {
                    ShieldFollow.ActiveShield.TriggerBlockFeedback(shieldHitPoint);
                }

                lastAttackTime = Time.time;
            }
            else if (Time.time >= lastAttackTime + 1.0f)
            {
                PlayAnimation("Idle1");
            }
            return;
        }

        // 2. Преследование игрока в обход препятствий
        if (distanceToPlayer > attackRange)
        {
            agent.isStopped = false;
            if (Time.time >= nextPathUpdateTime)
            {
                agent.SetDestination(playerTransform.position);
                nextPathUpdateTime = Time.time + 0.15f;
            }
            PlayAnimation("Walk");
            TryPlayChaseStepSound();
        }
        // 3. Атака вблизи
        else
        {
            agent.isStopped = true;
            LookAtPlayer();

            if (Time.time >= lastAttackTime + attackCooldown)
            {
                PlayAnimation("Attack1");
                PlayAttackSwingSound();
                AttackPlayer();
                lastAttackTime = Time.time;
            }
            else if (Time.time >= lastAttackTime + 1.0f)
            {
                PlayAnimation("Idle1");
            }
        }
    }

    private void TryPlayChaseStepSound()
    {
        if (Time.time < nextStepSoundTime) return;

        AudioClip clipToPlay = chaseStepOrGrowlClip;
        if (chaseStepOrGrowlVariants != null && chaseStepOrGrowlVariants.Length > 0)
        {
            AudioClip candidate = chaseStepOrGrowlVariants[Random.Range(0, chaseStepOrGrowlVariants.Length)];
            if (candidate != null) clipToPlay = candidate;
        }

        if (clipToPlay != null && enemyAudioSource != null)
        {
            enemyAudioSource.pitch = Random.Range(0.9f, 1.1f);
            enemyAudioSource.PlayOneShot(clipToPlay, chaseSoundVolume);
        }

        nextStepSoundTime = Time.time + Mathf.Max(0.25f, stepSoundInterval + Random.Range(-0.08f, 0.08f));
    }

    private void PlayAttackSwingSound()
    {
        if (axeAttackSwingClip == null) return;

        if (enemyAudioSource != null)
        {
            enemyAudioSource.pitch = Random.Range(0.9f, 1.1f);
            enemyAudioSource.PlayOneShot(axeAttackSwingClip, attackSoundVolume);
        }
        else
        {
            ObjectPoolManager.Play3DSoundAtPoint(
                axeAttackSwingClip,
                transform.position + Vector3.up * 1.2f,
                attackSoundVolume,
                Random.Range(0.9f, 1.1f)
            );
        }
    }

    private void LookAtPlayer()
    {
        Vector3 lookTarget = new Vector3(playerTransform.position.x, transform.position.y, playerTransform.position.z);
        transform.LookAt(lookTarget);
    }

    private void PlayAnimation(string stateName)
    {
        if (animator != null && currentState != stateName)
        {
            animator.CrossFade(stateName, 0.15f);
            currentState = stateName;
        }
    }

    private void AttackPlayer()
    {
        if (playerHealth == null && playerTransform != null)
        {
            playerHealth = playerTransform.GetComponentInParent<PlayerHealth>();
        }

        if (playerHealth != null)
        {
            playerHealth.TakeDamage(damage);
        }
    }
}
