using System;
using System.Collections.Generic;
using KTS;
using UnityEngine;
using UnityEngine.Rendering;

namespace HGD.Mansion
{
    [DisallowMultipleComponent]
    public sealed class MansionRoomVisibility : MonoBehaviour
    {
        [Serializable]
        internal sealed class Entrance
        {
            public MansionDoorRig door;
            public Vector3 point;
        }

        [Serializable]
        internal sealed class Room
        {
            public string label;
            public Bounds[] zones;
            public Entrance[] entrances;
            public Renderer[] contents;
            public Transform extraContents;
        }

        [SerializeField] private Room[] rooms = Array.Empty<Room>();

        private readonly Dictionary<Camera, List<Renderer>> hiddenByCamera = new();
        private readonly Dictionary<CarryableItem, Renderer[]> carriedPropRenderers = new();
        private readonly List<CarryableItem> removedProps = new();
        private float nextPropScan;
        private bool hasScriptablePipeline;

        private void OnEnable()
        {
            hasScriptablePipeline = GraphicsSettings.currentRenderPipeline != null;
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
            Camera.onPreCull += BeforeBuiltInCamera;
            Camera.onPostRender += AfterBuiltInCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            Camera.onPreCull -= BeforeBuiltInCamera;
            Camera.onPostRender -= AfterBuiltInCamera;
            foreach (var list in hiddenByCamera.Values) Restore(list);
            hiddenByCamera.Clear();
            carriedPropRenderers.Clear();
            nextPropScan = 0;
        }

        private void BeginCamera(ScriptableRenderContext context, Camera camera) => Apply(camera);
        private void EndCamera(ScriptableRenderContext context, Camera camera) => Undo(camera);
        private void BeforeBuiltInCamera(Camera camera) { if (!hasScriptablePipeline) Apply(camera); }
        private void AfterBuiltInCamera(Camera camera) { if (!hasScriptablePipeline) Undo(camera); }

        private int FindRoom(Vector3 worldPoint)
        {
            Vector3 point = transform.InverseTransformPoint(worldPoint);
            for (int i = 0; i < rooms.Length; i++)
                foreach (Bounds zone in rooms[i].zones)
                    if (zone.Contains(point)) return i;
            return -1;
        }

        // 방 안에서는 현재 방을 우선합니다. 복도에서는 가까이서 바라보는 열린 문으로 방을 고릅니다.
        private int FocusRoom(Vector3 cameraPosition, Vector3 cameraForward)
        {
            int inside = FindRoom(cameraPosition);
            // 현재 방에서 다른 방으로 이어지는 문을 바라보면 문 너머의 방도 보이게 합니다.

            int visible = inside;
            float best = float.PositiveInfinity;
            for (int i = 0; i < rooms.Length; i++)
            {
                if (i == inside) continue;
                foreach (var entrance in rooms[i].entrances)
                {
                    if (!entrance.door || !entrance.door.IsOpen) continue;
                    Vector3 delta = transform.TransformPoint(entrance.point) - cameraPosition;
                    if (Mathf.Abs(delta.y) > 2.8f) continue;
                    float distance = delta.magnitude;
                    if (distance > 11f) continue;
                    float facing = distance > .01f ? Vector3.Dot(delta / distance, cameraForward) : 1;
                    if (distance > 2.1f && facing < .23f) continue;
                    Vector3 approach = Vector3.ProjectOnPlane(delta, Vector3.up).normalized;
                    int beyond = FindRoom(cameraPosition + delta + approach * .87f);
                    if (inside >= 0 && (distance > 4.8f || facing < .55f || beyond != i)) continue;
                    float score = distance + (1 - facing) * 5f + (beyond == i ? -2f : 0f);
                    if (score >= best) continue;
                    best = score;
                    visible = i;
                }
            }
            return visible;
        }

        private void RefreshProps()
        {
            if (Time.unscaledTime < nextPropScan) return;
            nextPropScan = Time.unscaledTime + .75f;
            removedProps.Clear();
            foreach (var prop in carriedPropRenderers.Keys)
                if (!prop) removedProps.Add(prop);
            foreach (var prop in removedProps) carriedPropRenderers.Remove(prop);
            foreach (var prop in FindObjectsByType<CarryableItem>(FindObjectsSortMode.None))
                if (prop.gameObject.scene == gameObject.scene && !carriedPropRenderers.ContainsKey(prop))
                    carriedPropRenderers.Add(prop, prop.GetComponentsInChildren<Renderer>(true));
        }

        private void Apply(Camera camera)
        {
            if (!camera || camera.cameraType != CameraType.Game || camera.gameObject.scene != gameObject.scene) return;
            RefreshProps();
            int inside = FindRoom(camera.transform.position);
            int visible = FocusRoom(camera.transform.position, camera.transform.forward);
            if (!hiddenByCamera.TryGetValue(camera, out var hidden))
            {
                hidden = new List<Renderer>();
                hiddenByCamera.Add(camera, hidden);
            }

            for (int i = 0; i < rooms.Length; i++)
            {
                if (i == visible || i == inside) continue;
                foreach (var renderer in rooms[i].contents) Hide(renderer, hidden);
                var parent = rooms[i].extraContents;
                if (parent)
                    foreach (var renderer in parent.GetComponentsInChildren<Renderer>(true))
                        if (!renderer.GetComponentInParent<CarryableItem>()) Hide(renderer, hidden);
            }

            // 네트워크 운반 물건은 처음 있던 방에 묶지 않습니다. 복도로 들고 나오면 바로 보입니다.
            foreach (var pair in carriedPropRenderers)
            {
                if (!pair.Key || !pair.Key.gameObject.activeInHierarchy) continue;
                int current = FindRoom(pair.Key.transform.position + Vector3.up * .25f);
                if (current < 0 || current == visible || current == inside) continue;
                foreach (var renderer in pair.Value) Hide(renderer, hidden);
            }
        }

        private void Undo(Camera camera)
        {
            if (hiddenByCamera.TryGetValue(camera, out var hidden))
                Restore(hidden);
        }

        private static void Restore(List<Renderer> hidden)
        {
            foreach (var renderer in hidden)
                if (renderer) renderer.forceRenderingOff = false;
            hidden.Clear();
        }

        private static void Hide(Renderer renderer, List<Renderer> hidden)
        {
            if (!renderer || renderer.forceRenderingOff) return;
            renderer.forceRenderingOff = true;
            hidden.Add(renderer);
        }
    }
}

