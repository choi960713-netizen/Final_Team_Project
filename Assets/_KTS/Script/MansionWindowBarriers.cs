using System;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class MansionWindowBarriers
{
    private const string BarrierName = "Wall_Window_BoundaryCollider";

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
            foreach (var pane in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string id = pane.name;
                bool mansionGlass = id.StartsWith("Glass_", StringComparison.OrdinalIgnoreCase)
                    && id.IndexOf("window", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!mansionGlass && !id.StartsWith("HallLower_Glass_", StringComparison.Ordinal))
                    continue;

                if (pane.transform.Find(BarrierName) != null)
                    continue;

                // The mansion panes lie on X or Z walls. Use world bounds because
                // some meshes have their pivot at the building origin.
                Bounds bounds = pane.bounds;
                Vector3 size = bounds.size;
                if (size.y <= 0 || Mathf.Max(size.x, size.z) <= 0)
                    continue;

                size.y += 0.12f;
                if (size.x < size.z)
                {
                    size.x = Mathf.Max(0.3f, size.x);
                    size.z += 0.12f;
                }
                else
                {
                    size.z = Mathf.Max(0.3f, size.z);
                    size.x += 0.12f;
                }

                // Default layer is included by the player KCC and cargo queries.
                var barrier = new GameObject(BarrierName);
                barrier.transform.position = bounds.center;
                barrier.transform.SetParent(pane.transform, true);
                barrier.AddComponent<BoxCollider>().size = size;
            }
        }
    }
}
