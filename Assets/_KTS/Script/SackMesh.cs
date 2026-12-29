using UnityEngine;

namespace KTS
{
    internal static class SackMesh
    {
        private static Mesh mesh;
        private static Texture2D cloth;

        internal static void Apply(GameObject root)
        {
            if (!mesh) Build();
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            var outline = root.transform.Find("Outline");
            if (outline) outline.GetComponent<MeshFilter>().sharedMesh = mesh;
            var props = new MaterialPropertyBlock();
            props.SetTexture("_BaseMap", cloth);
            props.SetColor("_BaseColor", Color.white);
            root.GetComponent<MeshRenderer>().SetPropertyBlock(props);
        }

        private static void Build()
        {
            const int sides = 64;
            float[] heights = { -.5f,-.5f,-.45f,-.32f,-.1f,.09f,.21f,.30f,.31f,.35f,.36f,.46f,.5f,.45f,.36f };
            float[] widths = { 0,.32f,.44f,.48f,.49f,.47f,.38f,.14f,.16f,.16f,.14f,.25f,.23f,.19f,0 };
            var vertices = new Vector3[heights.Length * (sides + 1)];
            var uv = new Vector2[vertices.Length];
            var indices = new int[(heights.Length - 1) * sides * 6];
            int cursor = 0;
            for (int row = 0; row < heights.Length; row++)
            for (int j = 0; j <= sides; j++)
            {
                int a = row * (sides + 1) + j;
                float u = (float)j / sides, angle = u * 2 * Mathf.PI;
                float y = heights[row];
                float r = widths[row] * (1 + (row >= 10 ? .14f : .02f) * Mathf.Sin(angle * 11 + y * 4));
                if (row >= 11) y -= .04f * (1 + Mathf.Cos(angle * 3));
                vertices[a] = new Vector3(r * Mathf.Cos(angle), y, r * Mathf.Sin(angle));
                uv[a] = new Vector2(u, heights[row] + .5f);
                if (row == 0 || j == 0) continue;
                int b = a - sides - 1;
                indices[cursor++] = b - 1; indices[cursor++] = a - 1; indices[cursor++] = b;
                indices[cursor++] = b; indices[cursor++] = a - 1; indices[cursor++] = a;
            }
            mesh = new Mesh { name = "Tied sack", vertices = vertices, uv = uv, triangles = indices };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            cloth = new Texture2D(512, 256, TextureFormat.RGB24, true);
            var pixels = new Color32[512 * 256];
            var rng = new System.Random(623);
            for (int k = 0; k < pixels.Length; k++)
            {
                int x = k % 512, y = k / 512;
                bool tie = y >= 207 && y <= 217;
                var color = tie ? new Color(.36f,.09f,.04f) : new Color(.68f,.49f,.29f);
                float weave = x % 3 == 0 || y % 3 == 0 ? .7f : 1;
                pixels[k] = color * weave * (.7f + .4f * (float)rng.NextDouble());
            }
            cloth.SetPixels32(pixels);
            cloth.Apply(true, true);
        }
    }
}
