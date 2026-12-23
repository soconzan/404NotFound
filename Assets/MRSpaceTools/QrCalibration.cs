using System;
using System.Collections;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // QR 코드로 공간 정합 오차를 교정합니다. (QR 이미지: 프로젝트 QRCodes/ 폴더, 내용 "404NF-QR-…")
    //
    // QR 위치는 줄자로 잰 실측값(QrCalibrationSettings)으로 정합니다: "스캔한 벽(문틀)의 어느 끝에서 몇 cm, 높이 몇 cm".
    // 실행 중 QR을 재면, 실측상 QR이 있어야 할 위치(스캔 벽 기준)와 헤드셋이 실제로 본 QR 위치를 비교합니다.
    //   - QR 깊이(벽 앞뒤) 측정은 몇 cm씩 흔들려서 쓰지 않고, 정확한 '벽을 따라 좌우' 값과 높이만 씀
    //   - 방 전체 교정: 한 벽의 좌우 = 직각인 옆 벽의 앞뒤. 잰 QR들의 좌우 값을 모두 모아 방 전체의
    //     수평 이동(앞뒤·좌우)과 회전을 최소제곱으로 한 번에 풀어 모든 소품에 똑같이 적용 (QR 1개: 그 벽 방향만,
    //     직각 벽 2개 이상: 앞뒤·좌우 모두, 3개 이상: 회전까지)
    //     예) 화이트보드 벽 QR만 재도 직각 벽의 벽시계·문·서랍장이 앞뒤로 맞춰짐. QR을 하나 더 잴 때마다 전체를 다시 계산
    //   - 벽에 붙은 소품의 자기 벽 방향(좌우)은 그 벽 QR 값 그대로
    //   - 높이: 모든 소품을 자기 벽 QR(없으면 잰 QR 평균)의 높이 차이로 맞춤
    //   - 크게 어긋나도(드리프트) 버리지 않고 적용. 지금 플레이어 눈에 보이는 실제 공간에 맞추는 게 우선
    //   - 측정값은 약 1초에 한 번. 서로 일치하는(3cm·5도 안) 측정값이 SamplesPerQr개 모일 때만 사용 (튀는 값 제거)
    //   - 결과는 QR 앞에 글자로 잠깐 표시 (설정 ShowLabels)
    //   - 측정 시점은 사용자가 정함: 손으로 총 모양(검지 펴고 엄지 세우고 나머지 접기)을 만들어
    //     검지로 QR을 1초 가리키면 그 QR만 측정 시작. 한 번 측정을 시작하면 손을 풀었다가 다시 총 모양을 해야 다음 QR 측정 가능. 이미 맞춘 QR은 다시 재지 않음
    public sealed class QrCalibration : MonoBehaviour
    {
        public const string Prefix = "404NF-QR-";

        private const float AgreePosition = 0.03f; // m
        private const float AgreeAngle = 5f;        // 도
        private const int MaxSamples = 15;
        private const float AllDoneTimeout = 30f;   // 모든 QR을 잰 뒤 이만큼 지나면 끔 (다시 재기 여유)
        private const float AimHold = 1f;           // 총 모양으로 가리키고 있어야 하는 시간
        private const float AimAngle = 15f;         // 가리키는 방향과 QR 방향 각도 허용
        private const float MeasureTimeout = 15f;   // 측정 시작 후 이 시간 안에 값이 안 모이면 실패 표시
        private const float OkLabelSeconds = 4f;      // 초록 OK 글자
        private const float WarnLabelSeconds = 10f;   // 빨강·노랑 경고 글자

        // 교정 대상 소품의 이름 (각 Spawner가 앵커 아래에 만드는 오브젝트)
        private static readonly string[] PropNames = { "Classroom chair and keyboard", "Monitor on mesh-22", "WallWhiteboard", "Shared Door (DoorV6)", "TabletPasswordKeypad" };

        private sealed class Target
        {
            public QrCalibrationSettings.MeasuredQr Config;
            public string Name;
            public MRUKAnchor Anchor;
            public Vector3 Expected;       // 실측상 QR 가운데 (월드)
            public Vector3 Along;          // 벽을 따라가는 수평 방향 (교실 안에서 볼 때 왼쪽 → 오른쪽)
            public Vector3 Normal;         // 벽에서 교실 쪽
            public readonly List<Pose> Poses = new List<Pose>();
            public Vector3 LastPosition = new Vector3(float.NaN, 0, 0);
            public int Total;
            public bool Done, Measuring;
            public float MeasureStart;
            public Vector3 Live;           // 헤드셋이 최근에 본 QR 위치 (가리키기 판정용)
            public float LiveTime = -100f;
            public bool Valid;             // 방 전체 계산에 쓰는 측정값인지
            public float AlongErr;         // 실제 QR - 스캔 기준, 벽을 따라 (+ = 오른쪽)
            public float HeightErr;        // 실제 QR - 스캔 기준, 높이
            public TextMesh Label;
            public float HideAt = float.MaxValue;
        }

        private MRUK kit;
        private QrCalibrationSettings settings;
        private bool ready, stopped;
        private float lastActivity;
        private readonly List<Hand> hands = new List<Hand>();
        private float nextHandRefresh, nextGunLog;
        private int lastHandCount = -1;
        private float lastGunTime = -100f;
        private bool needRelease;      // 측정을 시작시킨 총 모양을 풀기 전까지는 다음 측정 안 함
        private Target aimTarget;
        private float aimStart;
        private readonly Dictionary<string, Target> targets = new Dictionary<string, Target>();
        private readonly List<MRUKTrackable> trackables = new List<MRUKTrackable>();
        private Vector3 roomCenter;
        private Vector3 appliedShift;    // 지금까지 방 전체에 적용한 수평 이동
        private float appliedYaw;        // 지금까지 방 전체에 적용한 회전(도, 위에서 볼 때 시계 방향 +)
        private const float MaxYaw = 3f; // 이보다 크게 돌면 로그로 알림 (적용은 함)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            current = new GameObject("QR calibration").AddComponent<QrCalibration>();
        }

        // 다시 시작(Replay) 때 잰 QR 값을 넘겨, 다시 시작한 뒤 QR을 또 찍지 않아도 같은 교정을 적용
        // (같은 실행 중이라 기기 드리프트는 그대로라고 봄)
        private static QrCalibration current;
        private static readonly Dictionary<string, Vector2> carried = new Dictionary<string, Vector2>(); // payload → (along, height)

        public static void SaveForReplay()
        {
            carried.Clear();
            if (current == null) return;
            foreach (var kv in current.targets)
                if (kv.Value.Done && kv.Value.Valid) carried[kv.Key] = new Vector2(kv.Value.AlongErr, kv.Value.HeightErr);
            Debug.Log($"[QrCalibration] {carried.Count} measured QR(s) kept for replay.");
        }

        private IEnumerator ApplyCarried()
        {
            if (carried.Count == 0) yield break;
            yield return new WaitForSeconds(3f); // 소품(서류가방 등)이 다 놓일 때까지
            int n = 0;
            foreach (var kv in carried)
            {
                if (!targets.TryGetValue(kv.Key, out var t)) continue;
                t.Done = true; t.Valid = true; t.AlongErr = kv.Value.x; t.HeightErr = kv.Value.y;
                n++;
            }
            carried.Clear();
            if (n == 0) yield break;
            Debug.Log($"[QrCalibration] Re-applying {n} QR measurement(s) from before replay.");
            SolveRoom();
        }

        private IEnumerator Start()
        {
            settings = Resources.Load<QrCalibrationSettings>("MRSpaceTools/QrCalibrationSettings");
            if (settings == null || !settings.Enabled || settings.Qrs == null || settings.Qrs.Length == 0) yield break;
            while (MRUK.Instance == null) yield return null;
            kit = MRUK.Instance;
            SetTracking(true);
            Debug.Log($"[QrCalibration] QR tracking requested (supported: {kit.QRCodeTrackingSupported}).");
            // 소품이 모두 놓이고(각 Spawner의 SceneLoaded) 바닥·책상 맞춤이 끝난 뒤에 시작
            kit.RegisterSceneLoadedCallback(() => StartCoroutine(Prepare()));
        }

        private void SetTracking(bool on)
        {
            var config = kit.SceneSettings.TrackerConfiguration;
            config.QRCodeTrackingEnabled = on;
            kit.SceneSettings.TrackerConfiguration = config;
        }

        private IEnumerator Prepare()
        {
            yield return new WaitForSeconds(2f);
            int index = 0;
            foreach (var qr in settings.Qrs)
            {
                index++;
                if (qr == null || string.IsNullOrEmpty(qr.Payload)) continue;
                var name = $"QR{index} {qr.Payload.Replace(Prefix, "")}";
                var anchor = FindAnchor(qr.AnchorUuid);
                if (anchor == null || !anchor.PlaneRect.HasValue)
                {
                    Debug.LogWarning($"[QrCalibration] {name}: anchor {qr.AnchorUuid} not found in this scan; this QR is skipped.");
                    continue;
                }
                var rect = anchor.PlaneRect.Value;
                // Unity 앵커 로컬 +x = 교실 안에서 벽을 볼 때 왼쪽
                float edge = qr.From == QrCalibrationSettings.Edge.Left ? rect.xMax : rect.xMin;
                float towardRight = qr.From == QrCalibrationSettings.Edge.Left ? (qr.Outward ? -1f : 1f) : (qr.Outward ? 1f : -1f);
                float corner = edge - towardRight * qr.Distance;          // QR 왼쪽 위 모서리
                float centerX = corner - settings.QrSize * 0.5f;           // 가운데는 모서리에서 오른쪽(-x)으로 반 칸
                var expected = anchor.transform.TransformPoint(new Vector3(centerX, 0f, 0f));
                expected.y = FloorCorrection.ScanFloorY(anchor.Room) + qr.TopHeight - settings.QrSize * 0.5f;
                var t = new Target
                {
                    Config = qr, Name = name, Anchor = anchor, Expected = expected,
                    Along = Vector3.ProjectOnPlane(-anchor.transform.right, Vector3.up).normalized,
                    Normal = Vector3.ProjectOnPlane(anchor.transform.forward, Vector3.up).normalized,
                };
                targets[qr.Payload] = t;
                SetLabel(t, IdleText, Color.white);
            }
            roomCenter = Vector3.zero;
            foreach (var t in targets.Values) roomCenter += t.Expected;
            if (targets.Count > 0) roomCenter /= targets.Count;
            roomCenter.y = 0f;
            lastActivity = Time.realtimeSinceStartup;
            ready = true;
            StartCoroutine(ApplyCarried());
            Debug.Log($"[QrCalibration] Ready: {targets.Count} measured QR(s). Point a finger gun at a QR for 1 s to measure it.");
        }

        private void Update()
        {
            var cam = Camera.main;
            foreach (var t in targets.Values)
            {
                if (t.Label == null) continue;
                if (Time.realtimeSinceStartup > t.HideAt) { Destroy(t.Label.gameObject); t.Label = null; continue; }
                if (cam != null) t.Label.transform.rotation = Quaternion.LookRotation(t.Label.transform.position - cam.transform.position, Vector3.up);
            }
            if (!ready || stopped) return;
            float now = Time.realtimeSinceStartup;
            bool allDone = true, anyMeasuring = false;
            foreach (var t in targets.Values) { allDone &= t.Done; anyMeasuring |= t.Measuring; }
            if (!anyMeasuring && aimTarget == null)
            {
                if (allDone && now - lastActivity > AllDoneTimeout) { Stop("all QR codes measured"); return; }
            }

            UpdateAim(now);

            kit.GetTrackables(trackables);
            foreach (var tr in trackables)
            {
                if (tr == null || !tr.IsTracked || tr.TrackableType != OVRAnchor.TrackableType.QRCode) continue;
                if (!targets.TryGetValue(tr.MarkerPayloadString ?? "", out var t)) continue;
                var pose = tr.transform;
                if (pose.position == Vector3.zero) continue;
                // QR 가운데: 트래커블 원점이 QR 가운데라는 보장이 없음(모서리일 수 있음). 인식된 QR 사각형(PlaneRect)의 가운데를 씀
                var center = tr.PlaneRect.HasValue ? pose.TransformPoint(tr.PlaneRect.Value.center) : pose.position;
                t.Live = center; t.LiveTime = now;
                if (!t.Measuring) continue;
                if (pose.position == t.LastPosition) continue; // 새 측정값일 때만
                t.LastPosition = pose.position;
                if (t.Total == 0)
                    Debug.Log($"[QrCalibration] {t.Name}: raw pose {pose.position}, rect {(tr.PlaneRect.HasValue ? tr.PlaneRect.Value.ToString() : "none")}, " +
                              $"QR centre {center} ({(center.y - pose.position.y) * 100f:F1} cm above raw pose). Expected centre {t.Expected}.");
                t.Poses.Add(new Pose(center, pose.rotation)); t.Total++;
                if (t.Poses.Count > MaxSamples) t.Poses.RemoveAt(0);
                lastActivity = now;
                if (!Consensus(t, out var seen, out int agree, out float spread))
                {
                    SetLabel(t, $"reading {agree}/{settings.SamplesPerQr}", Color.white);
                    continue;
                }
                t.Measuring = false;
                t.Done = true;
                Apply(t, seen, agree, spread);
            }
            foreach (var t in targets.Values)
                if (t.Measuring && now - t.MeasureStart > MeasureTimeout)
                {
                    t.Measuring = false;
                    SetLabel(t, "unstable - aim again", new Color(1f, 0.8f, 0.2f));
                    Debug.LogWarning($"[QrCalibration] {t.Name}: readings did not agree within {MeasureTimeout:F0} s ({t.Total} readings).");
                }
        }

        private const string IdleText = "finger gun here 1 s";

        // 총 모양 손으로 QR을 1초 가리키면 측정 시작
        private void UpdateAim(float now)
        {
            if (now >= nextHandRefresh)
            {
                nextHandRefresh = now + 2f;
                hands.Clear();
                hands.AddRange(FindObjectsByType<Hand>(FindObjectsSortMode.None));
                if (hands.Count != lastHandCount) { lastHandCount = hands.Count; Debug.Log($"[QrCalibration] {hands.Count} hand component(s) found."); }
            }
            var cam = Camera.main;
            Target pointed = null; float bestAngle = AimAngle, nearest = 180f; bool gunSeen = false;
            foreach (var h in hands)
            {
                if (!FingerGun(h, out var origin, out var dir)) continue;
                gunSeen = true;
                foreach (var t in targets.Values)
                {
                    if (t.Measuring || t.Done) continue; // 이미 맞춘 QR은 다시 재지 않음
                    // 헤드셋이 지금 보고 있는 QR 위치가 있으면 그걸, 없으면 실측 위치를 기준으로
                    var goal = now - t.LiveTime < 2f ? t.Live : t.Expected;
                    // 검지 방향, 또는 눈에서 검지 끝을 지나는 방향(사람은 보통 눈으로 조준함) 중 가까운 쪽
                    float angle = Vector3.Angle(dir, goal - origin);
                    if (cam != null) angle = Mathf.Min(angle, Vector3.Angle(origin - cam.transform.position, goal - cam.transform.position));
                    nearest = Mathf.Min(nearest, angle);
                    if (angle < bestAngle) { bestAngle = angle; pointed = t; }
                }
            }
            if (gunSeen) lastGunTime = now;
            else if (now - lastGunTime > 0.3f) needRelease = false; // 손 추적이 한두 프레임 끊긴 건 푼 걸로 안 봄
            if (needRelease) pointed = null;
            else if (gunSeen && pointed == null && now >= nextGunLog)
            {
                nextGunLog = now + 2f;
                Debug.Log($"[QrCalibration] Finger gun seen; nearest QR {nearest:F0} deg away (needs < {AimAngle:F0}).");
            }
            if (pointed != aimTarget)
            {
                if (aimTarget != null && !aimTarget.Measuring && !aimTarget.Done) SetLabel(aimTarget, IdleText, Color.white);
                aimTarget = pointed;
                aimStart = now;
            }
            if (aimTarget == null) return;
            lastActivity = now;
            float held = now - aimStart;
            if (held < AimHold) { SetLabel(aimTarget, $"aim {AimHold - held:F1} s", new Color(0.6f, 0.85f, 1f)); return; }
            var target = aimTarget;
            target.Measuring = true;
            target.Done = false;
            target.MeasureStart = now;
            target.Poses.Clear(); target.Total = 0; target.LastPosition = new Vector3(float.NaN, 0, 0);
            aimTarget = null;
            needRelease = true;
            SetLabel(target, $"reading 0/{settings.SamplesPerQr} - keep looking", Color.white);
            Debug.Log($"[QrCalibration] {target.Name}: measuring started by finger gun.");
        }

        // 총 모양: 검지 펴짐, 중지·약지·새끼 접힘 (엄지는 세우든 붙이든 상관없음). 검지 끝과 방향을 돌려줌
        private static bool FingerGun(Hand h, out Vector3 origin, out Vector3 dir)
        {
            origin = dir = default;
            if (h == null || !h.isActiveAndEnabled || !h.IsTrackedDataValid) return false;
            bool J(HandJointId id, out Vector3 p) { p = default; if (!h.GetJointPose(id, out var pose)) return false; p = pose.position; return true; }
            if (!J(HandJointId.HandPalm, out var palm) || !J(HandJointId.HandWristRoot, out var wrist) ||
                !J(HandJointId.HandIndex1, out var i1) || !J(HandJointId.HandIndex2, out var i2) || !J(HandJointId.HandIndex3, out var i3) || !J(HandJointId.HandIndexTip, out var it) ||
                !J(HandJointId.HandMiddle1, out var m1) || !J(HandJointId.HandMiddleTip, out var mt) ||
                !J(HandJointId.HandRingTip, out var rt) || !J(HandJointId.HandPinkyTip, out var pt)) return false;
            float size = Vector3.Distance(wrist, m1);                     // 손 크기 기준 (약 9cm)
            if (size < 0.04f) return false;
            float indexLength = Vector3.Distance(i1, i2) + Vector3.Distance(i2, i3) + Vector3.Distance(i3, it);
            bool indexStraight = Vector3.Distance(i1, it) > indexLength * 0.85f;
            bool othersCurled = Vector3.Distance(mt, palm) < size && Vector3.Distance(rt, palm) < size && Vector3.Distance(pt, palm) < size;
            if (!indexStraight || !othersCurled) return false;
            origin = it;
            dir = (it - i1).normalized;
            return true;
        }

        // 측정값 중 가장 많이 서로 일치하는 묶음의 평균
        private bool Consensus(Target t, out Vector3 position, out int agree, out float spread)
        {
            position = default; agree = 0; spread = 0f;
            List<Pose> best = null;
            foreach (var a in t.Poses)
            {
                var group = t.Poses.FindAll(b => Vector3.Distance(a.position, b.position) <= AgreePosition && Quaternion.Angle(a.rotation, b.rotation) <= AgreeAngle);
                if (best == null || group.Count > best.Count) best = group;
            }
            if (best == null) return false;
            agree = best.Count;
            if (agree < Mathf.Max(1, settings.SamplesPerQr)) return false;
            foreach (var b in best) position += b.position;
            position /= agree;
            foreach (var b in best) spread = Mathf.Max(spread, Vector3.Distance(b.position, position));
            return true;
        }

        private void Apply(Target t, Vector3 seen, int agree, float spread)
        {
            var delta = seen - t.Expected;
            float along = Vector3.Dot(delta, t.Along);       // + = 실제 QR이 스캔 기준보다 오른쪽
            float offWall = Vector3.Dot(delta, t.Normal);
            Debug.Log($"[QrCalibration] {t.Name}: {agree} readings agree (spread {spread * 100f:F1} cm). " +
                      $"Real QR vs scanned wall: {along * 100f:F1} cm along wall (+ = right), {offWall * 100f:F1} cm off wall (not used), {delta.y * 100f:F1} cm height.");
            // 크게 어긋나도 그대로 적용 (기기 드리프트 등. 플레이어가 지금 보는 실제 공간에 맞추는 게 우선). 기록만 남김
            if (Mathf.Abs(along) > settings.MaxShift || Mathf.Abs(delta.y) > settings.MaxShift)
                Debug.LogWarning($"[QrCalibration] {t.Name}: large offset ({along * 100f:F1} cm along, {delta.y * 100f:F1} cm up) - likely headset drift; applied anyway.");
            t.Valid = true;
            t.AlongErr = along;
            t.HeightErr = delta.y;
            SolveRoom();
            SetLabel(t, $"OK  {along * 100f:F1} cm along, {delta.y * 100f:F1} cm up\nroom: {appliedShift.x * 100f:F1}, {appliedShift.z * 100f:F1} cm, {appliedYaw:F2} deg", new Color(0.3f, 1f, 0.4f));
        }

        // 잰 QR들의 '벽을 따라' 어긋남으로 방 전체의 수평 이동 t(x, z)와 회전 yaw를 최소제곱으로 풂.
        //   QR i: (t + yaw × (위쪽 × (Ei - 중심))) · Ai = 어긋남i   (Ai = 그 벽을 따라가는 방향)
        //   직각인 벽의 QR이 서로의 앞뒤를 정해 줌. 정해지지 않는 방향은 0으로 둠 (아주 작은 규제항)
        private void SolveRoom()
        {
            var used = new List<Target>();
            foreach (var t in targets.Values) if (t.Done && t.Valid) used.Add(t);
            if (used.Count == 0) return;
            bool withYaw = used.Count >= 3;
            int n = withYaw ? 3 : 2;
            const float L = 3f; // 회전 미지수를 길이 단위로 (yaw[rad] × 3m)
            var M = new double[n, n]; var v = new double[n];
            foreach (var t in used)
            {
                var r = t.Expected - roomCenter; r.y = 0f;
                var perp = Vector3.Cross(Vector3.up, r);   // yaw(rad)만큼 돌 때 이 점이 움직이는 방향 × 거리
                var J = new double[] { t.Along.x, t.Along.z, Vector3.Dot(perp, t.Along) / L };
                for (int i = 0; i < n; i++)
                {
                    v[i] += J[i] * t.AlongErr;
                    for (int j = 0; j < n; j++) M[i, j] += J[i] * J[j];
                }
            }
            for (int i = 0; i < n; i++) M[i, i] += 1e-4; // 정해지지 않는 방향은 0
            var x = SolveLinear(M, v);
            if (x == null) return;
            var shift = new Vector3((float)x[0], 0f, (float)x[1]);
            float yaw = withYaw ? (float)(x[2] / L) * Mathf.Rad2Deg : 0f;
            if (Mathf.Abs(yaw) > MaxYaw)
                Debug.LogWarning($"[QrCalibration] Large room rotation {yaw:F2} deg - likely headset drift; applied anyway.");
            // 남은 오차(방 전체 이동·회전으로 설명 안 되는 부분 = 스캔 벽 모양 자체의 오차)
            var sb = new System.Text.StringBuilder();
            foreach (var t in used)
            {
                var r = t.Expected - roomCenter; r.y = 0f;
                var moved = shift + Vector3.Cross(Vector3.up, r) * (yaw * Mathf.Deg2Rad);
                sb.Append($" {t.Name}: {(t.AlongErr - Vector3.Dot(moved, t.Along)) * 100f:F1} cm;");
            }
            MoveRoom(shift, yaw);
            Debug.Log($"[QrCalibration] ROOM SOLVED from {used.Count} QR(s): shift x {shift.x * 100f:F1} cm, z {shift.z * 100f:F1} cm, rotation {yaw:F2} deg. Residuals:{sb}");
        }

        // 방 전체 교정을 새 값으로 (소품마다 지금까지 적용한 양을 기억해 차이만 적용). 모든 벽의 소품에 적용:
        //   수평: 방 전체 이동 + 회전. 예) 화이트보드 벽 QR의 좌우 어긋남 = 직각 벽(시계·문·서랍장 벽)의 앞뒤 어긋남
        //         → 그 벽들의 소품이 앞뒤로 옮겨짐
        //         단, 벽에 붙은 소품의 '자기 벽을 따라' 방향은 그 벽에 잰 QR이 있으면 그 값 그대로(가장 정확)
        //   높이: 모든 소품. 벽에 붙은 소품은 자기 벽 QR의 높이 차이, 그 외(또는 그 벽 QR을 아직 안 쟀으면)는 잰 QR들의 평균.
        //         (기기 드리프트가 나면 스캔 바닥·벽 메시도 함께 어긋나므로, 지금 실제로 보이는 QR이 기준)
        private readonly Dictionary<Transform, Vector3> propOffset = new Dictionary<Transform, Vector3>();
        private readonly Dictionary<Transform, float> propYaw = new Dictionary<Transform, float>();

        private void MoveRoom(Vector3 shift, float yaw)
        {
            float meanHeight = 0f; int nh = 0;
            foreach (var t in targets.Values) if (t.Done && t.Valid) { meanHeight += t.HeightErr; nh++; }
            if (nh > 0) meanHeight /= nh;
            int moved = 0;
            var sb = new System.Text.StringBuilder();
            foreach (var prop in AllProps())
            {
                propOffset.TryGetValue(prop, out var oldOffset);
                propYaw.TryGetValue(prop, out var oldYaw);
                var basePos = prop.position - oldOffset;
                var parent = prop.parent != null ? prop.parent.GetComponent<MRUKAnchor>() : null;
                bool onWall = parent != null && parent.PlaneRect.HasValue && Mathf.Abs(parent.transform.forward.y) < 0.3f;
                Target own = null;
                if (onWall) foreach (var t in targets.Values) if (t.Anchor == parent && t.Done && t.Valid) own = t;

                // 수평: 방 전체 이동 + 회전
                var rel = basePos - roomCenter; rel.y = 0f;
                var offset = shift + Quaternion.AngleAxis(yaw, Vector3.up) * rel - rel;
                offset.y = 0f;
                if (own != null)
                    offset += own.Along * (own.AlongErr - Vector3.Dot(offset, own.Along)); // 자기 벽을 따라서는 자기 QR 값 그대로
                // 높이: 모든 소품 (바닥·책상에 놓인 것 포함). 드리프트가 나면 스캔 바닥·메시도 같이 어긋나므로 QR이 기준
                // 스캔은 한 덩어리로 위아래로 어긋나므로(벽마다 따로 뜨지 않음) 모든 소품에 잰 QR들의 평균을 씀.
                // QR 한 장 값은 인식·줄자 오차(1~2cm)가 섞여 있어 평균이 더 정확함
                offset.y = meanHeight;
                if ((offset - oldOffset).sqrMagnitude < 1e-8f && Mathf.Abs(yaw - oldYaw) < 1e-4f) continue;
                prop.position = basePos + offset;
                if (Mathf.Abs(yaw - oldYaw) > 1e-4f) prop.rotation = Quaternion.AngleAxis(yaw - oldYaw, Vector3.up) * prop.rotation;
                propOffset[prop] = offset;
                propYaw[prop] = yaw;
                moved++;
                sb.Append($" {prop.name} ({offset.x * 100f:F1}, {offset.y * 100f:F1}, {offset.z * 100f:F1} cm);");
            }
            appliedShift = shift;
            appliedYaw = yaw;
            // 스캔 데이터(바닥·책상 높이)도 QR 기준으로: 이후 바닥·책상 높이를 읽는 코드(시작 원, 새로 놓는 물건 등)가 맞춘 높이를 씀
            FloorCorrection.QrHeightShift = meanHeight;
            Debug.Log($"[QrCalibration] Moved {moved} prop(s) with the room correction:{sb}");
        }

        private List<Transform> AllProps()
        {
            var result = new List<Transform>();
            foreach (var room in kit.Rooms)
                foreach (var a in room.Anchors)
                {
                    if (a == null) continue;
                    foreach (Transform child in a.transform)
                        if (IsProp(child.name)) result.Add(child);
                }
            return result;
        }

        private static Bounds BoundsOf(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        // 작은 연립방정식 (가우스 소거)
        private static double[] SolveLinear(double[,] A, double[] b)
        {
            int n = b.Length;
            var m = new double[n, n + 1];
            for (int i = 0; i < n; i++) { for (int j = 0; j < n; j++) m[i, j] = A[i, j]; m[i, n] = b[i]; }
            for (int c = 0; c < n; c++)
            {
                int piv = c;
                for (int r = c + 1; r < n; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[piv, c])) piv = r;
                if (Math.Abs(m[piv, c]) < 1e-12) return null;
                if (piv != c) for (int j = 0; j <= n; j++) { var tmp = m[c, j]; m[c, j] = m[piv, j]; m[piv, j] = tmp; }
                for (int r = 0; r < n; r++)
                {
                    if (r == c) continue;
                    double f = m[r, c] / m[c, c];
                    for (int j = c; j <= n; j++) m[r, j] -= f * m[c, j];
                }
            }
            var x = new double[n];
            for (int i = 0; i < n; i++) x[i] = m[i, n] / m[i, i];
            return x;
        }

        private static bool IsProp(string name) => name.StartsWith("Prop - ") || Array.IndexOf(PropNames, name) >= 0;

        private MRUKAnchor FindAnchor(string uuid)
        {
            if (!Guid.TryParse(uuid, out var g)) return null;
            foreach (var room in kit.Rooms)
                foreach (var a in room.Anchors)
                    if (a != null && a.Anchor.Uuid == g) return a;
            return null;
        }

        // QR 앞(교실 쪽 15cm)에 결과 글자 표시. 가상 화이트보드 앞에 오도록 띄움
        private void SetLabel(Target t, string status, Color color)
        {
            if (!settings.ShowLabels) return;
            if (t.Label == null)
            {
                var go = new GameObject("QR label " + t.Name);
                go.transform.position = t.Expected + t.Normal * 0.15f + Vector3.up * 0.15f;
                var text = go.AddComponent<TextMesh>();
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.font = font;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                text.fontSize = 64;
                text.characterSize = 0.004f;
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                t.Label = text;
            }
            t.Label.text = t.Name + "\n" + status;
            t.Label.color = color;
            t.HideAt = t.Done ? Time.realtimeSinceStartup + (color.g > 0.9f && color.r < 0.5f ? OkLabelSeconds : WarnLabelSeconds) : float.MaxValue;
        }

        private void Stop(string reason)
        {
            stopped = true;
            SetTracking(false);
            foreach (var t in targets.Values)
                if (!t.Done) SetLabel(t, "not seen", new Color(1f, 0.8f, 0.2f));
            foreach (var t in targets.Values) if (t.Label != null) t.HideAt = Mathf.Min(t.HideAt, Time.realtimeSinceStartup + WarnLabelSeconds);
            Debug.Log($"[QrCalibration] QR tracking stopped ({reason}).");
        }
    }
}
