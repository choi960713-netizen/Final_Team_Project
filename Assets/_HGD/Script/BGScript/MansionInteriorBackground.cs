using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HGD.Mansion
{
    [DisallowMultipleComponent]
    public sealed class MansionInteriorBackground : MonoBehaviour
    {
        [Tooltip("아치문 통과 기준. 로컬 +Z가 저택 내부를 향합니다.")]
        [SerializeField] private Transform archThreshold;
        [Tooltip("실내 카메라에만 숨길 외부 지오메트리 루트입니다.")]
        [SerializeField] private Transform[] exteriorRoots;
        [SerializeField] private Vector3 interiorCenter = new Vector3(0, 8, 40);
        [SerializeField] private Vector3 interiorSize = new Vector3(112, 38, 84);
        [SerializeField, Min(.02f)] private float crossingMargin = .24f;
        [SerializeField, Min(.2f)] private float openingHalfWidth = 2.34f;
        [SerializeField, Min(1f)] private float openingHeight = 4.8f;
        [SerializeField] private Color insideBackground = new Color(.018f, .025f, .037f);

        private readonly Dictionary<Camera, CrossingState> cameras = new Dictionary<Camera, CrossingState>();
        private readonly Stack<CameraState> renderStates = new Stack<CameraState>();
        private readonly Stack<CameraState> freeStates = new Stack<CameraState>();
        private Renderer[] exteriorRenderers;

        private struct CrossingState
        {
            public Vector3 Position;
            public bool Inside;
        }

        private sealed class CameraState
        {
            public Camera Camera;
            public CameraClearFlags Clear;
            public Color Background;
            public readonly List<Renderer> Hidden = new List<Renderer>();
        }

        private void OnEnable()
        {
            var renderers = new HashSet<Renderer>();
            if (exteriorRoots != null)
                foreach (var root in exteriorRoots)
                    if (root)
                        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                            renderers.Add(renderer);
            exteriorRenderers = new Renderer[renderers.Count];
            renderers.CopyTo(exteriorRenderers);
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            while (renderStates.Count > 0)
                Restore(renderStates.Pop());
            cameras.Clear();
            freeStates.Clear();
        }

        // 문턱에 걸쳐 있을 때 화면이 깜빡이지 않도록 들어오는 선과 나가는 선을 다르게 둡니다.
        public bool IsInside(Vector3 worldPosition, bool wasInside)
        {
            if (!archThreshold) return false;
            Vector3 relative = archThreshold.InverseTransformPoint(worldPosition);
            if (!new Bounds(interiorCenter, interiorSize).Contains(relative)) return false;
            return relative.z > (wasInside ? -crossingMargin : crossingMargin);
        }

        private void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!archThreshold || camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera")) return;
            Vector3 relative = archThreshold.InverseTransformPoint(camera.transform.position);
            bool hasPrevious = cameras.TryGetValue(camera, out var previous);
            bool inside = IsInside(camera.transform.position, hasPrevious && previous.Inside);
            if (inside && hasPrevious && !previous.Inside)
            {
                // 문턱을 실제로 통과한 경우에만 전환합니다. 외벽 바깥을 돌아가며 기준 평면을
                // 지나치는 카메라는 실내 카메라로 바뀌지 않습니다.
                float fraction = Mathf.InverseLerp(previous.Position.z, relative.z, crossingMargin);
                Vector3 crossing = Vector3.Lerp(previous.Position, relative, fraction);
                inside = previous.Position.z <= crossingMargin &&
                         Mathf.Abs(crossing.x) <= openingHalfWidth &&
                         crossing.y >= -.1f && crossing.y <= openingHeight;
            }
            cameras[camera] = new CrossingState { Position = relative, Inside = inside };
            if (!inside) return;

            // 렌더 구간에서만 숨깁니다. 같은 방의 다른 플레이어, 외부 콜라이더와 씬 오브젝트는 그대로 동작합니다.
            var state = freeStates.Count > 0 ? freeStates.Pop() : new CameraState();
            state.Camera = camera;
            state.Clear = camera.clearFlags;
            state.Background = camera.backgroundColor;
            foreach (var renderer in exteriorRenderers)
            {
                if (!renderer || renderer.forceRenderingOff) continue;
                renderer.forceRenderingOff = true;
                state.Hidden.Add(renderer);
            }
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = insideBackground;
            renderStates.Push(state);
        }

        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (renderStates.Count > 0 && renderStates.Peek().Camera == camera)
            {
                var state = renderStates.Pop();
                Restore(state);
                state.Hidden.Clear();
                freeStates.Push(state);
            }
        }

        private static void Restore(CameraState state)
        {
            foreach (var renderer in state.Hidden)
                if (renderer) renderer.forceRenderingOff = false;
            if (!state.Camera) return;
            state.Camera.clearFlags = state.Clear;
            state.Camera.backgroundColor = state.Background;
        }
    }
}
