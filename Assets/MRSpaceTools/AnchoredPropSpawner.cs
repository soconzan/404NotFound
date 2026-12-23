using System;
using System.Collections;
using Meta.XR.MRUtilityKit;
using UnityEngine;
namespace Classroom.SpaceTools
{
    // Resources/MRSpaceTools/Props 안의 배치 설정(MonitorPlacement)마다,
    // 실제 기기에서 MRUK 공간이 로드되면 지정한 앵커(UUID) 기준 위치에 프리팹을 생성합니다.
    // 앵커 로컬 좌표를 쓰므로 실제 벽/책상 위치를 그대로 따라갑니다.
    public sealed class AnchoredPropSpawner : MonoBehaviour
    {
        private const float WallDepthBias = 0.06f; // m
        public const float FloorSnapRange = 0.10f; // m, 밑면이 실제 바닥에서 이 안이면 바닥에 서 있는 소품으로 보고 바닥에 붙임
        private MRUK kit;
        private MonitorPlacement[] placements;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
#if UNITY_ANDROID || UNITY_EDITOR
            var list = Resources.LoadAll<MonitorPlacement>("MRSpaceTools/Props");
            if (list.Length == 0) return;
            var go = new GameObject("Anchored Prop Placement");
            DontDestroyOnLoad(go);
            go.AddComponent<AnchoredPropSpawner>().placements = list;
#endif
        }

        private IEnumerator Start()
        {
            while (MRUK.Instance == null) yield return null;
            kit = MRUK.Instance;
            kit.RegisterSceneLoadedCallback(Spawn);
        }

        private void OnDestroy()
        {
            if (kit != null) kit.SceneLoadedEvent.RemoveListener(Spawn);
        }

        private void Spawn()
        {
            foreach (var p in placements)
            {
                if (p == null || p.Prefab == null || !Guid.TryParse(p.AnchorUuid, out var uuid)) continue;
                var marker = "Prop - " + p.name;
                MRUKAnchor target = null;
                foreach (var room in kit.Rooms)
                    foreach (var anchor in room.Anchors)
                        if (anchor != null && anchor.Anchor.Uuid == uuid) target = anchor;
                if (target == null) { Debug.LogWarning($"[AnchoredProp] Anchor {uuid} for {p.name} not found. Not placed."); continue; }
                if (target.transform.Find(marker) != null) continue;
                var prop = Instantiate(p.Prefab, target.transform, false);
                prop.name = marker;
                prop.transform.localPosition = p.LocalPosition;
                prop.transform.localRotation = p.LocalRotation;
                prop.transform.localScale = p.LocalScale;
                if (SnapToRealFloor(prop, target.Room)) SnapBackToWall(prop, target);
                // 벽에 붙는 소품(시계·로커·서랍장 등)은 실제 벽의 깊이 측정 오차(1~2cm)에 가려져 벽 속에 묻혀 보이므로
                // 화이트보드처럼 가림 판정을 앞으로 당김 (일반 소품은 1cm)
                bool onWall = target.PlaneRect.HasValue && Mathf.Abs(target.transform.forward.y) < 0.3f;
                PropOcclusion.Apply(prop, onWall ? WallDepthBias : -1f);
                Debug.Log($"[AnchoredProp] Spawned {p.name} on anchor {uuid} at {prop.transform.position}.");
            }
        }

        // 바닥에 서 있는 소품(로커·서랍장·가벽 등)의 밑면을 실제 바닥(표면 메시로 찾은 높이, FloorCorrection)에 딱 붙임.
        // 스캔 바닥 면이 실제보다 높게 잡히는 오차와, 배치값에 남은 틈(옛 스캔 기준으로 저장된 높이)을 함께 없앰
        // 반환: 바닥에 서 있는 소품인지 (밑면이 바닥에서 10cm 넘게 떨어진 시계·키패드는 그대로)
        private static bool SnapToRealFloor(GameObject prop, MRUKRoom room)
        {
            if (room == null || room.FloorAnchor == null) return false;
            float bottom = float.PositiveInfinity;
            foreach (var r in prop.GetComponentsInChildren<Renderer>(false))
                if (r.enabled && r.bounds.size.sqrMagnitude > 0f) bottom = Mathf.Min(bottom, r.bounds.min.y);
            if (float.IsInfinity(bottom)) return false;
            float gap = bottom - FloorCorrection.FloorY(room); // + = 바닥에서 떠 있음
            if (Mathf.Abs(gap) > FloorSnapRange) return false;
            if (Mathf.Abs(gap) < 0.002f) return true;
            prop.transform.position -= Vector3.up * gap;
            Debug.Log($"[AnchoredProp] {prop.name} moved {-gap * 100f:F1} cm to stand on the real floor.");
            return true;
        }

        // 벽 앞에 서 있는 소품(서랍장·가벽 등)의 뒷면을 실제 벽 표면에 붙임.
        // 배치값에 남아 있던 작은 틈(옛 스캔 기준)과 스캔 벽 위치 오차를 함께 없앰. 일부러 벽에서 떨어뜨린 것(8cm 이상)은 그대로
        private static void SnapBackToWall(GameObject prop, MRUKAnchor wall)
        {
            if (wall == null || !wall.PlaneRect.HasValue || Mathf.Abs(wall.transform.forward.y) > 0.3f) return;
            float back = float.PositiveInfinity;
            foreach (var r in prop.GetComponentsInChildren<Renderer>(true))
            {
                var b = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    back = Mathf.Min(back, wall.transform.InverseTransformPoint(r.transform.TransformPoint(corner)).z);
                }
            }
            if (float.IsInfinity(back)) return;
            float gap = back - FloorCorrection.WallOffset(wall); // + = 벽에서 떠 있음
            if (gap < -0.03f || gap > 0.08f || Mathf.Abs(gap) < 0.002f) return;
            prop.transform.position -= wall.transform.forward * gap;
            Debug.Log($"[AnchoredProp] {prop.name} moved {gap * 100f:F1} cm to touch the real wall.");
        }
    }
}
