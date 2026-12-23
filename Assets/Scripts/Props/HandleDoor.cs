using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Grab;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace Classroom.Props
{
    // 손잡이를 돌려서 여는 문. (SharedDoorBuilder가 문을 만들 때 붙임 — 문짝 피벗 = 경첩 모서리)
    //   1) 실행 시 문짝 메시에서 레버 손잡이(문판 밖으로 튀어나온 가로로 긴 부품)를 잘라 내 따로 돌 수 있게 만듦
    //   2) 손잡이를 잡고 아래로 돌림 → 잠금(LockId)이 풀려 있으면 UnlatchAngle 이상에서 걸쇠가 풀림
    //      잠겨 있으면 LockedJiggle 만큼만 덜컥거림
    //   3) 걸쇠가 풀린 상태로 손을 당기면 문짝이 경첩을 축으로 따라 열림 (OpenTowardPositiveZ 쪽으로만, 0~OpenAngle도)
    //   4) 손을 놓으면 손잡이는 제자리로 돌아오고 문은 그 각도로 멈춤. 거의 닫힌 상태에서 놓으면 다시 걸림
    public sealed class HandleDoor : MonoBehaviour
    {
        public Transform Leaf;
        [Tooltip("이 이름의 잠금이 풀려야(DoorLockRegistry) 손잡이가 끝까지 돌아감. 비우면 항상 열림")]
        public string LockId = "ClassroomDoor";
        public float OpenAngle = 90f;
        [Tooltip("문을 붙인 오브젝트(holder)의 +Z(기준 방) 쪽으로 열림")]
        public bool OpenTowardPositiveZ = true;

        [Header("손잡이")]
        public float HandleMaxTurn = 45f;
        public float UnlatchAngle = 30f;
        public float LockedJiggle = 6f;
        public float HandleReturnSpeed = 240f;
        [Tooltip("이 각도보다 덜 열린 채로 놓으면 닫히며 다시 걸림")]
        public float CloseSnapAngle = 3f;

        sealed class Lever
        {
            public Transform T;
            public Vector3 Axis;     // 문짝 로컬
            public float DownSign = 1f;
        }

        private readonly List<Lever> levers = new List<Lever>();
        private Quaternion closed;
        private float openSign = 1f;
        private float openAmount;     // 0 ~ OpenAngle
        private float handleAngle;    // 0 ~ HandleMaxTurn
        private bool latchOpen;

        private DoorHandle active;
        private Lever activeLever;
        private Vector3 handleRef;
        private float handleStart;
        private Vector3 doorRef;
        private float doorStart;
        private bool doorTracking;
        private bool started;
        private float pendingOpen = -1f;
        private Coroutine slamming;

        public bool IsOpen => openAmount > CloseSnapAngle;
        public float OpenAmount => openAmount;

        private void Start()
        {
            if (Leaf == null) { enabled = false; return; }
            // 다가가면 자동으로 열리던 DoorOpener는 끔 (이 문은 손잡이로 염)
            if (TryGetComponent<Classroom.SpaceTools.DoorOpener>(out var opener)) opener.enabled = false;
            closed = Leaf.localRotation;
            openSign = MeasureOpenSign() * (OpenTowardPositiveZ ? 1f : -1f);
            SplitLevers();
            if (levers.Count == 0) Debug.LogWarning("[HandleDoor] No lever handles found on the leaf mesh; door cannot be opened by hand.", this);
            started = true;
            if (pendingOpen >= 0f) { SetOpen(pendingOpen); pendingOpen = -1f; }
        }

        // ---------- 게임 흐름에서 쓰는 열기/쾅 닫기 ----------
        // 문을 angle도 열린 상태로 둠 (걸쇠 풀림). Start 전에 불러도 Start 뒤에 적용됨
        public void SetOpen(float angle)
        {
            if (!started) { pendingOpen = angle; return; }
            if (slamming != null) { StopCoroutine(slamming); slamming = null; }
            openAmount = Mathf.Clamp(angle, 0f, OpenAngle);
            latchOpen = openAmount > 0f;
            ApplyPose();
        }

        // 문을 세게 닫고 다시 걸쇠를 검 (잠금 LockId가 풀리기 전엔 다시 못 엶)
        public void Slam(AudioClip clip, float volume, float gainDb = 12f, float duration = 0.35f)
        {
            if (!started || Leaf == null) return;
            if (slamming != null) StopCoroutine(slamming);
            slamming = StartCoroutine(SlamRoutine(clip, volume, gainDb, duration));
        }

        private System.Collections.IEnumerator SlamRoutine(AudioClip clip, float volume, float gainDb, float duration)
        {
            active = null; activeLever = null; doorTracking = false; // 잡고 있어도 놓게 함
            var from = openAmount;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                var k = t / duration;
                openAmount = from * (1f - k * k); // 점점 빨라지며 닫힘
                ApplyPose();
                yield return null;
            }
            openAmount = 0f; latchOpen = false;
            ApplyPose();
            if (clip != null)
            {
                var r = Leaf.GetComponentInChildren<Renderer>();
                var go = new GameObject("Door Slam Sound");
                go.transform.position = r != null ? r.bounds.center : Leaf.position;
                var src = Classroom.Props.SpatialAudio.Create(go, volume, 1.5f, 25f, gainDb);
                src.clip = clip; src.Play();
                Destroy(go, clip.length + 0.5f);
            }
            slamming = null;
        }

        // +각도로 돌릴 때 문짝이 holder +Z 쪽으로 가면 +1
        private float MeasureOpenSign()
        {
            var r = Leaf.GetComponentInChildren<Renderer>();
            if (r == null) return 1f;
            var z0 = transform.InverseTransformPoint(r.bounds.center).z;
            Leaf.localRotation = Quaternion.AngleAxis(30f, Vector3.up) * closed;
            var z1 = transform.InverseTransformPoint(r.bounds.center).z;
            Leaf.localRotation = closed;
            return z1 >= z0 ? 1f : -1f;
        }

        // ---------- 손잡이 잡기 ----------
        public void BeginGrab(DoorHandle h, Vector3 grabPoint)
        {
            active = h;
            activeLever = levers.Find(l => l.T == h.transform);
            handleStart = handleAngle;
            handleRef = LeverVector(activeLever, grabPoint);
            doorTracking = false;
            if (latchOpen || openAmount > 0f) StartDoorTracking(grabPoint);
        }

        public void UpdateGrab(DoorHandle h, Vector3 grabPoint)
        {
            if (h != active || activeLever == null) return;
            var axisW = Leaf.TransformDirection(activeLever.Axis).normalized;
            var v = LeverVector(activeLever, grabPoint);
            var delta = Vector3.SignedAngle(handleRef, v, axisW) * activeLever.DownSign;
            var max = DoorLockRegistry.IsUnlocked(LockId) ? HandleMaxTurn : LockedJiggle;
            handleAngle = Mathf.Clamp(handleStart + delta, 0f, max);
            if (!latchOpen && handleAngle >= UnlatchAngle && DoorLockRegistry.IsUnlocked(LockId)) latchOpen = true;

            if (latchOpen)
            {
                if (!doorTracking) StartDoorTracking(grabPoint);
                var cur = Horizontal(grabPoint - Leaf.position);
                if (cur.sqrMagnitude > 1e-6f && doorRef.sqrMagnitude > 1e-6f)
                {
                    var da = Vector3.SignedAngle(doorRef, cur, Vector3.up);
                    openAmount = Mathf.Clamp(doorStart + da * openSign, 0f, OpenAngle);
                }
            }
            ApplyPose();
        }

        public void EndGrab(DoorHandle h)
        {
            if (h != active) return;
            active = null;
            activeLever = null;
            doorTracking = false;
            if (openAmount < CloseSnapAngle) { openAmount = 0f; latchOpen = false; } // 닫힌 채로 놓으면 다시 걸림
            ApplyPose();
        }

        private void StartDoorTracking(Vector3 grabPoint)
        {
            doorTracking = true;
            doorRef = Horizontal(grabPoint - Leaf.position);
            doorStart = openAmount;
        }

        private Vector3 LeverVector(Lever l, Vector3 p)
        {
            if (l == null) return Vector3.zero;
            var axisW = Leaf.TransformDirection(l.Axis).normalized;
            return Vector3.ProjectOnPlane(p - l.T.position, axisW);
        }

        private static Vector3 Horizontal(Vector3 v) { v.y = 0f; return v; }

        private void Update()
        {
            if (active == null && handleAngle > 0f)
            {
                handleAngle = Mathf.MoveTowards(handleAngle, 0f, HandleReturnSpeed * Time.deltaTime);
                ApplyPose();
            }
        }

        private void ApplyPose()
        {
            Leaf.localRotation = Quaternion.AngleAxis(openAmount * openSign, Vector3.up) * closed;
            foreach (var l in levers)
                l.T.localRotation = Quaternion.AngleAxis(handleAngle * l.DownSign, l.Axis);
        }

        // ---------- 문짝 메시에서 레버 손잡이 분리 ----------
        private void SplitLevers()
        {
            var mf = Leaf.GetComponent<MeshFilter>();
            var mr = Leaf.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null) return;
            var src = mf.sharedMesh;
            if (!src.isReadable) { Debug.LogWarning("[HandleDoor] Leaf mesh is not readable; handles stay fixed.", this); return; }

            var verts = src.vertices;
            int Axis(Vector3 world)
            {
                int best = 0; float bv = -1f;
                for (int i = 0; i < 3; i++)
                {
                    var d = Mathf.Abs(Vector3.Dot(Leaf.TransformDirection(Unit(i)).normalized, world));
                    if (d > bv) { bv = d; best = i; }
                }
                return best;
            }
            int t = Axis(transform.forward), h = Axis(Vector3.up), w = 3 - t - h;
            if (t == h) return;

            // 같은 위치 정점을 하나로 묶어 '떨어진 부품' 단위로 나눔
            var b = src.bounds;
            var q = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 1e-5f;
            var key = new Dictionary<Vector3Int, int>();
            var rep = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(verts[i].x / q), Mathf.RoundToInt(verts[i].y / q), Mathf.RoundToInt(verts[i].z / q));
                if (!key.TryGetValue(k, out var id)) { id = key.Count; key[k] = id; }
                rep[i] = id;
            }
            var parent = new int[key.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            var subTris = new int[src.subMeshCount][];
            for (int s = 0; s < src.subMeshCount; s++)
            {
                subTris[s] = src.GetTriangles(s);
                var tr = subTris[s];
                for (int i = 0; i < tr.Length; i += 3)
                {
                    int a = Find(rep[tr[i]]);
                    parent[Find(rep[tr[i + 1]])] = a;
                    parent[Find(rep[tr[i + 2]])] = a;
                }
            }

            float hMin = b.min[h], hMax = b.max[h];

            // 부품별 범위
            var comps = new Dictionary<int, Bounds>();
            for (int i = 0; i < verts.Length; i++)
            {
                var c = Find(rep[i]);
                if (comps.TryGetValue(c, out var cb)) { cb.Encapsulate(verts[i]); comps[c] = cb; }
                else comps[c] = new Bounds(verts[i], Vector3.zero);
            }
            // 문판 = 폭×높이가 가장 큰 부품. 그 두께 범위 밖으로 튀어나온 부품이 손잡이·경첩 등
            float s0 = 0f, s1 = 0f, bestArea = -1f;
            foreach (var cb in comps.Values)
            {
                var area = cb.size[w] * cb.size[h];
                if (area > bestArea) { bestArea = area; s0 = cb.min[t]; s1 = cb.max[t]; }
            }
            var eps = (s1 - s0) * 0.05f;
            var leverComps = new List<int>();
            foreach (var kv in comps)
            {
                var cb = kv.Value;
                bool outside = cb.min[t] >= s1 - eps || cb.max[t] <= s0 + eps;      // 문판 밖으로 튀어나옴
                bool horizontal = cb.size[w] > 1.5f * cb.size[h];                    // 가로로 긴 모양
                var hc = (cb.center[h] - hMin) / Mathf.Max(hMax - hMin, 1e-6f);
                if (outside && horizontal && hc > 0.3f && hc < 0.7f) leverComps.Add(kv.Key);
            }
            if (leverComps.Count == 0) return;

            var isLever = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++) isLever[i] = leverComps.IndexOf(Find(rep[i])) + 1; // 0 = 문짝

            // 문짝 메시: 손잡이 삼각형 제거
            var leafMesh = Instantiate(src);
            leafMesh.name = src.name + " (no handles)";
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var keep = new List<int>();
                var tr = subTris[s];
                for (int i = 0; i < tr.Length; i += 3)
                    if (isLever[tr[i]] == 0) { keep.Add(tr[i]); keep.Add(tr[i + 1]); keep.Add(tr[i + 2]); }
                leafMesh.SetTriangles(keep, s);
            }
            mf.sharedMesh = leafMesh;
            if (Leaf.TryGetComponent<MeshCollider>(out var mc)) mc.sharedMesh = leafMesh;

            var normals = src.normals; var uv = src.uv; var tangents = src.tangents;
            for (int li = 0; li < leverComps.Count; li++)
            {
                var cb = comps[leverComps[li]];
                // 회전축 위치: 경첩(문짝 원점)에서 먼 쪽 끝 (손잡이 뿌리, 장식판 쪽)
                var farEnd = Mathf.Abs(cb.max[w]) > Mathf.Abs(cb.min[w]) ? cb.max[w] : cb.min[w];
                var len = cb.size[w];
                Vector3 sum = Vector3.zero; int cnt = 0;
                for (int i = 0; i < verts.Length; i++)
                    if (isLever[i] == li + 1 && Mathf.Abs(verts[i][w] - farEnd) < len * 0.15f) { sum += verts[i]; cnt++; }
                var pivot = cnt > 0 ? sum / cnt : cb.center;
                pivot[t] = cb.center[t];

                var map = new Dictionary<int, int>();
                var lv = new List<Vector3>(); var ln = new List<Vector3>(); var luv = new List<Vector2>(); var lt = new List<Vector4>();
                var lm = new Mesh { name = "DoorLever" };
                var lists = new List<int>[src.subMeshCount];
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    lists[s] = new List<int>();
                    var tr = subTris[s];
                    for (int i = 0; i < tr.Length; i += 3)
                    {
                        if (isLever[tr[i]] != li + 1) continue;
                        for (int k = 0; k < 3; k++)
                        {
                            var vi = tr[i + k];
                            if (!map.TryGetValue(vi, out var ni))
                            {
                                ni = lv.Count; map[vi] = ni;
                                lv.Add(verts[vi] - pivot);
                                if (normals.Length > 0) ln.Add(normals[vi]);
                                if (uv.Length > 0) luv.Add(uv[vi]);
                                if (tangents.Length > 0) lt.Add(tangents[vi]);
                            }
                            lists[s].Add(ni);
                        }
                    }
                }
                lm.SetVertices(lv);
                if (ln.Count == lv.Count) lm.SetNormals(ln);
                if (luv.Count == lv.Count) lm.SetUVs(0, luv);
                if (lt.Count == lv.Count) lm.SetTangents(lt);
                lm.subMeshCount = src.subMeshCount;
                for (int s = 0; s < src.subMeshCount; s++) lm.SetTriangles(lists[s], s);
                lm.RecalculateBounds();

                var go = new GameObject("Handle " + (li + 1));
                go.transform.SetParent(Leaf, false);
                go.transform.localPosition = pivot;
                go.layer = Leaf.gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh = lm;
                go.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;

                var lever = new Lever { T = go.transform, Axis = Unit(t) };
                // 손잡이 끝(축에서 먼 쪽)이 아래로 내려가는 회전 방향 찾기
                var tipLocal = Vector3.zero; tipLocal[w] = (farEnd == cb.max[w] ? cb.min[w] : cb.max[w]) - pivot[w];
                var y0 = go.transform.TransformPoint(tipLocal).y;
                go.transform.localRotation = Quaternion.AngleAxis(10f, lever.Axis);
                var y1 = go.transform.TransformPoint(tipLocal).y;
                go.transform.localRotation = Quaternion.identity;
                lever.DownSign = y1 < y0 ? 1f : -1f;
                levers.Add(lever);

                // 손으로 잡기: 키네마틱 Rigidbody + 박스 충돌체 + Interaction SDK (실제 움직임은 HandleDoor가 처리)
                var box = go.AddComponent<BoxCollider>();
                var lossy = go.transform.lossyScale;
                var margin = new Vector3(0.015f / Mathf.Max(lossy.x, 1e-4f), 0.015f / Mathf.Max(lossy.y, 1e-4f), 0.015f / Mathf.Max(lossy.z, 1e-4f));
                box.center = lm.bounds.center;
                box.size = lm.bounds.size + margin * 2f;
                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
                var handle = go.AddComponent<DoorHandle>();
                handle.Door = this;
                var g = go.AddComponent<Grabbable>();
                g.InjectOptionalRigidbody(rb);
                g.InjectOptionalOneGrabTransformer(handle);
                g.InjectOptionalTwoGrabTransformer(handle);
                g.InjectOptionalThrowWhenUnselected(false);
                var hg = go.AddComponent<HandGrabInteractable>();
                hg.InjectRigidbody(rb);
                hg.InjectOptionalPointableElement(g);
                hg.InjectSupportedGrabTypes(GrabTypeFlags.All);
            }
            Debug.Log($"[HandleDoor] Split {levers.Count} lever handle(s) from the door leaf.", this);
        }

        static Vector3 Unit(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
    }
}
