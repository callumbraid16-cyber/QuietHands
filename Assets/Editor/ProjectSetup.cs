using System.IO;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace QuietHands.EditorTools
{
    /// <summary>Graphics, player and VR settings for Quest and PC VR. Safe to run again.</summary>
    public static class ProjectSetup
    {
        const string Settings = "Assets/Settings";

        [MenuItem("Quiet Hands/1. Project setup")]
        public static void Run()
        {
            Directory.CreateDirectory(Settings);
            Graphics();
            Player();
            Vr(BuildTargetGroup.Standalone);
            Vr(BuildTargetGroup.Android);
            AssetDatabase.SaveAssets();
            Debug.Log("[QH] Project setup finished");
        }

        static void Graphics()
        {
            var path = Settings + "/QuestPipeline.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, Settings + "/QuestRenderer.asset");
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, path);
            }

            var so = new SerializedObject(pipeline);
            Set(so, "m_SupportsHDR", false);
            Set(so, "m_MSAA", 4);
            Set(so, "m_RequireDepthTexture", false);
            Set(so, "m_RequireOpaqueTexture", false);
            Set(so, "m_MainLightRenderingMode", 1);
            Set(so, "m_MainLightShadowsSupported", false);
            Set(so, "m_AdditionalLightsRenderingMode", 1);
            Set(so, "m_AdditionalLightsPerObjectLimit", 4);
            Set(so, "m_AdditionalLightShadowsSupported", true);
            Set(so, "m_AdditionalLightsShadowmapResolution", 1024);
            Set(so, "m_SoftShadowsSupported", false);
            Set(so, "m_ShadowDistance", 14f);
            Set(so, "m_UseSRPBatcher", true);
            so.ApplyModifiedPropertiesWithoutUndo();

            GraphicsSettings.renderPipelineAsset = pipeline;
            var level = QualitySettings.GetQualityLevel();
            for (var i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
                QualitySettings.vSyncCount = 0;
            }
            QualitySettings.SetQualityLevel(level, false);
        }

        static void Player()
        {
            PlayerSettings.companyName = "Quiet Hands";
            PlayerSettings.productName = "Quiet Hands";
            PlayerSettings.bundleVersion = "2.0.0";
            PlayerSettings.Android.bundleVersionCode = 11;
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Icon.png");
            if (icon != null) PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { icon });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.quiethands.game");
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)34;
            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.SetMobileMTRendering(BuildTargetGroup.Android, true);
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            Time.fixedDeltaTime = 1f / 72f;

            // 1 = the new Input System only, which OpenXR needs. Takes effect when the editor restarts.
            var so = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            Set(so, "activeInputHandler", 1);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Vr(BuildTargetGroup group)
        {
            Directory.CreateDirectory("Assets/XR");
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget all) || all == null)
            {
                all = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(all, "Assets/XR/XRGeneralSettings.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, all, true);
            }
            if (!all.HasManagerSettingsForBuildTarget(group)) all.CreateDefaultManagerSettingsForBuildTarget(group);

            var ok = XRPackageMetadataStore.AssignLoader(all.ManagerSettingsForBuildTarget(group), typeof(OpenXRLoader).FullName, group);
            FeatureHelpers.RefreshFeatures(group);
            var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (openXr == null) throw new System.InvalidOperationException("No OpenXR settings for " + group);

            openXr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            Enable(openXr.GetFeature<OculusTouchControllerProfile>(), "Touch controllers", group);
            if (group == BuildTargetGroup.Android) Enable(openXr.GetFeature<MetaQuestFeature>(), "Quest support", group);
            EditorUtility.SetDirty(openXr);
            EditorUtility.SetDirty(all);
            Debug.Log("[QH] OpenXR on " + group + ": " + ok);
        }

        static void Enable(UnityEngine.XR.OpenXR.Features.OpenXRFeature feature, string label, BuildTargetGroup group)
        {
            if (feature == null) { Debug.LogError("[QH] Missing OpenXR feature: " + label + " on " + group); return; }
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
        }

        static void Set(SerializedObject so, string name, object value)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogWarning("[QH] Setting not found: " + name); return; }
            if (value is bool b) p.boolValue = b;
            else if (value is float f) p.floatValue = f;
            else p.intValue = (int)value;
        }
    }
}
