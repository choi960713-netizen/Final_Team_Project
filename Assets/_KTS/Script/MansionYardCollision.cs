using UnityEngine;
using UnityEngine.SceneManagement;

namespace KTS
{
    internal static class MansionYardCollision
    {
        // GrandHallCourtyard: exterior openings only, in metres from the courtyard origin.
        // xMin, zMin, xMax, zMax. Exclude the central hall cutout and indoor floors.
        private static readonly Vector4[] Openings =
        {
            new(58.34f, 18.50f, 61.46f, 20.72f),
            new(56.44f, -17.28f, 59.10f, -14.06f),
            new(32.75f, 16.58f, 34.02f, 17.88f),
            new(32.13f, -23.27f, 33.38f, -22.06f),
            new(26.02f, 47.44f, 27.21f, 48.80f),
            new(12.14f, -32.95f, 14.79f, -29.83f),
            new(18.97f, 40.20f, 21.13f, 42.36f),
            new(8.52f, 52.92f, 9.27f, 53.84f),
            new(-89.45f, -39.42f, -88.71f, -38.62f)
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        private static void Install(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name != "Mansion_GroundsAndGarden") continue;
                foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter.sharedMesh;
                    if (!mesh || mesh.name is not ("Courtyard_0" or "Courtyard_1" or "Courtyard_2" or "Courtyard_3"))
                        continue;

                    EnsureSurface(filter, mesh);
                    if (mesh.name == "Courtyard_1") CoverOpenings(filter.transform);
                }
            }
        }

        private static void EnsureSurface(MeshFilter filter, Mesh mesh)
        {
            foreach (var collider in filter.GetComponents<MeshCollider>())
                if (collider.enabled && !collider.isTrigger && !collider.convex && collider.sharedMesh == mesh)
                    return;

            // Keep existing colliders intact. Use the same transform as the visible replacement mesh.
            const string name = "Yard Surface Collision";
            if (filter.transform.Find(name)) return;
            var surface = new GameObject(name);
            surface.transform.SetParent(filter.transform, false);
            surface.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private static void CoverOpenings(Transform terrain)
        {
            const string name = "Yard Ground Patches";
            if (terrain.Find(name)) return;
            var patches = new GameObject(name);
            patches.transform.SetParent(terrain, false);
            // Terrain is rotated -90 degrees around X. Its local Z is height.
            // Overlap each rim by 20 cm; keep the top just below the lowest rim.
            const float thickness = .45f;
            for (int i = 0; i < Openings.Length; i++)
            {
                Vector4 b = Openings[i];
                var box = patches.AddComponent<BoxCollider>();
                box.center = new Vector3((b.x + b.z) * .5f, -(b.y + b.w) * .5f, -.77f - thickness * .5f);
                box.size = new Vector3(b.z - b.x + .4f, b.w - b.y + .4f, thickness);
            }
        }
    }
}
