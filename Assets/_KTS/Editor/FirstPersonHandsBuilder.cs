using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace KTS
{
    public sealed class FirstPersonHandsBuilder : IPreprocessBuildWithReport
    {
        private const string Folder = "Assets/_KTS/Resources";
        private const string Path = Folder + "/KTSFirstPersonHands.asset";
        private const string Player = "Assets/_KTS/Prefabs/Player01.prefab";

        [InitializeOnLoadMethod]
        private static void Schedule() => EditorApplication.delayCall += Ensure;

        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) => Ensure();

        [MenuItem("Tools/KTS/Rebuild First Person Hands")]
        private static void Rebuild() => Build(true);

        private static void Ensure()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) Build(false);
        }

        private static void Build(bool force)
        {
            var player = AssetDatabase.LoadAssetAtPath<GameObject>(Player);
            if (!player) return;
            string version = "1-" + AssetDatabase.GetAssetDependencyHash(Player);
            var asset = AssetDatabase.LoadAssetAtPath<FirstPersonHands>(Path);
            if (!force && asset && asset.version == version) return;

            var sources = new List<Mesh>();
            var hands = new List<Mesh>();
            foreach (var renderer in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh source = renderer.sharedMesh;
                if (!source || sources.Contains(source)) continue;
                var bones = renderer.bones;
                var left = System.Array.Find(bones, b => b && b.name.EndsWith("LeftHand"));
                var right = System.Array.Find(bones, b => b && b.name.EndsWith("RightHand"));
                if (!left || !right) continue;
                Mesh mesh = Extract(renderer, left, right);
                if (!mesh) continue;
                sources.Add(source);
                hands.Add(mesh);
            }
            if (hands.Count == 0)
                throw new BuildFailedException("Player01 프리팹에서 손 메시를 찾을 수 없습니다.");

            if (!asset)
            {
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_KTS", "Resources");
                asset = ScriptableObject.CreateInstance<FirstPersonHands>();
                AssetDatabase.CreateAsset(asset, Path);
            }
            if (asset.hands != null)
                foreach (var old in asset.hands)
                    if (old && AssetDatabase.GetAssetPath(old) == Path) Object.DestroyImmediate(old, true);
            foreach (var hand in hands) AssetDatabase.AddObjectToAsset(hand, asset);
            asset.sources = sources.ToArray();
            asset.hands = hands.ToArray();
            asset.version = version;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        private static Mesh Extract(SkinnedMeshRenderer renderer, Transform left, Transform right)
        {
            Mesh source = renderer.sharedMesh;
            Transform[] bones = renderer.bones;
            var handBone = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                handBone[i] = bones[i] && (bones[i].IsChildOf(left) || bones[i].IsChildOf(right));

            var weights = source.boneWeights;
            if (weights.Length == 0 || bones.Length == 0) return null;
            var keep = new bool[weights.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                float sum = (handBone[w.boneIndex0] ? w.weight0 : 0f)
                    + (handBone[w.boneIndex1] ? w.weight1 : 0f)
                    + (handBone[w.boneIndex2] ? w.weight2 : 0f)
                    + (handBone[w.boneIndex3] ? w.weight3 : 0f);
                keep[i] = sum >= 0.25f;
            }

            // 바인드 포즈와 UV, 서브메시 순서를 보존하고 손목 경계까지 포함한다.
            var mesh = new Mesh
            {
                name = source.name + "_Hands",
                indexFormat = source.indexFormat,
                vertices = source.vertices,
                normals = source.normals,
                tangents = source.tangents,
                uv = source.uv,
                colors32 = source.colors32,
                bindposes = source.bindposes,
                boneWeights = weights,
                subMeshCount = source.subMeshCount
            };
            int count = 0;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                int[] indices = source.GetTriangles(sub);
                var selected = new List<int>();
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    if (!keep[a] && !keep[b] && !keep[c]) continue;
                    selected.Add(a);
                    selected.Add(b);
                    selected.Add(c);
                }
                mesh.SetTriangles(selected, sub, false);
                count += selected.Count;
            }
            if (count == 0)
            {
                Object.DestroyImmediate(mesh);
                return null;
            }
            mesh.bounds = source.bounds;
            return mesh;
        }
    }
}
