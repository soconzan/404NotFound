using System.Collections;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 공간 설정에서 잡은 바닥 면(FLOOR)이 실제 바닥보다 높게 잡히는 경우를 보정합니다.
    // (2026-11-23 재스캔: 교실 바닥 면이 실제보다 약 2cm 높아 바닥에 놓은 열쇠가 떠 보였음)
    // 헤드셋이 깊이로 측정한 방 표면 메시(GLOBAL_MESH)에서 바닥 높이를 찾아, 바닥 면보다 낮으면
    // 파란 방 가이드(EffectMesh)의 바닥 메시·충돌체를 그만큼 내립니다. 의자 높이 맞춤도 이 값을 씁니다.
    public sealed class FloorCorrection : MonoBehaviour
    {
        public const float MaxLower = 0.05f;  // 이보다 크게 차이 나면 측정 오류로 보고 보정 안 함
        public const float MinLower = 0.005f; // 5mm 미만 차이는 무시

        private static readonly Dictionary<MRUKRoom, float> cache = new Dictionary<MRUKRoom, float>();
        private MRUK kit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            QrHeightShift = 0f;
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("Floor correction").AddComponent<FloorCorrection>();
        }

        private IEnumerator Start()
        {
            while (MRUK.Instance == null) yield return null;
            kit = MRUK.Instance;
            kit.RegisterSceneLoadedCallback(() => StartCoroutine(LowerFloorMeshes()));
        }

        // QR 교정으로 알아낸 스캔 데이터 전체의 높이 어긋남(m, + = 실제가 스캔보다 위). QrCalibration이 정함.
        // 바닥·책상 높이를 읽는 모든 코드(FloorY, TableTopOffset)에 더해져, QR을 잰 뒤에는 QR 기준 높이를 씀
        public static float QrHeightShift;

        // 실제 바닥 높이(월드 y) = 스캔 바닥 + 표면 메시 보정 + QR 높이 보정
        public static float FloorY(MRUKRoom room) => ScanFloorY(room) + QrHeightShift;

        // QR 보정 전 바닥 높이 (QR 교정 자체의 기준값용)
        public static float ScanFloorY(MRUKRoom room)
        {
            var floor = room != null ? room.FloorAnchor : null;
            if (floor == null) return 0f;
            return floor.transform.position.y + Offset(room);
        }

        // FLOOR 앵커 대비 실제 바닥 높이 차이 (0 또는 음수, m)
        public static float Offset(MRUKRoom room)
        {
            if (room == null) return 0f;
            if (cache.TryGetValue(room, out var cached)) return cached;
            float result = 0f;
            var floor = room.FloorAnchor;
            var global = room.GlobalMeshAnchor;
            if (floor != null && global != null)
            {
                var mesh = global.GlobalMesh;
                if (mesh != null)
                {
                    var t = global.transform;
                    float fy = floor.transform.position.y;
                    var heights = new List<float>();
                    foreach (var v in mesh.vertices) heights.Add(t.TransformPoint(v).y - fy);
                    result = Estimate(heights);
                }
            }
            cache[room] = result;
            Debug.Log($"[FloorCorrection] Room {room.name}: real floor {result * 100f:F1} cm from scanned FLOOR plane.");
            return result;
        }

        // 스캔 벽 면 대비 실제 벽 표면 위치 (벽 법선 방향, + = 교실 쪽, m). 표면 메시의 벽 점들로 찾음. 못 찾으면 0
        private static readonly Dictionary<MRUKAnchor, float> wallCache = new Dictionary<MRUKAnchor, float>();
        public static float WallOffset(MRUKAnchor wall)
        {
            if (wall == null || !wall.PlaneRect.HasValue) return 0f;
            if (wallCache.TryGetValue(wall, out var cached)) return cached;
            float result = 0f;
            var global = wall.Room != null ? wall.Room.GlobalMeshAnchor : null;
            var mesh = global != null ? global.GlobalMesh : null;
            if (mesh != null)
            {
                var rect = wall.PlaneRect.Value;
                var t = global.transform;
                var counts = new Dictionary<int, int>();
                var list = new List<float>();
                foreach (var v in mesh.vertices)
                {
                    var l = wall.transform.InverseTransformPoint(t.TransformPoint(v));
                    // 벽 가장자리(다른 벽·바닥과 만나는 곳) 20cm는 제외, 벽 앞뒤 8cm 안의 점만
                    if (l.x < rect.xMin + 0.2f || l.x > rect.xMax - 0.2f || l.y < rect.yMin + 0.2f || l.y > rect.yMax - 0.2f || Mathf.Abs(l.z) > 0.08f) continue;
                    int bin = Mathf.RoundToInt(l.z / 0.005f);
                    counts[bin] = counts.TryGetValue(bin, out var c) ? c + 1 : 1;
                    list.Add(l.z);
                }
                int best = 0, bestCount = 0;
                foreach (var kv in counts) if (kv.Value > bestCount) { best = kv.Key; bestCount = kv.Value; }
                if (bestCount >= 40)
                {
                    float center = best * 0.005f, sum = 0f; int n = 0;
                    foreach (var z in list) if (Mathf.Abs(z - center) <= 0.01f) { sum += z; n++; }
                    result = Mathf.Clamp(n > 0 ? sum / n : center, -0.04f, 0.04f);
                }
            }
            wallCache[wall] = result;
            Debug.Log($"[FloorCorrection] Wall {wall.name}: real wall surface {result * 100f:F1} cm from scanned plane (+ = into room).");
            return result;
        }

        // 스캔 책상(TABLE) 윗면 대비 실제 책상 윗면 높이 (+ = 실제가 더 높음, m). 표면 메시의 책상 위 점들로 찾음. 못 찾으면 0
        // 책상 위에 놓인 실제 물건(책 등)은 윗면보다 위에 모이므로, 아래쪽(-3cm~+2cm) 구간에서 가장 많이 모인 높이를 씀
        private static readonly Dictionary<MRUKAnchor, float> tableCache = new Dictionary<MRUKAnchor, float>();
        public static float TableTopOffset(MRUKAnchor table) => ScanTableTopOffset(table) + QrHeightShift; // 책상 앵커 로컬 +z = 위

        private static float ScanTableTopOffset(MRUKAnchor table)
        {
            if (table == null || !table.VolumeBounds.HasValue) return 0f;
            if (tableCache.TryGetValue(table, out var cached)) return cached;
            float result = 0f;
            var global = table.Room != null ? table.Room.GlobalMeshAnchor : null;
            var mesh = global != null ? global.GlobalMesh : null;
            if (mesh != null)
            {
                var box = table.VolumeBounds.Value;
                var t = global.transform;
                var counts = new Dictionary<int, int>();
                var list = new List<float>();
                foreach (var v in mesh.vertices)
                {
                    var l = table.transform.InverseTransformPoint(t.TransformPoint(v)); // 책상 로컬 +z가 위
                    float dz = l.z - box.max.z;
                    // 책상 가장자리 5cm는 제외 (옆면 점)
                    if (l.x < box.min.x + 0.05f || l.x > box.max.x - 0.05f || l.y < box.min.y + 0.05f || l.y > box.max.y - 0.05f || dz < -0.03f || dz > 0.02f) continue;
                    int bin = Mathf.RoundToInt(dz / 0.005f);
                    counts[bin] = counts.TryGetValue(bin, out var c) ? c + 1 : 1;
                    list.Add(dz);
                }
                int best = 0, bestCount = 0;
                foreach (var kv in counts) if (kv.Value > bestCount) { best = kv.Key; bestCount = kv.Value; }
                if (bestCount >= 30)
                {
                    float center = best * 0.005f, sum = 0f; int n = 0;
                    foreach (var z in list) if (Mathf.Abs(z - center) <= 0.01f) { sum += z; n++; }
                    result = Mathf.Clamp(n > 0 ? sum / n : center, -0.03f, 0.02f);
                }
            }
            tableCache[table] = result;
            Debug.Log($"[FloorCorrection] Table {table.name}: real desk top {result * 100f:F1} cm from scanned top.");
            return result;
        }

        // 바닥 면 기준 높이 목록에서 실제 바닥(바닥 면 아래쪽으로 가장 많이 모인 높이)을 찾음
        public static float Estimate(IEnumerable<float> heights)
        {
            const float bin = 0.005f;
            int lo = Mathf.RoundToInt(-MaxLower / bin) - 1, hi = 1; // -5.5cm ~ +0.5cm 구간만 (가구 밑면 등 위쪽은 제외)
            var counts = new int[hi - lo + 1];
            var list = new List<float>();
            foreach (var h in heights)
            {
                int i = Mathf.RoundToInt(h / bin);
                if (i < lo || i > hi) continue;
                counts[i - lo]++;
                list.Add(h);
            }
            int best = -1;
            for (int i = 0; i < counts.Length; i++) if (best < 0 || counts[i] > counts[best]) best = i;
            if (best < 0 || counts[best] < 50) return 0f; // 표면 메시가 없거나 바닥 점이 너무 적음
            // 가장 많이 모인 칸 주변(±1cm)의 평균
            float center = (best + lo) * bin, sum = 0f; int n = 0;
            foreach (var h in list) if (Mathf.Abs(h - center) <= 0.01f) { sum += h; n++; }
            float floor = n > 0 ? sum / n : center;
            return floor <= -MinLower && floor >= -MaxLower ? floor : 0f;
        }

        // EffectMesh가 바닥 메시를 만든 뒤(SpawnOnStart) 그 메시·충돌체를 실제 바닥으로 내림
        private IEnumerator LowerFloorMeshes()
        {
            var moved = new HashSet<Transform>();
            float until = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < until)
            {
                foreach (var room in kit.Rooms)
                {
                    var floor = room.FloorAnchor;
                    if (floor == null) continue;
                    float offset = Offset(room);
                    if (offset == 0f) continue;
                    foreach (Transform child in floor.transform)
                    {
                        if (moved.Contains(child) || !child.name.EndsWith("_EffectMesh")) continue;
                        child.position += Vector3.up * offset;
                        moved.Add(child);
                        Debug.Log($"[FloorCorrection] Lowered {child.name} by {-offset * 100f:F1} cm.");
                    }
                }
                yield return new WaitForSeconds(0.5f);
            }
        }
    }
}
