using System;
using System.Linq;
using UnityEngine;
namespace Classroom.SpaceTools
{
    // 에디터(Classroom 프리팹 미리보기)와 런타임(실제 기기)에서 같은 방식으로 문을 만듭니다.
    // holder 로컬 좌표: +z = 기준 방(A) 쪽, +x = A 방 안에서 문을 바라볼 때 왼쪽.
    public static class SharedDoorBuilder
    {
        public const string LeafName = "01_low"; // DoorV6 문짝 (피벗이 힌지 모서리)
        public const string KeypadName = "Door Keypad";

        public sealed class Options
        {
            public float OpenAngle = 90f;
            public float OpenSpeed = 120f;
            public float TriggerDepth = 1.2f;
            public float LeafThickness = 0.06f;      // 문판 두께
            public float LeafTotalDepth = 0.30f;     // 손잡이 포함 두께
            public bool HingeOnLeftFromA = true;     // A 방 안에서 볼 때 경첩 왼쪽
            public bool OpenTowardA = true;          // A 방 쪽으로 열림
            public float OffsetTowardA = 0.05f;      // 문 전체를 A 방 쪽으로 이동
            public float ExtraWidthHingeSide = 0.08f; // 경첩 쪽으로만 폭 확장 (손잡이 쪽 모서리 고정)
            public float FixedHeight;                // 0보다 크면 스캔한 문틀 높이 대신 이 높이(m) 사용. 아래(바닥) 모서리는 고정
            public float ShiftRightFromA;            // A 방 안에서 문을 볼 때 오른쪽으로 이동(m). 음수면 왼쪽
            public bool HandleOperated;              // 손잡이를 돌려서 여는 문 (HandleDoor). false면 다가가면 자동으로 열림
            public string LockId = "";               // HandleOperated일 때 이 잠금이 풀려야 열림
            public Action<Mesh> PersistMesh;         // 에디터: 생성한 메시를 에셋으로 저장
            public GameObject KeypadPrefab;          // 있으면 문짝(A 방 쪽 면)에 도어락처럼 붙임
            public float KeypadGapAboveHandle = 0.05f; // 손잡이 윗면 ~ 키패드 아랫면 (m)
            public Quaternion KeypadRotation = Quaternion.identity;
            public Vector3 KeypadScale = Vector3.one;
        }

        // frameA: 기준 문틀 중심/법선(A 방 안쪽)/크기(폭,높이), frameB: 반대쪽 방 문틀 중심
        public static GameObject Build(string name, Transform parent, Vector3 centerA, Vector3 normalA, Vector2 sizeA,
            Vector3 centerB, GameObject doorPrefab, Func<GameObject, Transform, GameObject> instantiate, Options o = null)
        {
            o ??= new Options();
            var width = sizeA.x + o.ExtraWidthHingeSide;
            var floorY = centerA.y - sizeA.y * 0.5f; // 스캔한 문틀 아래 모서리 (바닥)
            var height = o.FixedHeight > 0f ? o.FixedHeight : sizeA.y;
            var mid = (centerA + centerB) * 0.5f; // 벽 두께의 가운데
            var normal = Vector3.ProjectOnPlane(normalA, Vector3.up).normalized;

            // holder(위치/회전) -> Fit(크기 맞춤) -> DoorV6
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // 측정 중엔 월드 = holder 로컬
            var fit = new GameObject("Fit").transform;
            fit.SetParent(holder.transform, false);
            var model = instantiate(doorPrefab, fit);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) throw new InvalidOperationException("Door prefab has no renderers.");
            Bounds B() { var b = renderers[0].bounds; foreach (var r in renderers) b.Encapsulate(r.bounds); return b; }
            var leaf = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == LeafName);
            var leafRenderer = leaf != null ? leaf.GetComponent<Renderer>() : null;

            // 1) 얇은 축을 z(벽 법선)로
            var b0 = B();
            var yaw = b0.size.x < b0.size.z ? 90f : 0f;
            model.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            // 2) 경첩(문짝 피벗)이 +x(A에서 볼 때 왼쪽)에 오도록, 아니면 180도 회전
            if (leafRenderer != null)
            {
                var offset = leaf.position.x - leafRenderer.bounds.center.x;
                if (Mathf.Abs(offset) < leafRenderer.bounds.size.x * 0.3f)
                    Debug.LogWarning("[SharedDoor] Leaf pivot is not near an edge; hinge side may be wrong.");
                var wantPositive = o.HingeOnLeftFromA;
                if ((offset > 0) != wantPositive) model.transform.localRotation = Quaternion.Euler(0, yaw + 180f, 0);
            }
            // 3) 폭/높이 맞춤
            b0 = B();
            var sx = width / b0.size.x;
            fit.localScale = new Vector3(sx, height / b0.size.y, sx);
            // 4) 문짝 두께 맞춤 (문판 4cm, 손잡이 포함 20cm)
            if (leaf != null) RemapLeafThickness(leaf, Vector3.forward, o);
            var b1 = B();
            fit.localPosition -= new Vector3(b1.center.x, b1.min.y, b1.center.z);

            var zone = holder.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.center = new Vector3(0, height * 0.5f, 0);
            zone.size = new Vector3(width + 0.4f, height, o.TriggerDepth * 2f);

            var opener = holder.AddComponent<DoorOpener>();
            opener.Leaf = leaf;
            opener.Zone = zone;
            opener.OpenAngle = o.OpenAngle;
            opener.Speed = o.OpenSpeed;
            opener.OpenTowardPositiveZ = o.OpenTowardA;
            opener.OpenOnApproach = !o.HandleOperated;
            if (o.HandleOperated && leaf != null)
            {
                // 손잡이로 여는 문: HandleDoor가 실행 시 DoorOpener를 끄고 문짝·손잡이를 직접 움직임
                var handleDoor = holder.AddComponent<Classroom.Props.HandleDoor>();
                handleDoor.Leaf = leaf;
                handleDoor.OpenAngle = o.OpenAngle;
                handleDoor.OpenTowardPositiveZ = o.OpenTowardA;
                handleDoor.LockId = o.LockId;
            }
            if (leaf == null) Debug.LogWarning("[SharedDoor] Door leaf '" + LeafName + "' not found; door will not swing.");

            if (o.KeypadPrefab != null && leaf != null) AttachKeypad(holder.transform, leaf, leafRenderer, instantiate, o);

            // 경첩 쪽(+x 또는 -x)으로 확장분의 절반만큼 이동 → 손잡이 쪽 모서리는 원래 문틀 위치에 고정
            var rotation = Quaternion.LookRotation(normal, Vector3.up);
            var hingeDir = rotation * (o.HingeOnLeftFromA ? Vector3.right : Vector3.left);
            var rightFromA = rotation * Vector3.left; // A 방 안에서 문을 바라볼 때 오른쪽 (rotation의 +z가 A 방 쪽)
            var position = new Vector3(mid.x, floorY, mid.z) + normal * o.OffsetTowardA + hingeDir * (o.ExtraWidthHingeSide * 0.5f)
                + rightFromA * o.ShiftRightFromA;
            holder.transform.SetPositionAndRotation(position, rotation);
            return holder;
        }

        // 키패드를 A 방 쪽 손잡이 바로 위(손잡이 뿌리 = 장식판 위)에 붙이고 문짝의 자식으로 (문을 열면 같이 돌아감)
        // 손잡이 위치는 문짝 메시에서 찾음: 문판 면보다 튀어나온 정점 중 문 높이 30~70% 구간, 경첩에서 먼 쪽
        // 호출 시점엔 holder가 원점·무회전이라 월드 좌표 = holder 로컬
        static void AttachKeypad(Transform holder, Transform leaf, Renderer leafRenderer, Func<GameObject, Transform, GameObject> instantiate, Options o)
        {
            var filter = leaf.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable || leafRenderer == null)
            { Debug.LogWarning("[SharedDoor] Leaf mesh not readable; keypad not placed."); return; }
            var lb = leafRenderer.bounds;
            float face = lb.center.z + o.LeafThickness * 0.5f; // 손잡이가 앞뒤 대칭이라 bounds 가운데 = 문판 가운데
            float hingeX = leaf.position.x;
            float far = 0f, top = float.NegativeInfinity;
            var handle = new System.Collections.Generic.List<Vector3>();
            foreach (var v in filter.sharedMesh.vertices)
            {
                var p = leaf.TransformPoint(v);
                float r = (p.y - lb.min.y) / Mathf.Max(lb.size.y, 1e-4f);
                if (p.z < face + 0.003f || r < 0.3f || r > 0.7f) continue;          // A 방 쪽으로 튀어나온 손잡이 높이대
                if (Mathf.Abs(p.x - hingeX) < lb.size.x * 0.5f) continue;           // 경첩 쪽 절반 제외
                handle.Add(p);
                far = Mathf.Max(far, Mathf.Abs(p.x - hingeX));
                top = Mathf.Max(top, p.y);
            }
            if (handle.Count == 0) { Debug.LogWarning("[SharedDoor] Door handle not found on the leaf mesh; keypad not placed."); return; }
            // 손잡이 뿌리(장식판): 경첩에서 가장 먼 끝 3cm 안의 정점 평균 (HandleDoor의 회전축과 같은 곳)
            float rootX = 0f; int n = 0;
            foreach (var p in handle) if (far - Mathf.Abs(p.x - hingeX) < 0.03f) { rootX += p.x; n++; }
            rootX /= Mathf.Max(n, 1);

            var keypad = instantiate(o.KeypadPrefab, holder);
            keypad.name = KeypadName;
            keypad.transform.localPosition = Vector3.zero;
            keypad.transform.localRotation = o.KeypadRotation;
            keypad.transform.localScale = o.KeypadScale;
            var kb = new Bounds(); bool any = false;
            foreach (var r in keypad.GetComponentsInChildren<Renderer>(true))
                if (!any) { kb = r.bounds; any = true; } else kb.Encapsulate(r.bounds);
            if (any) keypad.transform.position += new Vector3(rootX - kb.center.x, top + o.KeypadGapAboveHandle - kb.min.y, 0f);
            float back = float.PositiveInfinity;
            foreach (var r in keypad.GetComponentsInChildren<Renderer>(true))
            {
                var b = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    back = Mathf.Min(back, r.transform.TransformPoint(c).z);
                }
            }
            if (!float.IsInfinity(back)) keypad.transform.position += Vector3.forward * (face + 0.002f - back);
            keypad.transform.SetParent(leaf, true);
            Debug.Log($"[SharedDoor] Keypad placed {o.KeypadGapAboveHandle * 100f:F0} cm above the door handle (handle top {top:F2} m from door bottom).");
        }

        // 문짝 메시를 두께 방향으로 구간별 재매핑: 문판은 LeafThickness, 손잡이 끝은 양쪽 (LeafTotalDepth/2)
        static void RemapLeafThickness(Transform leaf, Vector3 worldThicknessAxis, Options o)
        {
            var filter = leaf.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) { Debug.LogWarning("[SharedDoor] Leaf mesh not readable; thickness unchanged."); return; }
            var src = filter.sharedMesh;
            // 메시 로컬 축 중 두께(월드 z)와 높이(월드 y)에 해당하는 축 찾기
            int Axis(Vector3 world) => Enumerable.Range(0, 3).OrderByDescending(i => Mathf.Abs(Vector3.Dot(leaf.TransformDirection(Unit(i)), world))).First();
            int t = Axis(worldThicknessAxis), h = Axis(Vector3.up);
            var k = leaf.TransformVector(Unit(t)).magnitude; // 메시 1단위 = 월드 k 미터
            var verts = src.vertices;
            float hMin = verts.Min(v => v[h]), hMax = verts.Max(v => v[h]);
            // 손잡이 높이대(40~60%)를 제외한 정점으로 문판 두께 범위 측정
            var slab = verts.Where(v => { var r = (v[h] - hMin) / (hMax - hMin); return r < 0.4f || r > 0.6f; }).Select(v => v[t]).ToArray();
            float s0 = slab.Min(), s1 = slab.Max(), e0 = verts.Min(v => v[t]), e1 = verts.Max(v => v[t]);
            float c = (s0 + s1) * 0.5f, hs = (s1 - s0) * 0.5f;
            float targetHalf = o.LeafThickness * 0.5f / k, targetEdge = o.LeafTotalDepth * 0.5f / k;
            float Map(float x)
            {
                var d = x - c;
                if (Mathf.Abs(d) <= hs) return c + d / hs * targetHalf;
                var edge = d > 0 ? e1 - c : c - e0;
                var outside = (Mathf.Abs(d) - hs) / Mathf.Max(edge - hs, 1e-6f);
                return c + Mathf.Sign(d) * (targetHalf + outside * (targetEdge - targetHalf));
            }
            for (int i = 0; i < verts.Length; i++) { var v = verts[i]; v[t] = Map(v[t]); verts[i] = v; }
            var mesh = UnityEngine.Object.Instantiate(src);
            mesh.name = src.name + " (4cm leaf)";
            mesh.vertices = verts;
            mesh.RecalculateBounds();
            o.PersistMesh?.Invoke(mesh);
            filter.sharedMesh = mesh;
            var collider = leaf.GetComponent<MeshCollider>();
            if (collider != null) collider.sharedMesh = mesh;
            Debug.Log($"[SharedDoor] Leaf thickness {(s1 - s0) * k * 100f:F1}cm -> {o.LeafThickness * 100f:F1}cm, with handles {(e1 - e0) * k * 100f:F1}cm -> {o.LeafTotalDepth * 100f:F1}cm.");
        }

        static Vector3 Unit(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
    }
}
