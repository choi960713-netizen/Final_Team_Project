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

        public void SetOutline(bool active)
        {
            if (outlineObject != null && outlineObject.activeSelf != active)
                outlineObject.SetActive(active);
        }

        private void OnDisable()
        {
            SetOutline(false);
        }
    }
}
