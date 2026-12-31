using UnityEngine;

namespace KTS
{
    public class ItemOutline : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameObject outlineObject;

        [SerializeField] private Transform outlineModel;

        // 가구는 원본 메시를 공유한다. 기존 상자는 프리팹의 외곽선을 그대로 쓴다.
        private void BindModel()
        {
            var source = outlineModel.GetComponentInChildren<MeshFilter>();
            if (source == null || source.sharedMesh == null) return;

            var target = outlineObject.transform;
            target.SetParent(source.transform, false);
            target.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            target.localScale = Vector3.one;
            outlineObject.GetComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var renderer = outlineObject.GetComponent<MeshRenderer>();
            var materials = new Material[source.sharedMesh.subMeshCount];
            System.Array.Fill(materials, renderer.sharedMaterial);
            renderer.sharedMaterials = materials;

            // Transparent surfaces do not hide the back faces of the outline mesh.
            if (!source.TryGetComponent<MeshRenderer>(out var sourceRenderer)) return;
            var originals = sourceRenderer.sharedMaterials;
            MaterialPropertyBlock hidden = null;
            for (int i = 0; i < materials.Length; i++)
            {
                var original = i < originals.Length ? originals[i] : null;
                bool skip = original && original.renderQueue > (int)UnityEngine.Rendering.RenderQueue.GeometryLast &&
                            (!original.HasProperty("_ZWrite") || original.GetFloat("_ZWrite") == 0f);
                if (skip && hidden == null)
                {
                    hidden = new MaterialPropertyBlock();
                    hidden.SetFloat("_Width", 0f);
                }
                renderer.SetPropertyBlock(skip ? hidden : null, i);
            }
        }

        public void SetModel(Transform model)
        {
            outlineModel = model;
            if (outlineObject != null) BindModel();
        }

        private void Awake()
        {
            SetOutline(false);
            if (outlineModel != null && outlineObject != null) BindModel();
        }

        private MeshRenderer line;
        private MaterialPropertyBlock saved, tint;
        private Color last;
        private bool tinted;

        // 메시 단위로 숨긴 투명 재질은 유지하고 로컬 렌더러의 외곽선 색만 변경한다.
        internal void RefreshTint()
        {
            if (!outlineObject) return;
            if (!GameOptionManager.TintLines)
            {
                if (tinted && line) line.SetPropertyBlock(saved.isEmpty ? null : saved);
                tinted=false;
                return;
            }
            Color color=GameOptionManager.LineColor;
            if (tinted && color==last) return;
            if (!line && !outlineObject.TryGetComponent(out line)) return;
            if (!tinted)
            {
                saved ??= new MaterialPropertyBlock();
                tint ??= new MaterialPropertyBlock();
                line.GetPropertyBlock(saved);
                line.GetPropertyBlock(tint);
            }
            last=color;
            tinted=true;
            tint.SetColor("_BaseColor",color);
            tint.SetColor("_OutlineColor",color);
            line.SetPropertyBlock(tint);
        }

        public void SetOutline(bool active)
        {
            if (active) RefreshTint();
            if (outlineObject != null && outlineObject.activeSelf != active)
                outlineObject.SetActive(active);
        }

        private void OnDisable()
        {
            SetOutline(false);
        }
    }
}
