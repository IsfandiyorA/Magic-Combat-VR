using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Elemental projectile fired by Inferno Arena dragons:
/// Fire (Usurper), Poison DoT 3s (Terror Bringer), Water (Soul Eater), and Inferno Boulder (Nightmare).
/// All projectiles can be blocked by the player's Magic Shield with sound, flash, and VR haptics.
/// </summary>
public class DragonProjectile : MonoBehaviour
{
    public enum ElementType
    {
        Fire = 0,
        Poison = 1,
        Water = 2,
        Boulder = 3
    }

    public static readonly List<DragonProjectile> ActiveProjectiles = new List<DragonProjectile>(32);

    private ElementType element;
    private Vector3 velocity;
    private float damage;
    private float lifetime;
    private float gravity;
    private AudioClip impactClip;
    private GameObject visualInstance;
    private Light projLight;

    private static Material fireMat;
    private static Material poisonMat;
    private static Material waterMat;
    private static Material boulderFallbackMat;

    public static void Spawn(
        ElementType elementType,
        Vector3 startPos,
        Vector3 targetPos,
        float speed,
        float dmg,
        GameObject boulderPrefab,
        AudioClip castClip,
        AudioClip hitClip)
    {
        GameObject go = new GameObject($"DragonProjectile_{elementType}");
        go.layer = 2; // Ignore Raycast
        go.transform.position = startPos;

        DragonProjectile proj = go.AddComponent<DragonProjectile>();
        proj.Initialize(elementType, startPos, targetPos, speed, dmg, boulderPrefab, hitClip);

        if (castClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(castClip, startPos, 0.9f, Random.Range(0.9f, 1.12f), 2.0f, 35f);
        }
    }

    public static void ClearAllActive()
    {
        for (int i = ActiveProjectiles.Count - 1; i >= 0; i--)
        {
            if (ActiveProjectiles[i] != null)
            {
                Destroy(ActiveProjectiles[i].gameObject);
            }
        }
        ActiveProjectiles.Clear();
    }

    private void OnEnable()
    {
        if (!ActiveProjectiles.Contains(this))
            ActiveProjectiles.Add(this);
    }

    private void OnDisable()
    {
        ActiveProjectiles.Remove(this);
    }

    private void Initialize(
        ElementType elementType,
        Vector3 startPos,
        Vector3 targetPos,
        float speed,
        float dmg,
        GameObject boulderPrefab,
        AudioClip hitClip)
    {
        element = elementType;
        damage = dmg;
        impactClip = hitClip;
        lifetime = 7.0f;

        Vector3 toTarget = targetPos - startPos;
        float dist = Mathf.Max(0.5f, toTarget.magnitude);

        if (element == ElementType.Boulder)
        {
            // Slight ballistic arc for thrown rocks/boulders
            gravity = 6.5f;
            float flightTime = dist / Mathf.Max(6f, speed);
            Vector3 horizontal = new Vector3(toTarget.x, 0f, toTarget.z) / flightTime;
            float vy = (toTarget.y + 0.5f * gravity * flightTime * flightTime) / flightTime;
            velocity = new Vector3(horizontal.x, vy, horizontal.z);
        }
        else
        {
            gravity = 0f;
            velocity = toTarget.normalized * speed;
        }

        BuildVisual(boulderPrefab);
    }

    private void BuildVisual(GameObject boulderPrefab)
    {
        Color glowColor = GetElementColor(element);

        if (element == ElementType.Boulder && boulderPrefab != null)
        {
            visualInstance = Instantiate(boulderPrefab, transform);
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localScale = Vector3.one * 0.55f;
            Collider[] cols = visualInstance.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) cols[i].enabled = false;
            }
        }
        else
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "ProjectileMesh";
            sphere.layer = 2;
            sphere.transform.SetParent(transform, false);
            sphere.transform.localScale = element == ElementType.Boulder ? Vector3.one * 0.65f : Vector3.one * 0.48f;
            Collider c = sphere.GetComponent<Collider>();
            if (c != null) Destroy(c);

            Renderer rend = sphere.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = GetSharedElementMaterial(element, glowColor);
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            visualInstance = sphere;
        }

        GameObject lightGo = new GameObject("ProjectileLight");
        lightGo.transform.SetParent(transform, false);
        projLight = lightGo.AddComponent<Light>();
        projLight.type = LightType.Point;
        projLight.color = glowColor;
        projLight.intensity = element == ElementType.Boulder ? 1.8f : 3.2f;
        projLight.range = 4.2f;
        projLight.shadows = LightShadows.None;
    }

    private static Color GetElementColor(ElementType type)
    {
        switch (type)
        {
            case ElementType.Fire: return new Color(1.0f, 0.38f, 0.08f, 1f);
            case ElementType.Poison: return new Color(0.22f, 0.95f, 0.18f, 1f);
            case ElementType.Water: return new Color(0.16f, 0.68f, 1.0f, 1f);
            default: return new Color(0.75f, 0.35f, 0.18f, 1f);
        }
    }

    private static Material GetSharedElementMaterial(ElementType type, Color c)
    {
        switch (type)
        {
            case ElementType.Fire:
                if (fireMat == null) fireMat = CreateUnlitMat(c);
                return fireMat;
            case ElementType.Poison:
                if (poisonMat == null) poisonMat = CreateUnlitMat(c);
                return poisonMat;
            case ElementType.Water:
                if (waterMat == null) waterMat = CreateUnlitMat(c);
                return waterMat;
            default:
                if (boulderFallbackMat == null) boulderFallbackMat = CreateUnlitMat(new Color(0.32f, 0.24f, 0.20f, 1f));
                return boulderFallbackMat;
        }
    }

    private static Material CreateUnlitMat(Color c)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Sprites/Default");
        Material mat = new Material(sh);
        mat.color = c;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        return mat;
    }

    private void Update()
    {
        if (!GameProgressionManager.IsGameActive)
        {
            Destroy(gameObject);
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        lifetime -= dt;
        if (lifetime <= 0f)
        {
            Destroy(gameObject);
            return;
        }

        if (gravity > 0f)
        {
            velocity.y -= gravity * dt;
        }

        Vector3 prevPos = transform.position;
        Vector3 nextPos = prevPos + velocity * dt;
        transform.position = nextPos;

        if (visualInstance != null)
        {
            visualInstance.transform.Rotate(new Vector3(220f, 180f, 90f) * dt, Space.Self);
        }

        // 1. Check Player & Magic Shield collision
        Transform head = Camera.main != null ? Camera.main.transform : null;
        PlayerHealth playerHealth = GameProgressionManager.Instance != null
            ? GameProgressionManager.Instance.playerHealth
            : Object.FindAnyObjectByType<PlayerHealth>();

        if (head != null)
        {
            Vector3 playerCenter = head.position - Vector3.up * 0.25f;
            float distToPlayer = Vector3.Distance(nextPos, playerCenter);

            // Check Magic Shield dome block first (radius ~1.55m around player when active)
            if (ShieldFollow.IsShieldActive && distToPlayer <= 1.65f)
            {
                if (playerHealth != null)
                {
                    playerHealth.NotifyShieldBlockedAttack(nextPos);
                }
                SpawnImpactFeedback(nextPos, new Color(0.3f, 0.85f, 1f, 1f));
                Destroy(gameObject);
                return;
            }

            // Direct hit on Player
            if (distToPlayer <= 0.72f)
            {
                if (playerHealth != null)
                {
                    playerHealth.TakeDamage(damage);
                    if (element == ElementType.Poison && !ShieldFollow.IsShieldActive)
                    {
                        // Poison DoT: 5 damage per second for 3 seconds
                        playerHealth.ApplyPoison(5f, 3.0f);
                    }
                }

                SpawnImpactFeedback(nextPos, GetElementColor(element));
                Destroy(gameObject);
                return;
            }
        }

        // 2. Check world / shield collider hit along step
        Vector3 step = nextPos - prevPos;
        float stepDist = step.magnitude;
        if (stepDist > 0.001f && Physics.Raycast(prevPos, step / stepDist, out RaycastHit hit, stepDist + 0.2f, ~(1 << 2)))
        {
            if (hit.collider.CompareTag("Shield"))
            {
                if (playerHealth != null)
                {
                    playerHealth.NotifyShieldBlockedAttack(hit.point);
                }
                SpawnImpactFeedback(hit.point, new Color(0.3f, 0.85f, 1f, 1f));
                Destroy(gameObject);
                return;
            }

            // Ignore hitting dragons/enemies
            if (hit.collider.GetComponentInParent<EnemyHealth>() == null &&
                hit.collider.GetComponentInParent<BossShieldCrystal>() == null)
            {
                SpawnImpactFeedback(hit.point, GetElementColor(element));
                Destroy(gameObject);
                return;
            }
        }

        if (nextPos.y < -1.5f)
        {
            Destroy(gameObject);
        }
    }

    private void SpawnImpactFeedback(Vector3 pos, Color c)
    {
        ObjectPoolManager.SpawnLightFlash(pos, c, 4.5f, 5.5f, 0.30f);
        if (element == ElementType.Water)
        {
            ObjectPoolManager.SpawnIceShatterEffect(pos);
        }
        else if (element == ElementType.Fire)
        {
            ObjectPoolManager.SpawnSteamExplosionEffect(pos, 1.8f);
        }

        if (impactClip != null)
        {
            ObjectPoolManager.Play3DSoundAtPoint(impactClip, pos, 0.85f, Random.Range(0.92f, 1.08f), 1.5f, 28f);
        }
    }
}
