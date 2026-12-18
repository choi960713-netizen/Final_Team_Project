using UnityEngine;

namespace KTS
{
    // 네트워크 아이템은 그대로 두고 첫 집기 때 보이는 책만 바꾼다.
    public sealed class BookPickupVisual : MonoBehaviour
    {
        public GameObject[] opened;
        public GameObject[] closed;
        public Vector3 openSize, closedSize;
        public bool standalone;
        private bool isClosed;

        public void ShowClosed(bool close)
        {
            if (isClosed == close) return;
            isClosed = close;
            for (int i = 0; i < opened.Length; i++)
            {
                opened[i].SetActive(!close);
                closed[i].SetActive(close);
            }

            // 탁자에 놓인 책은 탁자 외곽선과 충돌 크기를 바꾸지 않는다.
            if (!standalone) return;
            GetComponent<BoxCollider>().size = close ? closedSize : openSize;
            var model = (close ? closed[0] : opened[0]).GetComponentInChildren<MeshFilter>();
            if (model && TryGetComponent(out ItemOutline outline)) outline.SetModel(model.transform);
        }
    }
}
