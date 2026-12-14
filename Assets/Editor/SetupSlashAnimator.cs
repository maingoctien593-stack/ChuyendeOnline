#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Tự động cấu hình animation Maria_Slash (Humanoid) và thêm Layer "Attacks" + Trigger "Slash"
/// vào AnimatorController của nhân vật theo hướng dẫn Chương 6.
/// </summary>
[InitializeOnLoad]
public static class SetupSlashAnimator
{
    private const string FbxPath = "Assets/Fbx/Maria_Slash.fbx";
    private const string ExtractedAnimPath = "Assets/Fbx/Maria_Slash.anim";
    private const string ControllerPath = "Assets/Invector-3rdPersonController_LITE/Animator/Invector@BasicLocomotion.controller";
    private const string LayerName = "Attacks";
    private const string TriggerName = "Slash";

    static SetupSlashAnimator()
    {
        EditorApplication.delayCall += RunSetupIfNeeded;
    }

    [MenuItem("Tools/Setup Slash Animation")]
    public static void RunSetupMenu()
    {
        Setup(forceLog: true);
    }

    private static void RunSetupIfNeeded()
    {
        Setup(forceLog: false);
    }

    private static void Setup(bool forceLog)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null)
        {
            if (forceLog) Debug.LogError($"Không tìm thấy AnimatorController tại: {ControllerPath}");
            return;
        }

        // Nếu đã cấu hình đầy đủ rồi thì bỏ qua để tránh chạy lại nhiều lần
        if (IsAlreadyConfigured(controller))
        {
            if (forceLog) Debug.Log("[SetupSlashAnimator] Animator đã có Layer 'Attacks' và Trigger 'Slash'.");
            return;
        }

        // 1. Đảm bảo Maria_Slash.fbx có Rig là Humanoid
        ModelImporter importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (importer == null)
        {
            if (forceLog) Debug.LogError($"Không tìm thấy file FBX tại: {FbxPath}");
            return;
        }

        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
        }

        // 2. Tách AnimationClip ra thành Assets/Fbx/Maria_Slash.anim
        AnimationClip slashClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ExtractedAnimPath);
        if (slashClip == null)
        {
            AnimationClip sourceClip = AssetDatabase
                .LoadAllAssetsAtPath(FbxPath)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));

            if (sourceClip == null)
            {
                Debug.LogError($"Không tìm thấy AnimationClip bên trong {FbxPath}");
                return;
            }

            slashClip = Object.Instantiate(sourceClip);
            slashClip.name = "Maria_Slash";
            AssetDatabase.CreateAsset(slashClip, ExtractedAnimPath);
            AssetDatabase.SaveAssets();
        }

        // 3. Thêm Parameter Trigger "Slash"
        if (!controller.parameters.Any(p => p.name == TriggerName))
        {
            controller.AddParameter(TriggerName, AnimatorControllerParameterType.Trigger);
        }

        // 4. Thêm Layer "Attacks" với Weight = 1, Blending = Override
        AnimatorControllerLayer[] layers = controller.layers;
        int attackLayerIndex = System.Array.FindIndex(layers, l => l.name == LayerName);
        if (attackLayerIndex < 0)
        {
            controller.AddLayer(LayerName);
            layers = controller.layers;
            attackLayerIndex = layers.Length - 1;
        }

        AnimatorControllerLayer attackLayer = layers[attackLayerIndex];
        attackLayer.defaultWeight = 1f;
        attackLayer.blendingMode = AnimatorLayerBlendingMode.Override;

        AnimatorStateMachine sm = attackLayer.stateMachine;
        AnimatorState emptyState = FindOrCreateState(sm, "Empty", new Vector3(260, 120, 0));
        emptyState.motion = null;
        sm.defaultState = emptyState;

        AnimatorState slashState = FindOrCreateState(sm, "Slash", new Vector3(520, 120, 0));
        slashState.motion = slashClip;

        // Transition Empty -> Slash (không Has Exit Time, điều kiện Trigger Slash)
        if (!emptyState.transitions.Any(t => t.destinationState == slashState))
        {
            AnimatorStateTransition toSlash = emptyState.AddTransition(slashState);
            toSlash.hasExitTime = false;
            toSlash.duration = 0.05f;
            toSlash.AddCondition(AnimatorConditionMode.If, 0f, TriggerName);
        }

        // Transition Slash -> Empty (giữ Has Exit Time để chém xong tự quay về)
        if (!slashState.transitions.Any(t => t.destinationState == emptyState))
        {
            AnimatorStateTransition toEmpty = slashState.AddTransition(emptyState);
            toEmpty.hasExitTime = true;
            toEmpty.exitTime = 0.9f;
            toEmpty.hasFixedDuration = true;
            toEmpty.duration = 0.1f;
        }

        layers[attackLayerIndex] = attackLayer;
        controller.layers = layers;

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log("[SetupSlashAnimator] Đã cấu hình xong Maria_Slash (Humanoid), Layer 'Attacks' và Trigger 'Slash'!");
    }

    private static bool IsAlreadyConfigured(AnimatorController controller)
    {
        bool hasTrigger = controller.parameters.Any(p => p.name == TriggerName && p.type == AnimatorControllerParameterType.Trigger);
        AnimatorControllerLayer attackLayer = controller.layers.FirstOrDefault(l => l.name == LayerName);
        if (!hasTrigger || attackLayer == null || attackLayer.stateMachine == null) return false;

        bool hasEmpty = attackLayer.stateMachine.states.Any(s => s.state.name == "Empty");
        bool hasSlash = attackLayer.stateMachine.states.Any(s => s.state.name == "Slash" && s.state.motion != null);
        return hasEmpty && hasSlash;
    }

    private static AnimatorState FindOrCreateState(AnimatorStateMachine sm, string stateName, Vector3 position)
    {
        foreach (ChildAnimatorState child in sm.states)
        {
            if (child.state.name == stateName)
            {
                return child.state;
            }
        }
        return sm.AddState(stateName, position);
    }
}
#endif
