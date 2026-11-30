using UnityEngine;

namespace KTS
{
    public class ItemOutline : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameObject outlineObject;

        private void Awake()
        {
            SetOutline(false);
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