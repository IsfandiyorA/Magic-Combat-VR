#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AutoAssignAudioEditor
{
    [MenuItem("Tools/Auto-Assign Audio")]
    public static void AutoAssignAllAudio()
    {
        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" });
        List<AudioClip> allClips = new List<AudioClip>(guids.Length);

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip != null)
            {
                allClips.Add(clip);
            }
        }

        if (allClips.Count == 0)
        {
            Debug.LogWarning("[Auto-Assign Audio] В папке Assets не найдено ни одного AudioClip!");
            return;
        }

        // Подбираем лучшие звуки по ключевым словам из пакетов проекта (RPG_Essentials_Free, HealthAndDamageSystemSFX и др.)
        AudioClip fireCastClip      = FindBestClip(allClips, "04_Fire_explosion", "fire", "cast", "flame");
        AudioClip fireFlightClip    = FindBestClip(allClips, "25_Wind", "wind", "fire", "whoosh");
        AudioClip fireExplosionClip = FindBestClip(allClips, "04_Fire_explosion", "explosion", "fire");
        AudioClip steamShockClip    = FindBestClip(allClips, "22_Water_02", "04_Fire_explosion", "water", "steam");

        AudioClip shieldActivateClip = FindBestClip(allClips, "17_Def_buff", "39_Absorb", "shield", "buff");
        AudioClip shieldLoopClip     = FindBestClip(allClips, "45_Charge", "39_Absorb", "hum", "charge");
        AudioClip shieldBlockClip    = FindBestClip(allClips, "39_Block", "block", "parry", "def");

        AudioClip lightningStartClip = FindBestClip(allClips, "18_Thunder", "thunder", "lightning", "shock", "zap");
        AudioClip lightningLoopClip  = FindBestClip(allClips, "45_Charge", "18_Thunder", "thunder", "lightning", "electric");

        AudioClip frostCastClip  = FindBestClip(allClips, "13_Ice_explosion", "ice", "frost", "freeze");
        AudioClip iceShatterClip = FindBestClip(allClips, "13_Ice_explosion", "shatter", "ice", "glass");

        AudioClip orcStepGrassClip = FindBestClip(allClips, "03_Step_grass", "step_grass", "step", "walk");
        AudioClip orcStepRockClip  = FindBestClip(allClips, "08_Step_rock", "12_Step_wood", "step_rock", "step");
        AudioClip orcAttackClip    = FindBestClip(allClips, "22_Slash", "56_Attack", "slash", "swing", "attack");
        AudioClip orcHitClip       = FindBestClip(allClips, "15_Impact_flesh", "77_flesh", "impact_flesh", "flesh", "hit");
        AudioClip orcDeathClip     = FindBestClip(allClips, "69_Enemy_death", "DSGNStngr_DeathCue", "enemy_death", "death");

        AudioClip playerHurtClip  = FindBestClip(allClips, "61_Hit_03", "UIGlitch_LightDmg_HA_HealthDmg_01", "hit", "damage");
        AudioClip playerHealClip  = FindBestClip(allClips, "02_Heal_02", "heal", "revive");
        AudioClip ambientWindClip = FindBestClip(allClips, "25_Wind_01", "wind", "ambient", "forest");

        AudioClip expPickupClip   = FindBestClip(allClips, "051_use_item_01", "079_Buy_sell_01", "use_item", "coin");
        AudioClip levelUpClip     = FindBestClip(allClips, "30_Revive_03", "16_Atk_buff_04", "revive", "level");
        AudioClip uiHoverClip     = FindBestClip(allClips, "001_Hover", "hover", "select", "button", "013_Confirm_03");
        AudioClip uiClickClip     = FindBestClip(allClips, "013_Confirm_03", "confirm", "click", "button");
        AudioClip bossSpawnClip   = FindBestClip(allClips, "55_Encounter_02", "encounter", "boss");
        AudioClip gameOverClip    = FindBestClip(allClips, "029_Decline_09", "DSGNStngr_DeathCue", "decline", "death");

        // Dragon & Inferno Arena Audio Clips
        AudioClip poisonAttackClip = FindBestClip(allClips, "46_Poison", "poison", "acid", "slime", "water");
        AudioClip waterAttackClip  = FindBestClip(allClips, "22_Water_02", "14_Step_water", "water", "splash");
        AudioClip boulderThrowClip = FindBestClip(allClips, "08_Step_rock", "rock", "stone", "impact", "hit");
        AudioClip dragonBossRoar   = FindBestClip(allClips, "55_Encounter_02", "roar", "boss", "encounter");
        AudioClip arcaneMissilesClip = FindBestClip(allClips, "magic", "missile", "arcane", "16_Atk_buff", "45_Charge", "spell");
        AudioClip windShockwaveClip  = FindBestClip(allClips, "25_Wind", "wind", "whoosh", "push", "blast");

        GameObject bossPrefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PolyNext/Low Poly Orc Warrior/Prefabs/Orc_Boss_Combined3.prefab");
        GameObject expGemAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BTM_Assets/BTM_Items_Gems/Prefabs/5SideDiamond.prefab");
        GameObject bossExpGemAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BTM_Assets/BTM_Items_Gems/Prefabs/DoubleDiamond.prefab");
        GameObject healthRuneAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/BTM_Assets/BTM_Items_Gems/Prefabs/HeartGem.prefab");

        // Dragon & Inferno Prefabs
        GameObject usurperAsset       = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FourEvilDragonsHP/Prefab/DragonUsurper/Red.prefab");
        GameObject terrorBringerAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FourEvilDragonsHP/Prefab/DragonTerrorBringer/Green.prefab");
        GameObject soulEaterAsset     = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FourEvilDragonsHP/Prefab/DragonSoulEater/Blue.prefab");
        GameObject nightmareAsset     = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/FourEvilDragonsHP/Prefab/DragonNightmare/DarkBlue.prefab");
        GameObject boulderAsset       = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Inferno_World_Free/Prefabs/Rocks/Stone_001.prefab");
        GameObject shieldCrystalAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Inferno_World_Free/Prefabs/Props/Gem_002.prefab");
        GameObject smokeDespawnAsset  = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ithappy/Inferno_World_Free/VFX/FX_Prefabs/FX_Smoke_Medium.prefab");

        // Ensure all Simple Gems, FourEvilDragonsHP, and Inferno World Free materials use URP shaders
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        Shader urpParticlesUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (urpLit != null)
        {
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/BTM_Assets", "Assets/FourEvilDragonsHP", "Assets/ithappy/Inferno_World_Free" });
            foreach (string mGuid in matGuids)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(mGuid));
                if (mat == null || mat.shader == null) continue;
                if (mat.shader.name == "Standard" || mat.shader.name == "Standard (Specular setup)")
                {
                    Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                    Color c = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                    mat.shader = urpLit;
                    if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                    EditorUtility.SetDirty(mat);
                }
                else if (urpParticlesUnlit != null && mat.shader.name.StartsWith("Particles/"))
                {
                    Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                    mat.shader = urpParticlesUnlit;
                    if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                    EditorUtility.SetDirty(mat);
                }
            }
        }

        int updatedObjects = 0;

        // 1. Назначаем звуки объектам на открытой сцене
        GestureCaster[] casters = Object.FindObjectsByType<GestureCaster>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (GestureCaster caster in casters)
        {
            Undo.RecordObject(caster, "Auto-Assign Audio (GestureCaster)");
            caster.fireballCastClip = fireCastClip;
            caster.fireballFlightLoopClip = fireFlightClip;
            caster.fireballExplosionClip = fireExplosionClip;
            caster.thermalShockSteamClip = steamShockClip;
            caster.shieldActivateClip = shieldActivateClip;
            caster.shieldLoopClip = shieldLoopClip;
            caster.lightningStartClip = lightningStartClip;
            caster.lightningLoopClip = lightningLoopClip;
            caster.frostNovaCastClip = frostCastClip;
            caster.iceShatterClip = iceShatterClip;
            caster.arcaneMissilesCastClip = arcaneMissilesClip;
            caster.windShockwaveClip = windShockwaveClip;
            EditorUtility.SetDirty(caster);
            updatedObjects++;
        }

        PlayerHealth[] players = Object.FindObjectsByType<PlayerHealth>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (PlayerHealth player in players)
        {
            Undo.RecordObject(player, "Auto-Assign Audio (PlayerHealth)");
            player.playerHurtClip = playerHurtClip;
            player.shieldBlockClip = shieldBlockClip;
            player.playerHealClip = playerHealClip;
            player.forestAmbientClip = ambientWindClip;
            player.backThreatGrowlClip = bossSpawnClip != null ? bossSpawnClip : orcAttackClip;
            EditorUtility.SetDirty(player);
            updatedObjects++;
        }

        EnemySpawner[] spawners = Object.FindObjectsByType<EnemySpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (EnemySpawner spawner in spawners)
        {
            Undo.RecordObject(spawner, "Auto-Assign Audio & Dragons (EnemySpawner)");
            spawner.bossSpawnClip = bossSpawnClip;
            spawner.dragonFireClip = fireExplosionClip;
            spawner.dragonPoisonClip = poisonAttackClip;
            spawner.dragonWaterClip = waterAttackClip;
            spawner.boulderThrowClip = boulderThrowClip;
            spawner.dragonBossRoarClip = dragonBossRoar;
            spawner.crystalBreakClip = iceShatterClip;
            if (bossPrefabAsset != null && spawner.bossPrefab == null)
            {
                spawner.bossPrefab = bossPrefabAsset;
            }
            if (usurperAsset != null) spawner.dragonUsurperPrefab = usurperAsset;
            if (terrorBringerAsset != null) spawner.dragonTerrorBringerPrefab = terrorBringerAsset;
            if (soulEaterAsset != null) spawner.dragonSoulEaterPrefab = soulEaterAsset;
            if (nightmareAsset != null) spawner.dragonNightmarePrefab = nightmareAsset;
            if (boulderAsset != null) spawner.infernoBoulderPrefab = boulderAsset;
            if (shieldCrystalAsset != null) spawner.bossShieldCrystalPrefab = shieldCrystalAsset;
            if (smokeDespawnAsset != null) spawner.smokeDespawnVfxPrefab = smokeDespawnAsset;
            EditorUtility.SetDirty(spawner);
            updatedObjects++;
        }

        GameProgressionManager[] managers = Object.FindObjectsByType<GameProgressionManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (GameProgressionManager mgr in managers)
        {
            Undo.RecordObject(mgr, "Auto-Assign Audio (GameProgressionManager)");
            mgr.expPickupClip = expPickupClip;
            mgr.healthRunePickupClip = playerHealClip;
            mgr.levelUpClip = levelUpClip;
            mgr.uiHoverClip = uiHoverClip;
            mgr.uiClickClip = uiClickClip;
            mgr.bossSpawnClip = bossSpawnClip;
            mgr.gameOverClip = gameOverClip;
            if (expGemAsset != null) mgr.expGemPrefab = expGemAsset;
            if (bossExpGemAsset != null) mgr.bossExpGemPrefab = bossExpGemAsset;
            if (healthRuneAsset != null) mgr.healthRunePrefab = healthRuneAsset;
            EditorUtility.SetDirty(mgr);
            updatedObjects++;
        }

        // 2. Назначаем звуки во всех префабах проекта (Орки, Босс, Фаербол, Щит)
        string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        foreach (string pGuid in prefabGuids)
        {
            string prefabPath = AssetDatabase.GUIDToAssetPath(pGuid);
            GameObject prefabRoot = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabRoot == null) continue;

            bool modified = false;

            EnemyAttack enemyAttack = prefabRoot.GetComponent<EnemyAttack>();
            if (enemyAttack != null)
            {
                enemyAttack.chaseStepOrGrowlClip = orcStepGrassClip;
                if (orcStepGrassClip != null && orcStepRockClip != null)
                {
                    enemyAttack.chaseStepOrGrowlVariants = new[] { orcStepGrassClip, orcStepRockClip };
                }
                enemyAttack.axeAttackSwingClip = orcAttackClip;
                EditorUtility.SetDirty(enemyAttack);
                modified = true;
            }

            EnemyHealth enemyHealth = prefabRoot.GetComponent<EnemyHealth>();
            if (enemyHealth != null)
            {
                enemyHealth.hitDamageClip = orcHitClip;
                enemyHealth.deathClip = orcDeathClip;
                enemyHealth.iceShatterClip = iceShatterClip;
                EditorUtility.SetDirty(enemyHealth);
                modified = true;
            }

            FireballImpact fbImpact = prefabRoot.GetComponent<FireballImpact>();
            if (fbImpact != null)
            {
                fbImpact.flightLoopClip = fireFlightClip;
                fbImpact.explosionClip = fireExplosionClip;
                fbImpact.thermalShockClip = steamShockClip;
                EditorUtility.SetDirty(fbImpact);
                modified = true;
            }

            ShieldFollow shieldFollow = prefabRoot.GetComponent<ShieldFollow>();
            if (shieldFollow != null)
            {
                shieldFollow.shieldActivateClip = shieldActivateClip;
                shieldFollow.shieldLoopClip = shieldLoopClip;
                shieldFollow.shieldBlockHitClip = shieldBlockClip;
                EditorUtility.SetDirty(shieldFollow);
                modified = true;
            }

            if (modified)
            {
                EditorUtility.SetDirty(prefabRoot);
                PrefabUtility.SavePrefabAsset(prefabRoot);
                updatedObjects++;
            }
        }

        if (SceneManager.GetActiveScene().IsValid())
        {
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        AssetDatabase.SaveAssets();

        Debug.Log(
            $"[Auto-Assign Audio] Успешно назначены 3D-звуки и префаб Босса для {updatedObjects} объектов и префабов!\n" +
            $"• Фаербол и Термический шок: Cast={NameOf(fireCastClip)}, Explosion={NameOf(fireExplosionClip)}, Steam={NameOf(steamShockClip)}\n" +
            $"• Прогрессия и Меню: EXP={NameOf(expPickupClip)}, HealRune={NameOf(playerHealClip)}, LevelUp={NameOf(levelUpClip)}, Boss={NameOf(bossSpawnClip)}"
        );
    }

    [MenuItem("Tools/Reset TutorialSeen (First Launch Tutorial)")]
    public static void ResetTutorialSeenFlag()
    {
        PlayerPrefs.DeleteKey(GameProgressionManager.TutorialSeenPrefKey);
        PlayerPrefs.Save();
        Debug.Log("[Mage Arena VR] PlayerPrefs 'TutorialSeen' reset to 0. Next Play Mode launch will show the Controls & Spellbook Tutorial.");
    }

    private static AudioClip FindBestClip(List<AudioClip> clips, params string[] keywords)
    {
        foreach (string kw in keywords)
        {
            string lowerKw = kw.ToLowerInvariant();
            foreach (AudioClip clip in clips)
            {
                if (clip != null && clip.name.ToLowerInvariant().Contains(lowerKw))
                {
                    return clip;
                }
            }
        }
        return clips.Count > 0 ? clips[0] : null;
    }

    private static string NameOf(AudioClip clip) => clip != null ? clip.name : "None";
}
#endif
