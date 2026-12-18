using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class NorthridgeAssetImport : AssetPostprocessor
{
    private void OnPreprocessModel()
    {
        if (Path.GetFileName(assetPath) != "Northridge_Truck_Game.fbx")
            return;
        var model = (ModelImporter)assetImporter;
        model.animationType = ModelImporterAnimationType.Generic;
        model.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        model.importAnimation = false;
        model.optimizeGameObjects = false;
        model.optimizeMeshPolygons = true;
        model.optimizeMeshVertices = true;
        model.importNormals = ModelImporterNormals.Import;
        model.importTangents = ModelImporterTangents.None;
        model.generateSecondaryUV = false;
        model.importCameras = false;
        model.importLights = false;
        model.globalScale = 1f;
        model.bakeAxisConversion = true;
        model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
    }

    private void OnPreprocessTexture()
    {
        string file = Path.GetFileName(assetPath);
        if (file != "Northridge_BaseColor.png" && file != "Northridge_Mask_URP.png" &&
            file != "Northridge_Emission.png")
            return;
        var texture = (TextureImporter)assetImporter;
        texture.textureType = TextureImporterType.Default;
        texture.sRGBTexture = file != "Northridge_Mask_URP.png";
        texture.alphaSource = TextureImporterAlphaSource.FromInput;
        texture.alphaIsTransparency = false;
        texture.maxTextureSize = 1024;
        texture.npotScale = TextureImporterNPOTScale.None;
        texture.mipmapEnabled = true;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}

internal static class NorthridgeUnitySetup
{
    private const string AssetRoot = "Assets/_HGD/Asset/Model/NorthridgeTruck";
    private const string ModelPath = AssetRoot + "/Northridge_Truck_Game.fbx";
    private const string PrefabPath = AssetRoot + "/Northridge_Truck.prefab";
    private static readonly string[] Roles = { "Body", "Glass", "Emission" };

    [MenuItem("Tools/Northridge Truck/Build URP Prefab")]
    internal static void BuildPrefab()
    {
        const ImportAssetOptions flags = ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate;
        AssetDatabase.ImportAsset(ModelPath, flags);
        foreach (string name in new[] { "BaseColor", "Mask_URP", "Emission" })
            AssetDatabase.ImportAsset(AssetRoot + "/Textures/Northridge_" + name + ".png", flags);
        var imported = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        Require(imported != null, "Northridge FBX is missing.");
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ??
            AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader");
        Require(shader != null, "The Universal Render Pipeline package is required for the supplied URP materials.");

        Texture2D albedo = Texture("BaseColor");
        Texture2D mask = Texture("Mask_URP");
        Texture2D glow = Texture("Emission");
        if (!AssetDatabase.IsValidFolder(AssetRoot + "/Materials"))
            AssetDatabase.CreateFolder(AssetRoot, "Materials");
        var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        foreach (string role in Roles)
        {
            string materialName = "Northridge_" + role;
            string path = AssetRoot + "/Materials/" + materialName + ".mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader) { name = materialName };
                AssetDatabase.CreateAsset(m, path);
            }
            else
                m.shader = shader;

            m.SetTexture("_BaseMap", albedo);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_WorkflowMode", 1f);
            m.SetFloat("_Cull", (float)CullMode.Back);
            if (role == "Body")
            {
                m.SetTexture("_MetallicGlossMap", mask);
                m.SetTexture("_OcclusionMap", mask);
                m.SetFloat("_Metallic", 1f);
                m.SetFloat("_Smoothness", 1f);
                m.SetFloat("_SmoothnessTextureChannel", 0);
                m.SetFloat("_OcclusionStrength", .7f);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            else if (role == "Glass")
            {
                m.SetFloat("_Metallic", .018f);
                m.SetFloat("_Smoothness", .637f);
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                m.SetFloat("_Smoothness", .59f);
                m.SetTexture("_EmissionMap", glow);
                m.SetColor("_EmissionColor", new Color(.43f, .43f, .43f));
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(m);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), materialName), m);
        }
        AssetDatabase.SaveAssets();
        importer.SaveAndReimport();
        imported = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(imported);
        GameObject vehicle = null;
        try
        {
            vehicle = NorthridgeTruckPhysicsSetup.Create(instance);
            var renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Require(renderers.Length == 1, "Expected one skinned renderer.");
            var renderer = renderers[0];
            Require(renderer.sharedMaterials.Select(m => m.name).OrderBy(n => n)
                .SequenceEqual(Roles.Select(n => "Northridge_" + n).OrderBy(n => n)), "FBX material remap failed.");
            renderer.quality = SkinQuality.Bone1;
            Bounds bounds = renderer.localBounds;
            bounds.Expand(new Vector3(2.4f, .5f, 2.4f));
            renderer.localBounds = bounds;
            PrefabUtility.SaveAsPrefabAsset(vehicle, PrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(vehicle != null ? vehicle : instance);
        }
        AssetDatabase.SaveAssets();
    }

    private static Texture2D Texture(string suffix)
    {
        string path = AssetRoot + "/Textures/Northridge_" + suffix + ".png";
        var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        Require(t != null && t.width == 4096 && t.height == 4096, "Missing or resized atlas " + path);
        return t;
    }

    public static void BuildValidateExport()
    {
        BuildPrefab();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        var screen = new Mesh();
        try
        {
            Require(instance.GetComponent<Rigidbody>() != null &&
                    instance.GetComponentsInChildren<WheelCollider>(true).Length == 4 &&
                    instance.GetComponent<NorthridgeTruckDrive>() != null,
                "Vehicle physics or drive bindings are missing.");
            var renderer = instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var transforms = instance.GetComponentsInChildren<Transform>(true).ToDictionary(t => t.name);
            string[] bones = {"Chassis", "Cab_Door_L", "Cab_Door_R", "Cargo_Door_L", "Cargo_Door_R",
                "Steer_FL", "Steer_FR", "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR", "Steering_Wheel", "Gear_Shift"};
            Require(bones.All(transforms.ContainsKey), "Some rig bones are missing.");
            Require(transforms["Wheel_FL"].parent == transforms["Steer_FL"] &&
                    transforms["Wheel_FR"].parent == transforms["Steer_FR"], "Wheel hierarchy incorrect.");
            Require(((ModelImporter)AssetImporter.GetAtPath(ModelPath)).animationType == ModelImporterAnimationType.Generic,
                "Rig imported with the wrong animation type.");
            var avatar = instance.GetComponentInChildren<Animator>(true)?.avatar;
            Require(avatar != null && avatar.isValid && !avatar.isHuman, "Generic Avatar is missing or invalid.");
            var front = instance.transform.InverseTransformPoint(transforms["Wheel_FL"].position);
            var rear = instance.transform.InverseTransformPoint(transforms["Wheel_RL"].position);
            Require(front.z > rear.z + 3f && front.x < -.6f, "Vehicle is not +Z forward / +Y up at meter scale.");
            int triangleCount = Enumerable.Range(0, renderer.sharedMesh.subMeshCount)
                .Sum(i => (int)renderer.sharedMesh.GetIndexCount(i) / 3);
            Require(triangleCount == 16200 && renderer.sharedMesh.subMeshCount == 3, "Geometry changed on import.");
            renderer.BakeMesh(screen);
            var rest = screen.vertices;
            foreach (string name in bones.Skip(1))
            {
                Transform control = transforms[name];
                Quaternion start = control.localRotation;
                control.localRotation = start * Quaternion.AngleAxis(30, Vector3.up);
                renderer.BakeMesh(screen);
                var posed = screen.vertices;
                int moved = 0;
                for (int i = 0; i < rest.Length; i++)
                    if ((posed[i] - rest[i]).sqrMagnitude > 1e-7f)
                        moved++;
                Require(moved > 3 && moved < rest.Length, "Isolated articulation failed: " + name);
                control.localRotation = start;
            }
            Require(!((TextureImporter)AssetImporter.GetAtPath(AssetRoot + "/Textures/Northridge_Mask_URP.png")).sRGBTexture,
                "The data mask must be linear.");
            string destination = Environment.GetEnvironmentVariable("NORTHRIDGE_PACKAGE");
            Require(!string.IsNullOrEmpty(destination), "Missing package output path.");
            AssetDatabase.ExportPackage(AssetRoot, destination, ExportPackageOptions.Recurse);
            Require(File.Exists(destination), "Unity package export failed.");
            Debug.Log("NORTHRIDGE_VERIFY_OK Unity " + Application.unityVersion + ", " + triangleCount +
                " triangles, " + renderer.sharedMesh.vertexCount + " imported vertices, 13 rig bones, 3 material slots, +Z forward.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(screen);
            UnityEngine.Object.DestroyImmediate(instance);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
