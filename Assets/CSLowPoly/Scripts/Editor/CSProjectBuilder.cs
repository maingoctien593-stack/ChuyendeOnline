using System.Collections.Generic;
using System.Reflection;
using Fusion;
using Fusion.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CSLowPoly.Editor
{
    public static class CSProjectBuilder
    {
        [MenuItem("Tools/CSLowPoly/Build Arena Scene, Prefabs & Weapon Data")]
        public static void BuildAll()
        {
            EnsureFolder("Assets/CSLowPoly", "Data");
            EnsureFolder("Assets/CSLowPoly", "Prefabs");
            EnsureFolder("Assets/CSLowPoly", "Scenes");

            // 1. ScriptableObjects: MatchConfig + 4 CS 1.6 Weapons + WeaponDatabase
            var matchConfig = LoadOrCreateSO<MatchConfigSO>("Assets/CSLowPoly/Data/MatchConfig.asset");
            EditorUtility.SetDirty(matchConfig);

            var wdUsp = ConfigureWeapon(
                "WD_USP", "usp", "USP .45", 0, WeaponFireMode.SemiAuto,
                "Assets/CSLowPoly/Models/Weapons/SM_Weapon_USP.fbx",
                "Assets/CSLowPoly/Models/FPArms/SM_FPArms_Pistol.fbx",
                new Vector3(0f, 0f, 0f),
                34, 4.0f, 400f, 12, 48, 2.0f, 0.35f, 1.00f,
                0.18f, 3.2f, 0.55f, 7.5f, 1.3f, 4.2f,
                new[] { new Vector2(0f, 0.8f), new Vector2(0.15f, 1.0f), new Vector2(-0.15f, 1.1f) },
                1.1f, 0.035f, 4.5f, false, 30f, 13f, 0f,
                new Vector3(0.15f, -0.17f, 0.36f), new Vector3(0f, 180f, 0f), new Vector3(0.02f, -0.02f, 0.14f), 120f
            );

            var wdMp5 = ConfigureWeapon(
                "WD_MP5", "mp5", "MP5 NAVY", 1, WeaponFireMode.FullAuto,
                "Assets/CSLowPoly/Models/Weapons/SM_Weapon_MP5.fbx",
                "Assets/CSLowPoly/Models/FPArms/SM_FPArms_Rifle.fbx",
                new Vector3(0f, 0.01f, 0.01f),
                26, 4.0f, 750f, 30, 120, 2.2f, 0.40f, 0.96f,
                0.30f, 4.0f, 0.42f, 7.0f, 1.4f, 4.8f,
                new[] {
                    new Vector2(0f, 0.55f), new Vector2(-0.20f, 0.75f), new Vector2(0.25f, 0.85f),
                    new Vector2(0.45f, 0.70f), new Vector2(-0.50f, 0.60f), new Vector2(-0.35f, 0.45f)
                },
                0.85f, 0.030f, 2.8f, false, 30f, 13f, 0f,
                new Vector3(0.17f, -0.18f, 0.36f), new Vector3(0f, 180f, 0f), new Vector3(0.02f, -0.02f, 0.16f), 120f
            );

            var wdAk47 = ConfigureWeapon(
                "WD_AK47", "ak47", "AK-47", 2, WeaponFireMode.FullAuto,
                "Assets/CSLowPoly/Models/Weapons/SM_Weapon_AK47.fbx",
                "Assets/CSLowPoly/Models/FPArms/SM_FPArms_Rifle.fbx",
                new Vector3(0f, 0f, 0f),
                36, 4.0f, 600f, 30, 90, 2.4f, 0.48f, 0.88f,
                0.22f, 5.8f, 0.68f, 5.8f, 2.8f, 6.8f,
                new[] {
                    new Vector2(0.00f, 0.95f), new Vector2(-0.15f, 1.35f), new Vector2(0.20f, 1.75f),
                    new Vector2(-0.35f, 2.05f), new Vector2(0.65f, 1.85f), new Vector2(0.95f, 1.25f),
                    new Vector2(1.05f, 0.65f), new Vector2(-0.90f, 0.45f), new Vector2(-1.15f, 0.35f),
                    new Vector2(-0.80f, 0.30f), new Vector2(0.75f, 0.35f)
                },
                1.55f, 0.048f, 4.8f, false, 30f, 13f, 0f,
                new Vector3(0.18f, -0.19f, 0.38f), new Vector3(0f, 180f, 0f), new Vector3(0.02f, -0.03f, 0.18f), 120f
            );

            var wdAwp = ConfigureWeapon(
                "WD_AWP", "awp", "AWP SNIPER", 3, WeaponFireMode.BoltAction,
                "Assets/CSLowPoly/Models/Weapons/SM_Weapon_AWP.fbx",
                "Assets/CSLowPoly/Models/FPArms/SM_FPArms_Rifle.fbx",
                new Vector3(0f, -0.01f, 0.02f),
                115, 4.0f, 44f, 10, 30, 3.2f, 0.62f, 0.80f,
                0.04f, 6.5f, 2.5f, 3.5f, 3.6f, 8.5f,
                new[] { new Vector2(0.0f, 3.6f) },
                3.8f, 0.085f, 9.0f, true, 28f, 12f, 5.8f,
                new Vector3(0.19f, -0.20f, 0.40f), new Vector3(0f, 180f, 0f), new Vector3(0.02f, -0.03f, 0.20f), 160f
            );

            var wdKnife = ConfigureWeapon(
                "WD_Knife", "knife", "COMBAT KNIFE", 4, WeaponFireMode.Melee,
                "Assets/CSLowPoly/Models/Weapons/SM_Weapon_Knife.fbx",
                "Assets/CSLowPoly/Models/FPArms/SM_FPArms_Knife.fbx",
                new Vector3(0f, 0f, 0f),
                45, 2.0f, 145f, 1, 0, 0.5f, 0.25f, 1.08f,
                0.0f, 0.0f, 0.0f, 10f, 0f, 0f,
                new[] { Vector2.zero },
                0.8f, 0.0f, 0.0f, false, 30f, 13f, 0f,
                new Vector3(0.14f, -0.18f, 0.34f), new Vector3(4f, 172f, 10f), new Vector3(0.04f, -0.04f, 0.14f), 2.35f
            );

            var weaponDb = LoadOrCreateSO<WeaponDatabaseSO>("Assets/CSLowPoly/Data/WeaponDatabase.asset");
            {
                var ser = new SerializedObject(weaponDb);
                var arr = ser.FindProperty("_weapons");
                arr.arraySize = 5;
                arr.GetArrayElementAtIndex(0).objectReferenceValue = wdUsp;
                arr.GetArrayElementAtIndex(1).objectReferenceValue = wdMp5;
                arr.GetArrayElementAtIndex(2).objectReferenceValue = wdAk47;
                arr.GetArrayElementAtIndex(3).objectReferenceValue = wdAwp;
                arr.GetArrayElementAtIndex(4).objectReferenceValue = wdKnife;
                ser.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(weaponDb);
            }
            AssetDatabase.SaveAssets();

            // 2. Build PF_CSMatchManager Prefab
            string mmPrefabPath = "Assets/CSLowPoly/Prefabs/PF_CSMatchManager.prefab";
            var mmTemp = new GameObject("PF_CSMatchManager");
            mmTemp.AddComponent<NetworkObject>();
            var mmComp = mmTemp.AddComponent<CSMatchManager>();
            {
                var ser = new SerializedObject(mmComp);
                ser.FindProperty("_matchConfig").objectReferenceValue = matchConfig;
                ser.FindProperty("_weaponDatabase").objectReferenceValue = weaponDb;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }
            PrefabUtility.SaveAsPrefabAsset(mmTemp, mmPrefabPath);
            Object.DestroyImmediate(mmTemp);

            // 3. Build PF_CSPlayer Prefab & PF_CSPracticeBot Prefab
            string playerPrefabPath = "Assets/CSLowPoly/Prefabs/PF_CSPlayer.prefab";
            BuildPlayerPrefab(playerPrefabPath, matchConfig, weaponDb);

            string botPrefabPath = "Assets/CSLowPoly/Prefabs/PF_CSPracticeBot.prefab";
            BuildPracticeBotPrefab(botPrefabPath, matchConfig);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Refresh Photon Fusion Prefab Table so both prefabs are registered for spawning!
            NetworkProjectConfigUtilities.RebuildPrefabTable();

            // 4. Build Playable Scene: CS_Arena_2v2.unity
            string scenePath = "Assets/CSLowPoly/Scenes/CS_Arena_2v2.unity";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.68f, 0.80f, 0.94f);
            RenderSettings.ambientEquatorColor = new Color(0.76f, 0.69f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.45f, 0.37f, 0.28f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.86f, 0.80f, 0.68f);
            RenderSettings.fogStartDistance = 42f;
            RenderSettings.fogEndDistance = 125f;

            var sunObj = new GameObject("Directional_Sun_Dust2");
            var sun = sunObj.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.95f, 0.84f);
            sun.intensity = 1.45f;
            sun.shadows = LightShadows.Soft;
            sunObj.transform.rotation = Quaternion.Euler(46f, -34f, 0f);

            var mapFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CSLowPoly/Models/Map/SM_Map_MiniDust2.fbx");
            if (mapFbx != null)
            {
                var mapInst = (GameObject)PrefabUtility.InstantiatePrefab(mapFbx);
                mapInst.name = "SM_Map_MiniDust2";
                mapInst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                // Enable Static Batching & Occlusion flags across entire arena for peak FPS
                var mapFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
                GameObjectUtility.SetStaticEditorFlags(mapInst, mapFlags);
                foreach (Transform child in mapInst.GetComponentsInChildren<Transform>(true))
                {
                    GameObjectUtility.SetStaticEditorFlags(child.gameObject, mapFlags);
                }
            }

            var lobbyCamObj = new GameObject("LobbyCamera");
            lobbyCamObj.tag = "MainCamera";
            var lobbyCam = lobbyCamObj.AddComponent<Camera>();
            lobbyCam.fieldOfView = 62f;
            lobbyCam.clearFlags = CameraClearFlags.SolidColor;
            lobbyCam.backgroundColor = new Color(0.56f, 0.74f, 0.92f);
            lobbyCamObj.AddComponent<AudioListener>();
            lobbyCamObj.transform.position = new Vector3(11.5f, 12.5f, -15.5f);
            lobbyCamObj.transform.LookAt(new Vector3(-2.5f, 1.5f, 1.0f));

            var sysObj = new GameObject("CS_GameSystems");
            var boot = sysObj.AddComponent<CSNetworkBootstrap>();
            sysObj.AddComponent<CSHudController>();
            sysObj.AddComponent<ProceduralGunAudio>();
            sysObj.AddComponent<VfxPoolManager>();

            // Wire NetworkPrefabRefs & MatchConfig cleanly via reflection + SetDirty
            string pGuid = AssetDatabase.AssetPathToGUID(playerPrefabPath);
            string mGuid = AssetDatabase.AssetPathToGUID(mmPrefabPath);
            string bGuid = AssetDatabase.AssetPathToGUID(botPrefabPath);
            NetworkPrefabRef pRef = NetworkPrefabRef.Parse(pGuid);
            NetworkPrefabRef mRef = NetworkPrefabRef.Parse(mGuid);
            NetworkPrefabRef bRef = NetworkPrefabRef.Parse(bGuid);

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(CSNetworkBootstrap).GetField("_playerPrefab", flags)?.SetValue(boot, pRef);
            typeof(CSNetworkBootstrap).GetField("_matchManagerPrefab", flags)?.SetValue(boot, mRef);
            typeof(CSNetworkBootstrap).GetField("_practiceBotPrefab", flags)?.SetValue(boot, bRef);
            typeof(CSNetworkBootstrap).GetField("_matchConfig", flags)?.SetValue(boot, matchConfig);
            EditorUtility.SetDirty(boot);

            EditorSceneManager.SaveScene(scene, scenePath);

            var scenesList = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenesList.RemoveAll(s => s.path == scenePath);
            scenesList.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenesList.ToArray();

            AssetDatabase.SaveAssets();
            string summary = $"SUCCESS: Built 4 Weapons SOs, MatchConfig, PF_CSPlayer (valid={pRef.IsValid}), PF_CSMatchManager (valid={mRef.IsValid}), PF_CSPracticeBot (valid={bRef.IsValid}), Static-Batched Arena & Scene {scenePath}!";
            Debug.Log(summary);
        }

        private static void BuildPracticeBotPrefab(string prefabPath, MatchConfigSO matchConfig)
        {
            var root = new GameObject("PF_CSPracticeBot");
            root.AddComponent<NetworkObject>();
            root.AddComponent<NetworkTransform>();

            var bot = root.AddComponent<CSPracticeBot>();
            var vis = root.AddComponent<CSCharacterVisuals>();

            var ctFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CSLowPoly/Models/Characters/SM_Char_CT.fbx");
            var tFbx  = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CSLowPoly/Models/Characters/SM_Char_T.fbx");

            GameObject ctModel = null;
            if (ctFbx != null)
            {
                ctModel = (GameObject)PrefabUtility.InstantiatePrefab(ctFbx, root.transform);
                ctModel.name = "CT_VisualRoot";
                ctModel.transform.localPosition = Vector3.zero;
                ctModel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            GameObject tModel = null;
            if (tFbx != null)
            {
                tModel = (GameObject)PrefabUtility.InstantiatePrefab(tFbx, root.transform);
                tModel.name = "T_VisualRoot";
                tModel.transform.localPosition = Vector3.zero;
                tModel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                tModel.SetActive(false);
            }

            var worldWeaponPivot = new GameObject("WorldWeaponPivot");
            worldWeaponPivot.transform.SetParent(root.transform, false);
            worldWeaponPivot.transform.localPosition = new Vector3(0.20f, 1.24f, 0.36f);

            var headHbGo = new GameObject("Hitbox_Head");
            headHbGo.transform.SetParent(root.transform, false);
            headHbGo.transform.localPosition = new Vector3(0f, 1.64f, 0f);
            var headCol = headHbGo.AddComponent<SphereCollider>();
            headCol.radius = 0.18f;
            var headHb = headHbGo.AddComponent<CSHitbox>();
            {
                var ser = new SerializedObject(headHb);
                ser.FindProperty("_hitZone").enumValueIndex = (int)HitZone.Head;
                ser.FindProperty("_botOwner").objectReferenceValue = bot;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            var bodyHbGo = new GameObject("Hitbox_Body");
            bodyHbGo.transform.SetParent(root.transform, false);
            bodyHbGo.transform.localPosition = new Vector3(0f, 0.90f, 0f);
            var bodyCol = bodyHbGo.AddComponent<CapsuleCollider>();
            bodyCol.radius = 0.30f;
            bodyCol.height = 1.28f;
            var bodyHb = bodyHbGo.AddComponent<CSHitbox>();
            {
                var ser = new SerializedObject(bodyHb);
                ser.FindProperty("_hitZone").enumValueIndex = (int)HitZone.Body;
                ser.FindProperty("_botOwner").objectReferenceValue = bot;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            {
                var ser = new SerializedObject(vis);
                ser.FindProperty("_ctModelRoot").objectReferenceValue = ctModel;
                ser.FindProperty("_tModelRoot").objectReferenceValue = tModel;
                ser.FindProperty("_worldWeaponPivot").objectReferenceValue = worldWeaponPivot.transform;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            {
                var ser = new SerializedObject(bot);
                ser.FindProperty("_matchConfig").objectReferenceValue = matchConfig;
                ser.FindProperty("_visuals").objectReferenceValue = vis;
                var hbArr = ser.FindProperty("_hitboxes");
                hbArr.arraySize = 2;
                hbArr.GetArrayElementAtIndex(0).objectReferenceValue = headHb;
                hbArr.GetArrayElementAtIndex(1).objectReferenceValue = bodyHb;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
        }

        private static void BuildPlayerPrefab(string prefabPath, MatchConfigSO matchConfig, WeaponDatabaseSO weaponDb)
        {
            var pRoot = new GameObject("PF_CSPlayer");
            pRoot.AddComponent<NetworkObject>();
            pRoot.AddComponent<NetworkTransform>();

            var cc = pRoot.AddComponent<CharacterController>();
            cc.height = 1.80f;
            cc.radius = 0.34f;
            cc.center = new Vector3(0f, 0.90f, 0f);
            cc.slopeLimit = 45f;
            cc.stepOffset = 0.35f;
            cc.skinWidth = 0.04f;

            var pc = pRoot.AddComponent<CSPlayerController>();
            var wc = pRoot.AddComponent<CSWeaponController>();
            var vis = pRoot.AddComponent<CSCharacterVisuals>();

            var camPivot = new GameObject("CameraPivot");
            camPivot.transform.SetParent(pRoot.transform, false);
            camPivot.transform.localPosition = new Vector3(0f, 1.62f, 0f);

            var camObj = new GameObject("PlayerCamera");
            camObj.transform.SetParent(camPivot.transform, false);
            var cam = camObj.AddComponent<Camera>();
            cam.fieldOfView = 75f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.56f, 0.74f, 0.92f);
            cam.enabled = false;
            var al = camObj.AddComponent<AudioListener>();
            al.enabled = false;

            var vmPivot = new GameObject("ViewmodelPivot");
            vmPivot.transform.SetParent(camPivot.transform, false);
            vmPivot.transform.localPosition = new Vector3(0.22f, -0.20f, 0.40f);

            var ctFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CSLowPoly/Models/Characters/SM_Char_CT.fbx");
            var tFbx  = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CSLowPoly/Models/Characters/SM_Char_T.fbx");

            GameObject ctModel = null;
            if (ctFbx != null)
            {
                ctModel = (GameObject)PrefabUtility.InstantiatePrefab(ctFbx, pRoot.transform);
                ctModel.name = "CT_VisualRoot";
                ctModel.transform.localPosition = Vector3.zero;
                ctModel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            GameObject tModel = null;
            if (tFbx != null)
            {
                tModel = (GameObject)PrefabUtility.InstantiatePrefab(tFbx, pRoot.transform);
                tModel.name = "T_VisualRoot";
                tModel.transform.localPosition = Vector3.zero;
                tModel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                tModel.SetActive(false);
            }

            var worldWeaponPivot = new GameObject("WorldWeaponPivot");
            worldWeaponPivot.transform.SetParent(pRoot.transform, false);
            worldWeaponPivot.transform.localPosition = new Vector3(0.20f, 1.24f, 0.36f);

            var headHbGo = new GameObject("Hitbox_Head");
            headHbGo.transform.SetParent(pRoot.transform, false);
            headHbGo.transform.localPosition = new Vector3(0f, 1.64f, 0f);
            var headCol = headHbGo.AddComponent<SphereCollider>();
            headCol.radius = 0.175f;
            var headHb = headHbGo.AddComponent<CSHitbox>();
            {
                var ser = new SerializedObject(headHb);
                ser.FindProperty("_hitZone").enumValueIndex = (int)HitZone.Head;
                ser.FindProperty("_owner").objectReferenceValue = pc;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            var bodyHbGo = new GameObject("Hitbox_Body");
            bodyHbGo.transform.SetParent(pRoot.transform, false);
            bodyHbGo.transform.localPosition = new Vector3(0f, 0.90f, 0f);
            var bodyCol = bodyHbGo.AddComponent<CapsuleCollider>();
            bodyCol.radius = 0.29f;
            bodyCol.height = 1.28f;
            var bodyHb = bodyHbGo.AddComponent<CSHitbox>();
            {
                var ser = new SerializedObject(bodyHb);
                ser.FindProperty("_hitZone").enumValueIndex = (int)HitZone.Body;
                ser.FindProperty("_owner").objectReferenceValue = pc;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            {
                var ser = new SerializedObject(vis);
                ser.FindProperty("_ctModelRoot").objectReferenceValue = ctModel;
                ser.FindProperty("_tModelRoot").objectReferenceValue = tModel;
                ser.FindProperty("_worldWeaponPivot").objectReferenceValue = worldWeaponPivot.transform;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            {
                var ser = new SerializedObject(wc);
                ser.FindProperty("_weaponDatabase").objectReferenceValue = weaponDb;
                ser.FindProperty("_viewmodelPivot").objectReferenceValue = vmPivot.transform;
                ser.FindProperty("_ctSleeveMat").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/CSLowPoly/Materials/M_FPArm_Sleeve.mat");
                ser.FindProperty("_ctCuffMat").objectReferenceValue   = AssetDatabase.LoadAssetAtPath<Material>("Assets/CSLowPoly/Materials/M_FPArm_Cuff.mat");
                ser.FindProperty("_tSleeveMat").objectReferenceValue  = AssetDatabase.LoadAssetAtPath<Material>("Assets/CSLowPoly/Materials/M_FPArm_Sleeve_T.mat");
                ser.FindProperty("_tCuffMat").objectReferenceValue    = AssetDatabase.LoadAssetAtPath<Material>("Assets/CSLowPoly/Materials/M_FPArm_Cuff_T.mat");
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            {
                var ser = new SerializedObject(pc);
                ser.FindProperty("_matchConfig").objectReferenceValue = matchConfig;
                ser.FindProperty("_cameraPivot").objectReferenceValue = camPivot.transform;
                ser.FindProperty("_playerCamera").objectReferenceValue = cam;
                ser.FindProperty("_audioListener").objectReferenceValue = al;
                ser.FindProperty("_visuals").objectReferenceValue = vis;
                ser.FindProperty("_weaponController").objectReferenceValue = wc;
                ser.FindProperty("_headHitboxTransform").objectReferenceValue = headHbGo.transform;
                ser.FindProperty("_bodyHitboxTransform").objectReferenceValue = bodyHbGo.transform;
                var hbArr = ser.FindProperty("_hitboxes");
                hbArr.arraySize = 2;
                hbArr.GetArrayElementAtIndex(0).objectReferenceValue = headHb;
                hbArr.GetArrayElementAtIndex(1).objectReferenceValue = bodyHb;
                ser.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(pRoot, prefabPath);
            Object.DestroyImmediate(pRoot);
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{child}"))
            {
                AssetDatabase.CreateFolder(parent, child);
            }
        }

        private static T LoadOrCreateSO<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        private static WeaponDataSO ConfigureWeapon(
            string assetName, string id, string display, int slot, WeaponFireMode mode,
            string modelPath, string fpArmsPath, Vector3 fpArmsOff,
            int dmg, float hsMult, float rpm, int mag, int reserve,
            float reload, float equip, float moveMult, float baseSpread, float maxSpread,
            float spreadPerShot, float spreadRec, float movePen, float jumpPen,
            Vector2[] pattern, float camPunch, float kickBack, float kickUp,
            bool scope, float fov1, float fov2, float unscopedPen,
            Vector3 vmOff, Vector3 vmEuler, Vector3 worldOff, float maxRange)
        {
            var so = LoadOrCreateSO<WeaponDataSO>($"Assets/CSLowPoly/Data/{assetName}.asset");
            var ser = new SerializedObject(so);
            ser.FindProperty("_weaponId").stringValue = id;
            ser.FindProperty("_displayName").stringValue = display;
            ser.FindProperty("_slotIndex").intValue = slot;
            ser.FindProperty("_fireMode").enumValueIndex = (int)mode;
            ser.FindProperty("_weaponModelPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            ser.FindProperty("_fpArmsPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(fpArmsPath);
            ser.FindProperty("_fpArmsLocalOffset").vector3Value = fpArmsOff;
            ser.FindProperty("_baseDamage").intValue = dmg;
            ser.FindProperty("_headshotMultiplier").floatValue = hsMult;
            ser.FindProperty("_maxRange").floatValue = maxRange;
            ser.FindProperty("_roundsPerMinute").floatValue = rpm;
            ser.FindProperty("_magazineSize").intValue = mag;
            ser.FindProperty("_maxReserveAmmo").intValue = reserve;
            ser.FindProperty("_reloadDuration").floatValue = reload;
            ser.FindProperty("_equipDuration").floatValue = equip;
            ser.FindProperty("_moveSpeedMultiplier").floatValue = moveMult;
            ser.FindProperty("_baseSpreadDeg").floatValue = baseSpread;
            ser.FindProperty("_maxSpreadDeg").floatValue = maxSpread;
            ser.FindProperty("_spreadPerShotDeg").floatValue = spreadPerShot;
            ser.FindProperty("_spreadRecoveryPerSec").floatValue = spreadRec;
            ser.FindProperty("_moveSpreadPenaltyDeg").floatValue = movePen;
            ser.FindProperty("_jumpSpreadPenaltyDeg").floatValue = jumpPen;
            ser.FindProperty("_cameraPunchPitch").floatValue = camPunch;
            ser.FindProperty("_visualKickBack").floatValue = kickBack;
            ser.FindProperty("_visualKickUpDeg").floatValue = kickUp;
            ser.FindProperty("_supportsScope").boolValue = scope;
            ser.FindProperty("_scopeFov1").floatValue = fov1;
            ser.FindProperty("_scopeFov2").floatValue = fov2;
            ser.FindProperty("_unscopedSpreadPenaltyDeg").floatValue = unscopedPen;
            ser.FindProperty("_viewmodelOffset").vector3Value = vmOff;
            ser.FindProperty("_viewmodelEuler").vector3Value = vmEuler;
            ser.FindProperty("_worldModelOffset").vector3Value = worldOff;

            var patProp = ser.FindProperty("_recoilPattern");
            patProp.arraySize = pattern.Length;
            for (int i = 0; i < pattern.Length; i++)
            {
                patProp.GetArrayElementAtIndex(i).vector2Value = pattern[i];
            }

            ser.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(so);
            return so;
        }
    }
}
