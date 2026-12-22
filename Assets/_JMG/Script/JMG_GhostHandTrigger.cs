
using UnityEngine;

namespace KTS
{
    public class JMG_GhostHandTrigger : MonoBehaviour
    {
        private JMG_GhostHandGrab grabController;

        private void Awake()
        {
            grabController =
                GetComponentInParent<JMG_GhostHandGrab>();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (grabController != null)
                grabController.TryGrab(other);
        }
    }
}
