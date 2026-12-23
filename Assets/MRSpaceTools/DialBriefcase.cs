using System;
using System.Collections;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 실행 시 책상 위 빈 곳에 다이얼 잠금 서류가방을 놓습니다 (설정: DialBriefcaseSettings).
    public sealed class DialBriefcaseSpawner : MonoBehaviour
    {
        public const string Marker = "Prop - DialBriefcase"; // "Prop - " 이름이라 QR 교정 대상에 포함
        private const float EdgeMargin = 0.06f;  // 책상 앞 모서리에서 띄우는 거리(m)
        private const float Clearance = 0.03f;   // 다른 물건과 띄우는 거리(m)
        private MRUK kit;
        private DialBriefcaseSettings settings;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("Dial briefcase placement").AddComponent<DialBriefcaseSpawner>();
        }

        private IEnumerator Start()
        {
            settings = Resources.Load<DialBriefcaseSettings>("MRSpaceTools/DialBriefcaseSettings");
            if (settings == null || !settings.Enabled) yield break;
            while (MRUK.Instance == null) yield return null;
            kit = MRUK.Instance;
            kit.RegisterSceneLoadedCallback(() => StartCoroutine(Spawn()));
        }

        private IEnumerator Spawn()
        {
            yield return new WaitForSeconds(1.5f); // 노트북·모니터·키보드가 놓이고 책상 맞춤이 끝난 뒤
            if (!Guid.TryParse(settings.TableAnchorUuid, out var uuid)) yield break;
            MRUKAnchor table = null;
            foreach (var room in kit.Rooms)
                foreach (var a in room.Anchors)
                    if (a != null && a.Anchor.Uuid == uuid) table = a;
            if (table == null || !table.VolumeBounds.HasValue) { Debug.LogWarning("[DialBriefcase] Table anchor not found; briefcase not placed."); yield break; }
            if (table.transform.Find(Marker) != null) yield break;

            GameObject briefcase;
            try { briefcase = DialBriefcase.Build(settings); }
            catch (Exception e) { Debug.LogError("[DialBriefcase] Build failed: " + e); yield break; }
            briefcase.name = Marker;
            var size = briefcase.GetComponent<DialBriefcase>().Size; // x 가로, z 앞뒤
            Place(briefcase.transform, table, size);
            briefcase.transform.SetParent(table.transform, true);
            AnchoredClassroomProps.SnapToDesk(briefcase.transform, table.Room);
            PropOcclusion.Apply(briefcase, AnchoredClassroomProps.DeskDepthBias);
            Debug.Log($"[DialBriefcase] Placed on desk at {briefcase.transform.position}.");
            if (!string.IsNullOrEmpty(settings.InsideObjectName))
            {
                Transform item = null;
                foreach (var key in FindObjectsByType<Classroom.Props.DrawerKey>(FindObjectsSortMode.None))
                    if (key.name.Contains(settings.InsideObjectName)) { item = key.transform; break; }
                if (item == null) { var go = GameObject.Find(settings.InsideObjectName); if (go != null) item = go.transform; }
                if (item != null) briefcase.GetComponent<DialBriefcase>().PutInside(item);
                else Debug.LogWarning($"[DialBriefcase] '{settings.InsideObjectName}' not found; nothing put inside.");
            }
        }

        // 책상 앞(의자 쪽) 모서리를 따라 다른 물건과 겹치지 않는 곳 중 의자에 가장 가까운 곳. 손잡이가 의자 쪽
        private static void Place(Transform briefcase, MRUKAnchor table, Vector3 size)
        {
            var t = table.transform;
            var box = table.VolumeBounds.Value;   // 책상 로컬: x·y 바닥면, +z 위
            int longAxis = box.size.x >= box.size.y ? 0 : 1, shortAxis = 1 - longAxis;
            float topZ = box.max.z + FloorCorrection.TableTopOffset(table);

            Transform chair = null;
            foreach (var tr in t.root.GetComponentsInChildren<Transform>(false))
                if (tr.name == "Chair3") { chair = tr; break; }
            var chairLocal = chair != null ? t.InverseTransformPoint(chair.position) : box.center;
            float frontSign = Mathf.Sign(chairLocal[shortAxis] - box.center[shortAxis]);
            if (frontSign == 0f) frontSign = 1f;
            float shortPos = box.center[shortAxis] + frontSign * (box.size[shortAxis] * 0.5f - EdgeMargin - size.z * 0.5f);

            // 책상 위 물건들의 범위 (책상 로컬 2D)
            float topWorld = t.TransformPoint(new Vector3(box.center.x, box.center.y, topZ)).y;
            var obstacles = new List<Rect>();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.transform.IsChildOf(briefcase)) continue;
                var b = r.bounds;
                if (b.size.magnitude > 2.5f || b.max.y < topWorld + 0.005f || b.min.y > topWorld + 0.5f) continue;
                if (IsEffectMesh(r.transform)) continue;
                Vector2 mn = new Vector2(float.MaxValue, float.MaxValue), mx = new Vector2(float.MinValue, float.MinValue);
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var l = t.InverseTransformPoint(c);
                    var p = new Vector2(l[longAxis], l[shortAxis]);
                    mn = Vector2.Min(mn, p); mx = Vector2.Max(mx, p);
                }
                var rect = Rect.MinMaxRect(mn.x, mn.y, mx.x, mx.y);
                var deskRect = Rect.MinMaxRect(box.min[longAxis], box.min[shortAxis], box.max[longAxis], box.max[shortAxis]);
                if (rect.Overlaps(deskRect)) obstacles.Add(rect);
            }

            float half = size.x * 0.5f + Clearance, halfShort = size.z * 0.5f + Clearance;
            float lo = box.min[longAxis] + size.x * 0.5f + 0.03f, hi = box.max[longAxis] - size.x * 0.5f - 0.03f;
            float best = float.NaN, bestDist = float.MaxValue;
            for (float x = lo; x <= hi; x += 0.02f)
            {
                var me = Rect.MinMaxRect(x - half, shortPos - halfShort, x + half, shortPos + halfShort);
                bool free = true;
                foreach (var o in obstacles) if (o.Overlaps(me)) { free = false; break; }
                if (!free) continue;
                float d = Mathf.Abs(x - chairLocal[longAxis]);
                if (d < bestDist) { bestDist = d; best = x; }
            }
            if (float.IsNaN(best))
            {
                best = Mathf.Clamp(chairLocal[longAxis], lo, hi);
                Debug.LogWarning("[DialBriefcase] No free spot on the desk; placed near the chair anyway.");
            }
            var local = Vector3.zero;
            local[longAxis] = best; local[shortAxis] = shortPos; local.z = topZ;
            var front = Vector3.zero; front[shortAxis] = frontSign;
            var frontWorld = Vector3.ProjectOnPlane(t.TransformDirection(front), Vector3.up).normalized;
            briefcase.SetPositionAndRotation(t.TransformPoint(local), Quaternion.LookRotation(frontWorld, Vector3.up));
        }

        private static bool IsEffectMesh(Transform tr)
        {
            for (; tr != null; tr = tr.parent)
                if (tr.name.Contains("EffectMesh") || tr.name.Contains("GLOBAL_MESH")) return true;
            return false;
        }
    }

    // 다이얼 잠금 서류가방: 양쪽 잠금에 숫자 바퀴 3개씩. 손가락으로 바퀴를 위아래로 굴려 번호를 맞추면
    // 잠금이 풀리고 뚜껑이 살짝 열림 → 뚜껑 앞 모서리를 손가락으로 들어 올려 엶 → 안에 단서 종이.
    // 루트: 원점 = 가방 밑면 가운데, +z = 손잡이(앞), +y = 위.
    public sealed class DialBriefcase : MonoBehaviour
    {
        private const float SeamFraction = 0.645f;   // Suitcase 모델: 몸통 두께 중 바닥쪽 몸통이 차지하는 비율 (뚜껑 이음매 위치)
        private float StepAngle = 36f;   // 한 칸 각도 = 360 / 칸 수
        private int faces = 10;          // 바퀴 칸 수 (숫자 10, 글자 모드는 설정값)
        private const float MaxLid = 105f;

        public Vector3 Size { get; private set; }

        private sealed class Wheel
        {
            public Transform T;
            public float Phi;          // 0에서부터 돌아간 각도 (-36 = 숫자 +1)
            public int Target;         // 맞춰야 할 숫자
            public int TouchTip = -1;
            public Vector3 LastRadial;
            public float LastTouch = -10f;
            public int Faces = 10;
            public int Digit => ((Mathf.RoundToInt(-Phi / (360f / Faces)) % Faces) + Faces) % Faces;
            public int LastStep;       // 마지막으로 소리 낸 칸
            public float Raw;          // 손가락으로 돌린 실제 각도 (표시 각도는 칸에 걸리도록 Phi로 변환)
            public readonly List<MeshRenderer> Letters = new List<MeshRenderer>();
        }

        private readonly List<Wheel> wheels = new List<Wheel>();
        private float zeroAngle, wheelRadius, wheelHalfWidth;
        private float dialGain = 0.6f, detentGive = 0.25f;
        private Transform body, lidPivot;
        private Vector3 hingeModel, axisModel, edgeModel;
        private float openSign = 1f, lidAngle, lidTarget;
        private bool unlocked, clueShown;
        private int lidTip = -1;
        private GameObject clueHolder;
        private readonly List<Hand> hands = new List<Hand>();
        private readonly List<Vector3> tips = new List<Vector3>();
        private float nextHandRefresh;
        private AudioSource clickAudio;
        private AudioClip[] clickClips;
        private AudioClip unlockClip;
        private float unlockVolume = 1f;

        // ---------- 만들기 ----------
        public static GameObject Build(DialBriefcaseSettings s)
        {
            if (s.SuitcaseModel == null || s.PadlockModel == null) throw new InvalidOperationException("Suitcase or padlock model is not set in DialBriefcaseSettings.");
            var root = new GameObject("Dial briefcase");
            var me = root.AddComponent<DialBriefcase>();
            me.zeroAngle = s.DialZeroAngle;
            me.unlockClip = s.UnlockSound;
            me.unlockVolume = s.UnlockVolume;
            me.clickClips = s.DialClickSounds;
            if ((s.DialClickSounds != null && s.DialClickSounds.Length > 0) || s.UnlockSound != null)
                me.clickAudio = Classroom.Props.SpatialAudio.Create(root, s.DialClickVolume, 0.3f, 5f, 0f);

            // 모델에서 가방 메시와 그 위치(모델 루트 기준) 꺼내기
            var model = Instantiate(s.SuitcaseModel);
            var mf = model.GetComponentInChildren<MeshFilter>();
            var mr = mf != null ? mf.GetComponent<MeshRenderer>() : null;
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) { Destroy(model); Destroy(root); throw new InvalidOperationException("Suitcase mesh missing or not readable (turn on Read/Write)."); }
            var src = mf.sharedMesh;
            var m = model.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var meshPos = m.GetColumn(3); var meshRot = m.rotation; var meshScale = m.lossyScale;
            var srcMats = mr != null ? mr.sharedMaterials : new Material[0];
            Destroy(model);

            var verts = src.vertices;
            var p = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) p[i] = m.MultiplyPoint3x4(verts[i]);
            var all = new Bounds(p[0], Vector3.zero); foreach (var v in p) all.Encapsulate(v);

            // 떨어진 부품 단위로 묶기 → 가장 큰 부품 = 몸통 껍데기
            var comp = Components(src, verts);
            var compBounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < p.Length; i++)
                if (compBounds.TryGetValue(comp[i], out var cb)) { cb.Encapsulate(p[i]); compBounds[comp[i]] = cb; }
                else compBounds[comp[i]] = new Bounds(p[i], Vector3.zero);
            Bounds shell = default; float bestVol = -1f;
            foreach (var cb in compBounds.Values) { var vol = cb.size.x * cb.size.y * cb.size.z; if (vol > bestVol) { bestVol = vol; shell = cb; } }

            // 축: t = 두께(가장 짧음), w = 가로(가장 긺), h = 세로
            int t = 0, w = 0;
            for (int i = 1; i < 3; i++) { if (shell.size[i] < shell.size[t]) t = i; if (shell.size[i] > shell.size[w]) w = i; }
            int h = 3 - t - w;
            // 앞(손잡이 쪽): 몸통 밖으로 더 많이 튀어나온 쪽
            float sH = (all.max[h] - shell.max[h]) >= (shell.min[h] - all.min[h]) ? 1f : -1f;
            float front = sH > 0 ? shell.max[h] : shell.min[h], back = sH > 0 ? shell.min[h] : shell.max[h];
            // 손잡이 가운데의 두께 위치 → 그쪽이 바닥쪽 몸통
            float handleT = 0f; int hn = 0;
            for (int i = 0; i < p.Length; i++) if (sH * (p[i][h] - front) > shell.size[h] * 0.03f) { handleT += p[i][t]; hn++; }
            handleT = hn > 0 ? handleT / hn : shell.center[t];
            float sT = Mathf.Abs(handleT - shell.min[t]) <= Mathf.Abs(handleT - shell.max[t]) ? 1f : -1f; // 바닥 → 뚜껑 방향
            float baseEnd = sT > 0 ? shell.min[t] : shell.max[t];
            float seam = baseEnd + sT * SeamFraction * shell.size[t];

            Vector3 E(int axis) { var v = Vector3.zero; v[axis] = 1f; return v; }
            var upM = E(t) * sT; var frontM = E(h) * sH;
            float k = s.Width / shell.size[w]; // 모델 단위 → m
            me.Size = new Vector3(s.Width, shell.size[t] * k, shell.size[h] * k);

            // 루트 아래 body: 모델 공간을 루트 공간(+y 위, +z 앞)으로
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            body.localRotation = Quaternion.Inverse(Quaternion.LookRotation(frontM, upM));
            body.localScale = Vector3.one * k;
            var bottomCenter = shell.center; bottomCenter[t] = baseEnd;
            body.localPosition = -(body.localRotation * (bottomCenter * k));
            me.body = body;

            // 재질
            var caseMat = s.SuitcaseMaterial != null ? new Material(s.SuitcaseMaterial) : (srcMats.Length > 0 ? new Material(srcMats[0]) : null);
            if (caseMat != null) caseMat.SetColor("_BaseColor", s.CaseTint);
            var lining = caseMat != null ? new Material(caseMat) : null;
            if (lining != null)
            {
                // 안감: 반사 없는 천 느낌 (가죽 재질 그대로면 매끈해서 하늘색 반사가 비쳐 파랗게 보임)
                lining.SetColor("_BaseColor", s.LiningColor);
                foreach (var tex in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" }) lining.SetTexture(tex, null);
                lining.DisableKeyword("_NORMALMAP");
                lining.DisableKeyword("_METALLICSPECGLOSSMAP");
                lining.SetFloat("_Metallic", 0f);
                lining.SetFloat("_Smoothness", 0.05f);
                lining.SetFloat("_EnvironmentReflections", 0f);
                lining.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                lining.SetFloat("_SpecularHighlights", 0f);
                lining.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            }

            // 뚜껑/몸통 나누기 (삼각형 가운데가 이음매 위쪽이면 뚜껑)
            var hinge = shell.center; hinge[h] = back; hinge[t] = seam;
            me.hingeModel = hinge; me.axisModel = E(w);
            var edge = shell.center; edge[h] = front; edge[t] = seam + sT * 0.5f * (shell.size[t] * (1f - SeamFraction));
            me.edgeModel = edge;
            var baseGo = MakeHalf("Case base", src, p, t, seam, sT, false, caseMat, lining);
            baseGo.transform.SetParent(body, false);
            SetLocal(baseGo.transform, meshPos, meshRot, meshScale);
            me.lidPivot = new GameObject("Lid hinge").transform;
            me.lidPivot.SetParent(body, false);
            me.lidPivot.localPosition = hinge;
            var lidGo = MakeHalf("Case lid", src, p, t, seam, sT, true, caseMat, lining);
            lidGo.transform.SetParent(me.lidPivot, false);
            SetLocal(lidGo.transform, (Vector3)meshPos - hinge, meshRot, meshScale);
            // 뚜껑이 앞쪽부터 위로 들리는 회전 방향
            var e0 = edge - hinge;
            me.openSign = Vector3.Dot(Quaternion.AngleAxis(10f, me.axisModel) * e0 - e0, upM) > 0f ? 1f : -1f;

            // 숫자 바퀴: 양쪽 잠금(몸통 앞면에 붙은, 가운데에서 먼 부품들)의 바닥쪽 몸통 부분에 3개씩
            var latches = new Dictionary<int, Bounds>(); // -1 / +1 (w 방향)
            foreach (var kv in compBounds)
            {
                var cb = kv.Value;
                if (cb == shell) continue;
                float off = cb.center[w] - shell.center[w];
                if (Mathf.Abs(off) < shell.size[w] * 0.22f || sH * (cb.center[h] - front) < -shell.size[h] * 0.05f) continue;
                int side = off > 0 ? 1 : -1;
                if (latches.TryGetValue(side, out var lb)) { lb.Encapsulate(cb); latches[side] = lb; } else latches[side] = cb;
            }
            // 바퀴: 글자 모드면 10면 바퀴를 직접 만들고 면마다 글자, 숫자 모드면 패드락의 숫자 바퀴(Ruller1)
            GameObject ruller = null; Mesh rullerMesh = null;
            if (!s.UseLetters)
            {
                ruller = FindRuller(s.PadlockModel, out rullerMesh);
                if (rullerMesh == null) Debug.LogWarning("[DialBriefcase] Ruller mesh not found in the padlock model; dials not built.");
            }
            var dialMat = caseMat != null ? new Material(caseMat) : null;
            if (dialMat != null)
            {
                dialMat.SetColor("_BaseColor", s.DialTint);
                if (s.UseLetters)
                {
                    // 글자 바퀴: 무늬 없는 금색 (패드락 숫자 텍스처 안 씀)
                    dialMat.SetTexture("_BaseMap", null);
                    dialMat.SetTexture("_BumpMap", null);
                    dialMat.SetTexture("_MetallicGlossMap", null);
                    dialMat.DisableKeyword("_METALLICSPECGLOSSMAP");
                    dialMat.DisableKeyword("_NORMALMAP");
                    dialMat.SetFloat("_Metallic", 0.6f);
                    dialMat.SetFloat("_Smoothness", 0.55f);
                }
                else
                {
                    if (s.DialAlbedo != null) dialMat.SetTexture("_BaseMap", s.DialAlbedo);
                    if (s.DialNormal != null) dialMat.SetTexture("_BumpMap", s.DialNormal);
                    if (s.DialMetallic != null) dialMat.SetTexture("_MetallicGlossMap", s.DialMetallic);
                }
            }
            if (s.UseLetters || rullerMesh != null)
            {
                float dia = s.DialDiameter / k;            // 모델 단위
                float width, scale = 1f;
                Bounds rb = default;
                Mesh prism = null;
                if (s.UseLetters)
                {
                    width = dia * 0.5f;
                    me.faces = Mathf.Clamp(s.LettersPerWheel, 3, 26);
                    me.StepAngle = 360f / me.faces;
                    prism = Prism(dia * 0.5f, width * 0.5f, me.faces);
                    me.zeroAngle = 0f;
                }
                else
                {
                    rb = rullerMesh.bounds;   // 바퀴 축 = 메시 로컬 x
                    scale = dia / Mathf.Max(rb.size.y, rb.size.z);
                    width = rb.size.x * scale;
                }
                me.wheelRadius = s.DialDiameter * 0.5f;
                me.dialGain = s.DialGain; me.detentGive = s.DetentGive;
                me.wheelHalfWidth = width * k * 0.5f;
                var frameRot = Quaternion.LookRotation(frontM, upM); // 프레임 +x = 가로, +z = 앞
                int wheelIndex = 0;
                foreach (var side in new[] { 1, -1 })
                {
                    if (!latches.TryGetValue(side, out var lb)) { Debug.LogWarning("[DialBriefcase] Latch not found on one side; using a default spot."); lb = new Bounds(shell.center + E(w) * side * shell.size[w] * 0.33f + frontM * shell.size[h] * 0.5f, Vector3.zero); }
                    float latchBase = sT > 0 ? Mathf.Min(lb.min[t], seam) : Mathf.Max(lb.max[t], seam);
                    var c = lb.center;
                    c[t] = (latchBase + seam) * 0.5f;
                    c[h] = (sH > 0 ? Mathf.Max(lb.max[h], front) : Mathf.Min(lb.min[h], front)) - sH * 0.2f * dia;
                    var frame = new GameObject(side > 0 ? "Dials +" : "Dials -").transform;
                    frame.SetParent(body, false);
                    frame.localPosition = c;
                    frame.localRotation = frameRot;
                    // 왼쪽 잠금 = 앞에서 볼 때 왼쪽 = 루트 +x. 루트 +x 쪽 잠금인지
                    bool isLeft = (root.transform.InverseTransformPoint(body.TransformPoint(c)).x) > 0f;
                    var code = ((isLeft ? s.CodeLeft : s.CodeRight) ?? "").ToUpperInvariant();
                    for (int d = 0; d < 3; d++)
                    {
                        var piv = new GameObject("Dial " + (d + 1)).transform;
                        piv.SetParent(frame, false);
                        piv.localPosition = new Vector3((1 - d) * width * 1.25f, 0f, 0f); // 첫 자리 = +x (앞에서 볼 때 왼쪽)
                        var mesh = new GameObject("Wheel");
                        mesh.transform.SetParent(piv, false);
                        int target = 0;
                        List<MeshRenderer> letterRenderers = null;
                        char answer = code.Length > d ? code[d] : '0';
                        if (s.UseLetters)
                        {
                            mesh.AddComponent<MeshFilter>().sharedMesh = prism;
                            mesh.AddComponent<MeshRenderer>().sharedMaterial = dialMat;
                            var letters = WheelLetters(s, (isLeft ? 0 : 3) + d, answer, me.faces);
                            target = Mathf.Max(0, letters.IndexOf(answer));
                            letterRenderers = AddLetters(mesh.transform, letters, dia * 0.5f, Mathf.Min(dia * 0.5f * 2f * Mathf.Tan(Mathf.PI / me.faces) * 0.8f, width * 0.8f), s.LetterColor, me.StepAngle);
                        }
                        else
                        {
                            mesh.transform.localScale = Vector3.one * scale;
                            mesh.transform.localPosition = -rb.center * scale;
                            mesh.AddComponent<MeshFilter>().sharedMesh = rullerMesh;
                            mesh.AddComponent<MeshRenderer>().sharedMaterial = dialMat;
                            target = char.IsDigit(answer) ? answer - '0' : 0;
                        }
                        var wheel = new Wheel { T = piv, Target = target, Faces = me.faces };
                        if (letterRenderers != null) wheel.Letters.AddRange(letterRenderers);
                        me.wheels.Add(wheel);
                        me.ApplyWheel(wheel);
                        wheelIndex++;
                    }
                }
            }
            if (ruller != null) Destroy(ruller);

            // 몸통 안 바닥·벽 충돌체 (단서 종이가 놓이도록)
            float baseH = SeamFraction * me.Size.y, wall = 0.008f;
            Vector3 sz = me.Size;
            AddBox(root, new Vector3(0, wall * 0.5f + 0.004f, 0), new Vector3(sz.x, wall, sz.z));
            AddBox(root, new Vector3(sz.x * 0.5f - wall * 0.5f, baseH * 0.5f, 0), new Vector3(wall, baseH, sz.z));
            AddBox(root, new Vector3(-sz.x * 0.5f + wall * 0.5f, baseH * 0.5f, 0), new Vector3(wall, baseH, sz.z));
            AddBox(root, new Vector3(0, baseH * 0.5f, sz.z * 0.5f - wall * 0.5f), new Vector3(sz.x, baseH, wall));
            AddBox(root, new Vector3(0, baseH * 0.5f, -sz.z * 0.5f + wall * 0.5f), new Vector3(sz.x, baseH, wall));

            // 단서: 뚜껑이 열릴 때 켜짐 (닫힌 뚜껑 너머로 잡히지 않게)
            if (s.CluePrefab != null)
            {
                me.clueHolder = new GameObject("Clue");
                me.clueHolder.SetActive(false);
                me.clueHolder.transform.SetParent(root.transform, false);
                var clue = Instantiate(s.CluePrefab, me.clueHolder.transform, false);
                clue.name = s.CluePrefab.name;
                clue.transform.localPosition = new Vector3(0f, 0.03f, -0.01f);
                clue.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                if (clue.TryGetComponent<Classroom.Props.CluePaper>(out var paper))
                {
                    paper.Size = new Vector2(0.158f, 0.223f);
                    if (!string.IsNullOrEmpty(s.ClueImageResource)) paper.FrontImageResource = s.ClueImageResource;
                }
            }
            Debug.Log($"[DialBriefcase] Built: {me.Size.x:F2} x {me.Size.z:F2} x {me.Size.y:F2} m, {me.wheels.Count} dials, latches {latches.Count}.");
            return root;
        }

        private static void SetLocal(Transform tr, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            tr.localPosition = pos; tr.localRotation = rot; tr.localScale = scale;
        }

        private static void AddBox(GameObject go, Vector3 center, Vector3 size)
        {
            var b = go.AddComponent<BoxCollider>(); b.center = center; b.size = size;
        }

        // 같은 위치 정점을 묶어 연결된 부품 번호
        private static int[] Components(Mesh mesh, Vector3[] verts)
        {
            var b = mesh.bounds;
            var q = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 1e-5f;
            var key = new Dictionary<Vector3Int, int>();
            var rep = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var kk = new Vector3Int(Mathf.RoundToInt(verts[i].x / q), Mathf.RoundToInt(verts[i].y / q), Mathf.RoundToInt(verts[i].z / q));
                if (!key.TryGetValue(kk, out var id)) { id = key.Count; key[kk] = id; }
                rep[i] = id;
            }
            var parent = new int[key.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tr = mesh.GetTriangles(s);
                for (int i = 0; i < tr.Length; i += 3)
                {
                    int a = Find(rep[tr[i]]);
                    parent[Find(rep[tr[i + 1]])] = a;
                    parent[Find(rep[tr[i + 2]])] = a;
                }
            }
            var result = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++) result[i] = Find(rep[i]);
            return result;
        }

        // 뚜껑(또는 몸통) 쪽 삼각형만 남긴 메시 + 안쪽 면(감은 방향 뒤집은 어두운 안감)
        private static GameObject MakeHalf(string name, Mesh src, Vector3[] p, int t, float seam, float sT, bool lid, Material caseMat, Material lining)
        {
            var mesh = Instantiate(src);
            mesh.name = src.name + (lid ? " (lid)" : " (base)");
            var keep = new List<int>[src.subMeshCount];
            var inner = new List<int>();
            for (int s = 0; s < src.subMeshCount; s++)
            {
                keep[s] = new List<int>();
                var tr = src.GetTriangles(s);
                for (int i = 0; i < tr.Length; i += 3)
                {
                    float c = (p[tr[i]][t] + p[tr[i + 1]][t] + p[tr[i + 2]][t]) / 3f;
                    bool isLid = sT * (c - seam) > 0f;
                    if (isLid != lid) continue;
                    keep[s].Add(tr[i]); keep[s].Add(tr[i + 1]); keep[s].Add(tr[i + 2]);
                    inner.Add(tr[i]); inner.Add(tr[i + 2]); inner.Add(tr[i + 1]);
                }
            }
            // 안쪽 면은 정점을 복제해 법선을 뒤집음 (바깥 법선 그대로면 안이 역광처럼 이상하게 밝음)
            var vs = new List<Vector3>(); mesh.GetVertices(vs);
            var ns = new List<Vector3>(); mesh.GetNormals(ns);
            var uvs = new List<Vector2>(); mesh.GetUVs(0, uvs);
            var tg = new List<Vector4>(); mesh.GetTangents(tg);
            int n0 = vs.Count;
            var dup = new Dictionary<int, int>();
            for (int i = 0; i < inner.Count; i++)
            {
                var vi = inner[i];
                if (!dup.TryGetValue(vi, out var ni))
                {
                    ni = vs.Count; dup[vi] = ni;
                    vs.Add(vs[vi]);
                    if (ns.Count == n0) ns.Add(-ns[vi]);
                    if (uvs.Count == n0) uvs.Add(uvs[vi]);
                    if (tg.Count == n0) tg.Add(new Vector4(-tg[vi].x, -tg[vi].y, -tg[vi].z, tg[vi].w));
                }
                inner[i] = ni;
            }
            if (vs.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vs);
            if (ns.Count == vs.Count) mesh.SetNormals(ns);
            if (uvs.Count == vs.Count) mesh.SetUVs(0, uvs);
            if (tg.Count == vs.Count) mesh.SetTangents(tg);
            mesh.subMeshCount = src.subMeshCount + 1;
            for (int s = 0; s < src.subMeshCount; s++) mesh.SetTriangles(keep[s], s);
            mesh.SetTriangles(inner, src.subMeshCount);
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mats = new Material[src.subMeshCount + 1];
            for (int i = 0; i < src.subMeshCount; i++) mats[i] = caseMat;
            mats[src.subMeshCount] = lining;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return go;
        }

        // 바퀴 10칸의 글자: 설정에 있으면 그대로(10자), 없으면 정답 글자 + 알파벳에서 고른 9자 (바퀴마다 다르게 섞음)
        private static string WheelLetters(DialBriefcaseSettings s, int index, char answer, int n)
        {
            if (s.WheelLetters != null && index < s.WheelLetters.Length && !string.IsNullOrEmpty(s.WheelLetters[index]))
            {
                var given = s.WheelLetters[index].ToUpperInvariant();
                if (given.Length >= n) given = given.Substring(0, n); else given = given.PadRight(n, '-');
                if (given.IndexOf(answer) < 0) Debug.LogWarning($"[DialBriefcase] Wheel {index + 1} letters '{given}' do not contain the code letter '{answer}'.");
                return given;
            }
            var pool = new List<char>();
            for (char c = 'A'; c <= 'Z'; c++) if (c != answer) pool.Add(c);
            var rng = new System.Random(1234 + index * 97);
            for (int i = pool.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (pool[i], pool[j]) = (pool[j], pool[i]); }
            var list = pool.GetRange(0, n - 1);
            list.Insert(rng.Next(n), answer);
            return new string(list.ToArray());
        }

        // 축이 x인 10각 기둥 (면 i의 바깥 방향 = x축으로 36*i도 돌린 +z). a = 가운데에서 면까지 거리
        private static Mesh Prism(float a, float halfWidth, int N)
        {
            float st = 360f / N, hs = st * 0.5f;
            float rc = a / Mathf.Cos(Mathf.PI / N);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            Vector3 Dir(float deg) => Quaternion.Euler(deg, 0f, 0f) * Vector3.forward;
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal)
            {
                int b = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
                for (int i = 0; i < 4; i++) n.Add(normal);
                // 바깥에서 볼 때 시계 방향이 앞면 (Unity)
                bool flip = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), normal) > 0f;
                if (flip) { tri.Add(b); tri.Add(b + 2); tri.Add(b + 1); tri.Add(b); tri.Add(b + 3); tri.Add(b + 2); }
                else { tri.Add(b); tri.Add(b + 1); tri.Add(b + 2); tri.Add(b); tri.Add(b + 2); tri.Add(b + 3); }
            }
            for (int i = 0; i < N; i++)
            {
                var c0 = Dir(st * i - hs) * rc; var c1 = Dir(st * i + hs) * rc;
                Quad(new Vector3(-halfWidth, c0.y, c0.z), new Vector3(halfWidth, c0.y, c0.z), new Vector3(halfWidth, c1.y, c1.z), new Vector3(-halfWidth, c1.y, c1.z), Dir(st * i));
                // 양옆 뚜껑 (부채꼴 삼각형 → 사각형 하나로: 가운데 두 번)
                foreach (var sx in new[] { -1f, 1f })
                    Quad(new Vector3(sx * halfWidth, 0f, 0f), new Vector3(sx * halfWidth, c0.y, c0.z), new Vector3(sx * halfWidth, c1.y, c1.z), new Vector3(sx * halfWidth, 0f, 0f), new Vector3(sx, 0f, 0f));
            }
            var mesh = new Mesh { name = "Letter wheel" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // 면마다 글자 (면 i에 letters[i]). 바퀴를 -36*i도 돌리면 그 글자가 앞에 옴
        private static List<MeshRenderer> AddLetters(Transform wheel, string letters, float a, float height, Color color, float step)
        {
            var list = new List<MeshRenderer>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // 글자 크기 재기 (부모 없이 배율 1)
            var probe = new GameObject("probe");
            var pm = probe.AddComponent<TextMesh>();
            pm.font = font; pm.fontSize = 64; pm.characterSize = 1f; pm.anchor = TextAnchor.MiddleCenter; pm.text = "M";
            probe.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            float h0 = probe.GetComponent<MeshRenderer>().bounds.size.y;
            if (h0 < 0.5f || h0 > 50f) h0 = 64f * 0.1f * 0.7f; // 크기를 못 재면 TextMesh 기본 비율(글자 높이 ≈ 0.07 × fontSize × characterSize)
            Destroy(probe);
            float size = height / h0;
            for (int i = 0; i < letters.Length; i++)
            {
                var go = new GameObject("Letter " + letters[i]);
                go.transform.SetParent(wheel, false);
                var rot = Quaternion.Euler(step * i, 0f, 0f);
                go.transform.localPosition = rot * new Vector3(0f, 0f, a * 1.01f);
                go.transform.localRotation = rot * Quaternion.Euler(0f, 180f, 0f); // 글자 앞면이 바깥(+z)을 봄
                go.transform.localScale = Vector3.one * size;
                var tm = go.AddComponent<TextMesh>();
                tm.font = font; tm.fontSize = 64; tm.characterSize = 1f;
                tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
                tm.fontStyle = FontStyle.Bold;
                tm.color = color;
                tm.text = letters[i].ToString();
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = font.material;
                list.Add(mr);
            }
            return list;
        }

        private static GameObject FindRuller(GameObject padlockModel, out Mesh mesh)
        {
            mesh = null;
            var go = Instantiate(padlockModel);
            go.SetActive(false);
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf.name == "Ruller1") { mesh = mf.sharedMesh; break; }
            return go;
        }

        // 바퀴 뒤쪽(보는 사람 반대편) 글자는 숨김. 글자 셰이더가 깊이를 무시해 바퀴 너머로 비쳐 보이기 때문
        private void HideBackLetters(Wheel w)
        {
            if (w.Letters.Count == 0) return;
            var cam = Camera.main;
            if (cam == null) return;
            var eye = cam.transform.position;
            foreach (var l in w.Letters)
            {
                if (l == null) continue;
                var outward = -l.transform.forward; // 글자 앞면 방향
                l.enabled = Vector3.Dot(outward, (eye - l.transform.position).normalized) > 0.15f;
            }
        }

        private void ApplyWheel(Wheel w) => w.T.localRotation = Quaternion.Euler(zeroAngle + w.Phi, 0f, 0f);

        // 기존 물건을 가방 안 바닥 가운데로 옮김. 뚜껑이 열릴 때까지 꺼 둠 (닫힌 뚜껑 너머로 잡히지 않게)
        public void PutInside(Transform item)
        {
            if (clueHolder == null)
            {
                clueHolder = new GameObject("Inside");
                clueHolder.SetActive(false);
                clueHolder.transform.SetParent(transform, false);
            }
            var forward = Vector3.ProjectOnPlane(item.forward, Vector3.up);
            var yaw = forward.sqrMagnitude > 1e-4f ? Quaternion.Inverse(Quaternion.LookRotation(forward, Vector3.up)) * item.rotation : item.rotation;
            item.SetParent(clueHolder.transform, true);
            item.position = transform.TransformPoint(new Vector3(0f, 0.025f, 0f));
            item.rotation = Quaternion.LookRotation(transform.right, Vector3.up) * yaw; // 가방 가로 방향으로 눕힘
            if (item.TryGetComponent<Rigidbody>(out var rb) && !rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            if (item.TryGetComponent<Classroom.Props.DrawerKey>(out var key)) key.ResetHome();
            Debug.Log($"[DialBriefcase] {item.name} put inside the briefcase.");
        }

        private int lastClick = -1;
        // 딸깍 소리 중 하나를 랜덤으로 (바로 전과 같은 소리는 피함)
        private void PlayClick()
        {
            if (clickAudio == null || clickClips == null || clickClips.Length == 0) return;
            int i = UnityEngine.Random.Range(0, clickClips.Length);
            if (clickClips.Length > 1 && i == lastClick) i = (i + 1 + UnityEngine.Random.Range(0, clickClips.Length - 1)) % clickClips.Length;
            lastClick = i;
            if (clickClips[i] != null) clickAudio.PlayOneShot(clickClips[i]);
        }

        // ---------- 손 조작 ----------
        private void Update()
        {
            float now = Time.time;
            if (now >= nextHandRefresh) { nextHandRefresh = now + 2f; hands.Clear(); hands.AddRange(FindObjectsByType<Hand>(FindObjectsSortMode.None)); }
            tips.Clear();
            foreach (var hd in hands)
                if (hd != null && hd.isActiveAndEnabled && hd.IsTrackedDataValid && hd.GetJointPose(HandJointId.HandIndexTip, out var pose))
                    tips.Add(pose.position);

            if (!unlocked) UpdateWheels(now);
            else UpdateLid();
            if (lidPivot != null)
            {
                lidAngle = Mathf.MoveTowards(lidAngle, lidTarget, 300f * Time.deltaTime);
                lidPivot.localRotation = Quaternion.AngleAxis(openSign * lidAngle, axisModel);
                if (!clueShown && lidAngle > 35f && clueHolder != null)
                {
                    clueShown = true;
                    clueHolder.SetActive(true);
                    PropOcclusion.Apply(clueHolder, AnchoredClassroomProps.DeskDepthBias);
                }
            }
        }

        private void UpdateWheels(float now)
        {
            // 손가락 끝마다 닿은 바퀴 하나 (가장 가까운 것)
            var touched = new HashSet<Wheel>();
            for (int i = 0; i < tips.Count; i++)
            {
                Wheel best = null; float bestD = float.MaxValue; Vector3 bestRadial = default;
                foreach (var w in wheels)
                {
                    var axis = w.T.parent.right;
                    var rel = tips[i] - w.T.position;
                    float a = Vector3.Dot(rel, axis);
                    var radial = rel - axis * a;
                    float r = radial.magnitude;
                    if (Mathf.Abs(a) > wheelHalfWidth * 1.3f || r > wheelRadius + 0.012f || r < wheelRadius * 0.4f) continue;
                    if (Vector3.Dot(radial, w.T.parent.forward) < 0f) continue; // 앞쪽 반만
                    float d = Mathf.Abs(a) + Mathf.Abs(r - wheelRadius);
                    if (d < bestD) { bestD = d; best = w; bestRadial = radial; }
                }
                if (best == null || touched.Contains(best)) continue;
                touched.Add(best);
                if (best.TouchTip == i && now - best.LastTouch < 0.2f)
                {
                    float delta = Mathf.Clamp(Vector3.SignedAngle(best.LastRadial, bestRadial, best.T.parent.right), -30f, 30f);
                    // 걸리는 느낌: 손가락 움직임을 덜 반영(dialGain)하고, 칸 사이에서는 조금만 움직이다가(detentGive)
                    // 반 칸을 넘기면 다음 칸으로 '딸깍' 넘어감
                    best.Raw += delta * dialGain;
                    float notch = Mathf.Round(best.Raw / StepAngle) * StepAngle;
                    best.Phi = notch + (best.Raw - notch) * detentGive;
                    int stepNow = Mathf.RoundToInt(best.Raw / StepAngle);
                    if (stepNow != best.LastStep)
                    {
                        best.LastStep = stepNow;
                        PlayClick();
                    }
                }
                else best.Raw = best.Phi; // 새로 닿음: 지금 각도부터
                best.TouchTip = i; best.LastRadial = bestRadial; best.LastTouch = now;
            }
            bool settled = true;
            foreach (var w in wheels)
            {
                if (!touched.Contains(w))
                {
                    if (now - w.LastTouch > 0.15f) w.TouchTip = -1;
                    float snap = Mathf.Round(w.Phi / StepAngle) * StepAngle;
                    w.Phi = Mathf.MoveTowards(w.Phi, snap, 360f * Time.deltaTime);
                    w.Raw = w.Phi;
                    if (Mathf.Abs(w.Phi - snap) > 0.5f) settled = false;
                }
                else settled = false;
                ApplyWheel(w);
                HideBackLetters(w);
            }
            if (!settled || wheels.Count == 0) return;
            foreach (var w in wheels) if (w.Digit != w.Target) return;
            unlocked = true;
            lidTarget = 8f; // 잠금이 풀리면 뚜껑이 살짝 들림
            if (clickAudio != null && unlockClip != null)
                clickAudio.PlayOneShot(unlockClip, unlockVolume / Mathf.Max(clickAudio.volume, 0.01f));
            Debug.Log("[DialBriefcase] Combination correct; briefcase unlocked.");
        }

        // 뚜껑 앞 모서리에 손가락을 대고 들어 올리면 따라 열림 (내리면 닫힘)
        private void UpdateLid()
        {
            var hingeW = body.TransformPoint(hingeModel);
            var axisW = body.TransformDirection(axisModel).normalized;
            var closedW = Vector3.ProjectOnPlane(body.TransformVector(edgeModel - hingeModel), axisW);
            var edgeW = hingeW + Quaternion.AngleAxis(openSign * lidAngle, axisW) * closedW;
            float R = closedW.magnitude;
            if (lidTip >= tips.Count) lidTip = -1;
            if (lidTip < 0)
                for (int i = 0; i < tips.Count; i++)
                    if (Vector3.Distance(tips[i], edgeW) < 0.05f) { lidTip = i; break; }
            if (lidTip < 0) return;
            var v = Vector3.ProjectOnPlane(tips[lidTip] - hingeW, axisW);
            if (Mathf.Abs(v.magnitude - R) > 0.12f || Vector3.Distance(tips[lidTip], edgeW) > 0.15f) { lidTip = -1; return; }
            lidTarget = Mathf.Clamp(Vector3.SignedAngle(closedW, v, axisW) * openSign, 0f, MaxLid);
        }
    }
}
