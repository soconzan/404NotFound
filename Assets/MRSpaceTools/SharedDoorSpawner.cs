using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Meta.XR.MRUtilityKit;
using UnityEngine;
namespace Classroom.SpaceTools
{
    // 실제 기기에서 MRUK 공간이 로드되면, 두 방이 공유하는 DOOR_FRAME 앵커 위치에 문을 생성합니다.
    public sealed class SharedDoorSpawner : MonoBehaviour
    {
        private const string Marker = "Shared Door (DoorV6)";
        private MRUK kit;
        private SharedDoorPlacement placement;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
#if UNITY_ANDROID || UNITY_EDITOR
            var settings = Resources.Load<SharedDoorPlacement>("MRSpaceTools/SharedDoorPlacement");
            if (settings == null) return;
            var go = new GameObject("Shared Door Placement");
            DontDestroyOnLoad(go);
            go.AddComponent<SharedDoorSpawner>().placement = settings;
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

        private static IEnumerable<MRUKAnchor> Frames(MRUKRoom room) =>
            room.Anchors.Where(a => a != null && a.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME) && a.PlaneRect.HasValue);

        private static (MRUKAnchor a, MRUKAnchor b) FacingPair(MRUKRoom roomA, MRUKRoom roomB) =>
            (from a in Frames(roomA)
             from b in Frames(roomB)
             where Vector3.Dot(a.transform.forward, b.transform.forward) < -0.9f
             let d = Vector3.Distance(a.transform.position, b.transform.position)
             where d < 1f
             orderby d
             select (a, b)).FirstOrDefault();

        private static bool Is(MRUKRoom room, string uuid) =>
            Guid.TryParse(uuid, out var g) && room.Anchor.Uuid == g;

        private void Spawn()
        {
            if (placement == null || placement.DoorPrefab == null) return;
            var rooms = kit.Rooms;
            var roomA = rooms.FirstOrDefault(r => Is(r, placement.RoomUuidA));
            var roomB = rooms.FirstOrDefault(r => Is(r, placement.RoomUuidB));
            (MRUKAnchor a, MRUKAnchor b) pair = default;
            if (roomA != null && roomB != null) pair = FacingPair(roomA, roomB);
            else
            {
                // 다른 헤드셋이나 재스캔으로 방 UUID가 바뀐 경우: 서로 마주보는 문틀 쌍을 전체 방에서 탐색
                Debug.LogWarning("[SharedDoor] Saved room UUIDs not found; searching all rooms for a shared door frame.");
                foreach (var ra in rooms)
                    foreach (var rb in rooms)
                        if (ra != rb && pair.a == null) pair = FacingPair(ra, rb);
            }
            if (pair.a == null) { Debug.LogWarning("[SharedDoor] No shared DOOR_FRAME pair found. No door placed."); return; }
            if (pair.a.transform.Find(Marker) != null) return;

            var rect = pair.a.PlaneRect.Value;
            var centerA = pair.a.transform.TransformPoint(rect.center);
            var centerB = pair.b.transform.TransformPoint(pair.b.PlaneRect.Value.center);
            var door = SharedDoorBuilder.Build(Marker, pair.a.transform, centerA, pair.a.transform.forward, rect.size,
                centerB, placement.DoorPrefab, (p, parent) => Instantiate(p, parent, false),
                placement.ToOptions());
            // 문 아래쪽은 스캔 문틀 아래 끝(= 스캔 바닥 면)이라, 스캔 바닥이 실제보다 높으면 문이 뜸 → 실제 바닥으로
            var doorPos = door.transform.position;
            float realFloor = FloorCorrection.FloorY(pair.a.Room);
            if (pair.a.Room != null && pair.a.Room.FloorAnchor != null && Mathf.Abs(doorPos.y - realFloor) < 0.06f)
            {
                door.transform.position = new Vector3(doorPos.x, realFloor, doorPos.z);
                Debug.Log($"[SharedDoor] Door bottom moved {(realFloor - doorPos.y) * 100f:F1} cm to the real floor.");
            }
            PropOcclusion.Apply(door);
            Debug.Log($"[SharedDoor] Spawned at {door.transform.position}, size {rect.size}, frame anchors {pair.a.Anchor.Uuid} / {pair.b.Anchor.Uuid}.");
        }
    }
}
