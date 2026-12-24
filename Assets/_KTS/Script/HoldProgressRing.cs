using UnityEngine;
using UnityEngine.UI;

namespace KTS
{
    // A hollow clockwise gauge around the existing crosshair.
    public sealed class HoldProgressRing : MaskableGraphic
    {
        private float progress;

        internal void SetProgress(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(value, progress)) return;
            progress = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float radius = Mathf.Min(rectTransform.rect.width, rectTransform.rect.height) * 0.5f;
            Arc(mesh, radius, 9f, 1f, new Color32(10, 13, 16, 190));
            Arc(mesh, radius - 2f, 5f, 1f, new Color32(210, 210, 210, 88));
            Arc(mesh, radius - 2f, 5f, progress, new Color32(255, 230, 171, 255));
        }

        private static void Arc(VertexHelper mesh, float radius, float width, float fill, Color32 tint)
        {
            int steps = Mathf.CeilToInt(128 * fill);
            for (int i = 0; i <= steps && steps > 0; i++)
            {
                float angle = 2f * Mathf.PI * fill * i / steps;
                Vector3 ray = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
                int k = mesh.currentVertCount;
                mesh.AddVert(ray * radius, tint, Vector2.zero);
                mesh.AddVert(ray * (radius - width), tint, Vector2.zero);
                if (i == 0) continue;
                mesh.AddTriangle(k - 2, k, k - 1);
                mesh.AddTriangle(k - 1, k, k + 1);
            }
        }
    }
}
