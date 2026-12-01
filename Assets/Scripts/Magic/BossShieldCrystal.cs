using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Protective orbiting crystal summoned by the Inferno Overlord Boss at 50% HP.
/// While any crystal is active, the Boss is shielded from damage until the player shatters all 3 crystals.
/// </summary>
public class BossShieldCrystal : MonoBehaviour
{
    public static readonly List<BossShieldCrystal> ActiveCrystals = new List<BossShieldCrystal>(6);

    public float maxHealth = 60f;
    private float currentHealth;
    private Transform orbitTarget;
    private float orbitRadius = 4.2f;
    private float orbitAngle;
    private float orbitSpeed = 65f;
    private float verticalOffset = 1.5f;
    private System.Action<BossShieldCrystal> onDestroyedCallback;
    private AudioClip shatterClip;

    private static Material sharedCrystalMat;

    public static BossShieldCrystal Spawn(
        Transform bossTransform,
        float startAngleDeg,
        GameObject crystalPrefab,
        AudioClip breakClip,
        System.Action<BossShieldCrystal> onDestroyed)
    {
        GameObject go = new GameObject("BossShieldCrystal");
        go.transform.position = bossTransform.position + Vector3.up * 2f;

        SphereCollider col = go.AddComponent<SphereCollider>();
        col.radius = 1.0f;

        BossShieldCrystal crystal = go.AddComponent<BossShieldCrystal>();
        crystal.Initialize(bossTransform, startAngleDeg, crystalPrefab, breakClip, onDestroyed);
        return crystal;
    }

    public static void ClearAllActive()
    {
        for (int i = ActiveCrystals.Count - 1; i >= 0; i--)
        {
            if (ActiveCrystals[i] != null)
            {
                Destroy(ActiveCrystals[i].gameObject);
            }
        }
        ActiveCrystals.Clear();
    }

    private void OnEnable()
    {
        if (!ActiveCrystals.Contains(this))
            ActiveCrystals.Add(this);
    }

    private void OnDisable()
    {
        ActiveCrystals.Remove(this);
    }

    private void Initialize(
        Transform target,
        float startAngleDeg,
        GameObject crystalPrefab,
        AudioClip breakClip,
        System.Action<BossShieldCrystal> onDestroyed)
    {
        orbitTarget = target;
        orbitAngle = startAngleDeg;
        currentHealth = maxHealth;
        shatterClip = breakClip;
        onDestroyedCallback = onDestroyed;

        if (crystalPrefab != null)
        {
            GameObject visual = Instantiate(crystalPrefab, transform);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localScale = Vector3.one * 1.8f;
            Collider[] cols = visual.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null) cols[i].enabled = false;
            }
        }
        else
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(transform, false);
            cube.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            cube.transform.localScale = new Vector3(0.75f, 1.35f, 0.75f);
            Collider c = cube.GetComponent<Collider>();
            if (c != null) Destroy(c);

            if (sharedCrystalMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                sharedCrystalMat = new Material(sh);
                Color col = new Color(0.25f, 0.92f, 1.0f, 1f);
                sharedCrystalMat.color = col;
                sharedCrystalMat.EnableKeyword("_EMISSION");
                sharedCrystalMat.SetColor("_EmissionColor", col * 3.0f);
            }
            Renderer r = cube.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = sharedCrystalMat;
        }

        GameObject lightGo = new GameObject("ShieldCrystalLight");
        lightGo.transform.SetParent(transform, false);
        Light l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(0.25f, 0.92f, 1.0f, 1f);
        l.intensity = 3.8f;
        l.range = 5.5f;
        l.shadows = LightShadows.None;
    }

    private void Update()
    {
        if (orbitTarget == null || !orbitTarget.gameObject.activeInHierarchy)
        {
            Destroy(gameObject);
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        orbitAngle += orbitSpeed * dt;
        float rad = orbitAngle * Mathf.Deg2Rad;
        Vector3 offset = new Vector3(Mathf.Cos(rad) * orbitRadius, verticalOffset + Mathf.Sin(Time.time * 3f + rad) * 0.45f, Mathf.Sin(rad) * orbitRadius);
        transform.position = orbitTarget.position + offset;
        transform.Rotate(Vector3.up, 110f * dt, Space.World);
    }

    public void TakeDamage(float amount)
    {
        if (amount <= 0f) return;
        currentHealth -= amount;

        ObjectPoolManager.SpawnLightFlash(transform.position, new Color(0.35f, 0.95f, 1f, 1f), 4.0f, 4.5f, 0.18f);

        if (currentHealth <= 0f)
        {
            ObjectPoolManager.SpawnIceShatterEffect(transform.position);
            if (shatterClip != null)
            {
                ObjectPoolManager.Play3DSoundAtPoint(shatterClip, transform.position, 1.0f, 1.15f, 2f, 35f);
            }
            VRHaptics.SendBothHandsPulse(0.45f, 0.12f);

            onDestroyedCallback?.Invoke(this);
            Destroy(gameObject);
        }
    }
}
