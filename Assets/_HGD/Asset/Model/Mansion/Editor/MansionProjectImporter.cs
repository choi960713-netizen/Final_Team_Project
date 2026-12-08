using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace HGD.MansionImport
{
    internal sealed class MansionProjectImporter : AssetPostprocessor
    {
        private const string ModelName = "HauntedMansion.fbx";
        private const string SettingsName = "MansionImport.json";
        private readonly Dictionary<string, Material> localMaterials = new(StringComparer.Ordinal);

        [Serializable]
        private sealed class Settings
        {
            public Lamp[] lights = Array.Empty<Lamp>();
            public Collision[] colliders = Array.Empty<Collision>();
            public NodeLabel[] nodes = Array.Empty<NodeLabel>();
        }

        [Serializable]
        private sealed class Lamp
        {
            public string marker = "";
            public string label = "";
            public float[] color = Array.Empty<float>();
            public float intensity = 1f;
            public float range = 8f;
            public bool shadow = false;
            public bool directional = false;
            public string targetMarker = "";
            public float spotAngle = 0f;
            public float innerAngle = 0f;
        }

        [Serializable]
        private sealed class Collision
        {
            public string node = "";
            public bool convex = false;
        }

        [Serializable]
        private sealed class NodeLabel
        {
            public string node = "";
            public string label = "";
        }

        private string Folder => Path.GetDirectoryName(assetPath).Replace('\\', '/');

        private bool IsMansion =>
            Path.GetFileName(assetPath) == ModelName && File.Exists(Folder + "/" + SettingsName);

        public override uint GetVersion() => 1;

        private void OnPreprocessModel()
        {
            if (!IsMansion)
                return;

            var importer = (ModelImporter)assetImporter;
            importer.preserveHierarchy = true;
            importer.importLights = false;
            importer.importCameras = false;
            importer.importAnimation = false;
            importer.addCollider = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialName = ModelImporterMaterialName.BasedOnMaterialName;
        }

        private Material FindMaterial(string sourceName)
        {
            const string materialNamespace = "Material::";
            if (sourceName.StartsWith(materialNamespace, StringComparison.Ordinal))
                sourceName = sourceName.Substring(materialNamespace.Length);
            if (localMaterials.TryGetValue(sourceName, out var result))
                return result;

            var path = Folder + "/Materials/" + sourceName + ".mat";
            if (!File.Exists(path))
                return null;
            context.DependsOnArtifact(path);
            result = AssetDatabase.LoadAssetAtPath<Material>(path);
            localMaterials[sourceName] = result;
            return result;
        }

        private Material OnAssignMaterialModel(Material imported, Renderer renderer)
        {
            return IsMansion && imported != null ? FindMaterial(imported.name) : null;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!IsMansion)
                return;

            var settingsPath = Folder + "/" + SettingsName;
            context.DependsOnSourceAsset(settingsPath);
            var settings = JsonUtility.FromJson<Settings>(File.ReadAllText(settingsPath));
            var markers = new Dictionary<string, Transform>(StringComparer.Ordinal);
            var collisions = new Dictionary<string, bool>(StringComparer.Ordinal);
            var labels = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var spec in settings.colliders)
                collisions[spec.node] = spec.convex;
            foreach (var spec in settings.nodes)
                labels[spec.node] = spec.label;

            foreach (var node in root.GetComponentsInChildren<Transform>(true))
            {
                if (node.name.StartsWith("HM_L_", StringComparison.Ordinal) ||
                    node.name.StartsWith("HM_T_", StringComparison.Ordinal))
                    markers[node.name] = node;

                if (collisions.TryGetValue(node.name, out var convex) &&
                    node.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                {
                    var collider = node.gameObject.AddComponent<MeshCollider>();
                    collider.convex = convex;
                    collider.sharedMesh = filter.sharedMesh;
                }
                if (labels.TryGetValue(node.name, out var label))
                    node.name = label;
            }

            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; ++i)
                {
                    if (materials[i] == null)
                        continue;
                    var external = FindMaterial(materials[i].name);
                    if (external == null || materials[i] == external)
                        continue;
                    materials[i] = external;
                    changed = true;
                }
                if (changed)
                    renderer.sharedMaterials = materials;
            }

            foreach (var spec in settings.lights)
            {
                if (!markers.TryGetValue(spec.marker, out var node) || spec.color.Length != 3)
                    continue;

                var light = node.gameObject.AddComponent<Light>();
                var isSpot = spec.spotAngle > 0 && markers.ContainsKey(spec.targetMarker);
                light.type = spec.directional ? LightType.Directional : isSpot ? LightType.Spot : LightType.Point;
                light.lightmapBakeType = LightmapBakeType.Realtime;
                light.color = new Color(spec.color[0], spec.color[1], spec.color[2]);
                light.intensity = spec.intensity;
                light.shadows = spec.shadow ? LightShadows.Soft : LightShadows.None;
                light.shadowStrength = .64f;
                if (spec.directional)
                    node.localRotation = Quaternion.Euler(47, -32, 0);
                else
                    light.range = spec.range;

                if (isSpot)
                {
                    var aim = markers[spec.targetMarker];
                    node.rotation = Quaternion.LookRotation(aim.position - node.position);
                    light.spotAngle = spec.spotAngle;
                    light.innerSpotAngle = spec.innerAngle;
                    aim.name = spec.label + " aim";
                }
                node.name = spec.label;
            }
        }
    }
}
