using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace Classroom.Props
{
    // 손으로 집는 서랍 열쇠. 프리팹 원점 = 날 끝, 로컬 +Z = 꽂히는 방향, 로컬 +Y = 날의 넓은 방향.
    // Grabbable의 Transformer로 연결되어 세 가지 상태를 처리합니다.
    //   자유: 손을 '속도로' 따라가서 벽·서랍·가구를 뚫지 못함(막힌 채 손이 너무 멀어지면 놓침).
    //         놓으면 중력으로 떨어져 바닥/책상/서랍장 위에 놓임. 열린 서랍 안에 멈추면 그 서랍에 보관됨.
    //         자물쇠 가까이(LockZone)에서는 정확히 맞출 수 있도록 손을 그대로 따라가고, 맞는 자물쇠 앞에서 방향을 맞춰 밀면 꽂힘.
    //   꽂힘: 자물쇠 축으로만 돌아감(정면에서 볼 때 시계 방향 0~90도). 90도 = 잠금 해제.
    //         열쇠는 자물쇠(서랍)를 따라 움직이고 빠지지 않음.
    //   0도로 되돌린 상태(서랍이 닫혀 있어야 가능)에서 뒤로 당기면 빠짐.
    //   보관: 서랍 안에 놓인 상태. 잡기 전까지 서랍을 따라 움직이고,
    //         서랍이 닫혀 있는 동안은 잡을 수 없음(앞판 너머로 잡히지 않도록).
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DrawerKey : MonoBehaviour, ITransformer
    {
        public KeyColor KeyId;
        [Tooltip("꽂혔을 때 자물쇠 안으로 들어가는 날 길이 (월드 m)")]
        public float BladeLength = 0.03f;
        [Tooltip("0도 상태에서 이만큼 뒤로 당기면 빠짐 (월드 m)")]
        public float PullOutDistance = 0.025f;
        [Tooltip("처음 위치보다 이만큼 아래로 떨어지면(바닥을 뚫는 등) 처음 위치로 되돌림 (m)")]
        public float RespawnDrop = 3f;
        [Tooltip("자물쇠 앞면에서 이 거리(m) 안에서는 충돌 없이 손을 그대로 따라감 (꽂기 쉽게)")]
        public float LockZone = 0.08f;

        [Header("효과음 (3D 공간 음향)")]
        [Tooltip("자물쇠에 꽂힐 때")]
        public AudioClip InsertSound;
        [Tooltip("맞는 열쇠를 돌려 잠금이 풀릴 때")]
        public AudioClip UnlockSound;
        [Tooltip("손으로 집을 때 (꽂힌 열쇠를 돌리려고 잡을 때는 제외)")]
        public AudioClip GrabSound;
        [Tooltip("놓은 열쇠가 바닥·책상·서랍 등에 부딪힐 때 (부딪힌 세기에 따라 크기가 달라짐)")]
        public AudioClip DropSound;
        [Tooltip("이 속도(m/s)보다 약하게 부딪히면 소리 없음")]
        public float DropMinSpeed = 0.3f;
        [Tooltip("이 속도(m/s) 이상이면 최대 크기")]
        public float DropFullSpeed = 2.5f;
        [Tooltip("떨어짐 소리만 추가로 키우는 양(dB). Meta XR Audio 보정은 SoundGainBoostDb와 합쳐 최대 20dB까지 적용됨")]
        [Range(0f, 12f)] public float DropExtraGainDb = 8f; // 12 + 8 = 20dB(최대). 나머지는 소리 파일 자체를 키움
        private float lastDropSound = -1f;
        private AudioSource dropSfx;
        [Range(0f, 1f)] public float SoundVolume = 1f;
        [Range(0f, 20f)] public float SoundGainBoostDb = 12f; // +6dB 보정 + 2배(+6dB)
        public float SoundMinDistance = 0.3f;
        public float SoundMaxDistance = 4f;
        private AudioSource sfx;

        private IGrabbable grabbable;
        private Rigidbody body;
        private DrawerLock inserted;
        private float rollSign = 1f;
        private Pose home;
        // 처음 위치를 부모(서랍장) 기준으로 기억 → 바닥·벽 맞춤, QR 교정으로 서랍장이 옮겨져도 되돌아갈 위치가 같이 따라감
        private Transform homeParent;
        private Vector3 homeLocalPos;
        private Quaternion homeLocalRot;
        private Pose Home => homeParent != null
            ? new Pose(homeParent.TransformPoint(homeLocalPos), homeParent.rotation * homeLocalRot)
            : home;
        private HandGrabInteractable handGrab;
        // 보관 상태: 서랍 기준 상대 위치/회전
        private DrawerSlide restDrawer;
        private Vector3 restLocalPos;
        private Quaternion restLocalRot;

        // 자유 상태: 잡은 지점 기준 상대 위치/회전
        private Vector3 offsetPos;
        private Quaternion offsetRot;
        // 꽂힘 상태: 돌리기 시작할 때의 손 회전/위치와 각도
        private Quaternion refGrabRot;
        private Vector3 refGrabPos;
        private float refAngle;

        private PhysicsHold hold;
        private bool nearLock;           // 자물쇠 근처에서 Kinematic으로 고정 중
        private int suppressGrabUntil;   // 손에서 강제로 놓친 직후 잠깐 잡기 막음
        private float slowTime;

        public bool IsInserted => inserted != null;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            handGrab = GetComponent<HandGrabInteractable>();
            if (InsertSound != null || UnlockSound != null || GrabSound != null || DropSound != null)
                sfx = SpatialAudio.Create(gameObject, SoundVolume, SoundMinDistance, SoundMaxDistance, SoundGainBoostDb);
            if (DropSound != null)
            {
                // 한 오브젝트에 Meta XR Audio 소스를 두 개 붙일 수 없어 자식 오브젝트에 따로 만듦
                var child = new GameObject("DropSound");
                child.transform.SetParent(transform, false);
                dropSfx = SpatialAudio.Create(child, SoundVolume, SoundMinDistance, SoundMaxDistance, SoundGainBoostDb + DropExtraGainDb);
            }
            home = new Pose(transform.position, transform.rotation);
            hold = new PhysicsHold(body);
            // 잡는 동안 Kinematic으로 바꾸지 않음 → 물리로 손을 따라가며 충돌체에 막힘
            if (TryGetComponent<Grabbable>(out var gb)) gb.InjectOptionalKinematicWhileSelected(false);
        }

        public bool IsStored => restDrawer != null;

        // 서랍장처럼 실제 물체(손·의자 등) 뒤로 가려지게 — 안 하면 서랍 안 열쇠가 손·의자 너머로 비쳐 보임
        // 바닥에 놓인 열쇠는 두께가 수 mm라 실제 바닥의 깊이 측정 오차(1~2cm)에 가려짐 → 3cm 앞으로 보고 판정
        public float OcclusionDepthBias = 0.03f;
        private void Start()
        {
            Classroom.SpaceTools.PropOcclusion.Apply(gameObject, OcclusionDepthBias);
            // Awake는 소품이 생성된 직후(배치 위치를 정하기 전)라, 처음 위치는 배치가 끝난 첫 프레임에 기억
            ResetHome();
        }

        // 지금 위치(지금 부모 기준)를 처음 위치로 다시 기억. 다른 곳(예: 서류가방 안)으로 옮긴 뒤 호출
        public void ResetHome()
        {
            ReleaseFromDrawer();
            home = new Pose(transform.position, transform.rotation);
            homeParent = transform.parent;
            if (homeParent != null)
            {
                homeLocalPos = homeParent.InverseTransformPoint(transform.position);
                homeLocalRot = Quaternion.Inverse(homeParent.rotation) * transform.rotation;
            }
        }

        // 현재 위치 그대로 서랍 안에 보관: 처음 잡을 때까지 서랍과 함께 움직임
        public void StoreIn(DrawerSlide drawer)
        {
            if (drawer == null) return;
            restDrawer = drawer;
            var t = drawer.transform;
            restLocalPos = t.InverseTransformPoint(transform.position);
            restLocalRot = Quaternion.Inverse(t.rotation) * transform.rotation;
            body.LockKinematic();
        }

        private void ReleaseFromDrawer()
        {
            if (restDrawer == null) return;
            restDrawer = null;
            body.UnlockKinematic(); // 잡고 있는 동안은 Grabbable이, 놓은 뒤에는 중력이 적용됨
            if (handGrab != null) handGrab.enabled = true;
        }

        public void Initialize(IGrabbable g) => grabbable = g;

        public void BeginTransform()
        {
            ReleaseFromDrawer();
            respawns = 0;
            if (inserted != null) BeginTurn();
            else { BeginFree(); hold.Begin(); Play(GrabSound); }
        }

        public void UpdateTransform()
        {
            var g = grabbable.GrabPoints[0];
            if (inserted == null)
            {
                var targetPos = g.position + g.rotation * offsetPos;
                var targetRot = g.rotation * offsetRot;
                if (!NearAnyLock(targetPos))
                {
                    if (nearLock) { nearLock = false; body.UnlockKinematic(); }
                    hold.SetTarget(targetPos, targetRot); // FixedUpdate에서 속도로 따라감
                    return;
                }
                // 자물쇠 근처: 충돌 없이 손을 그대로 따라가며 꽂기 판정
                if (!nearLock) { nearLock = true; body.LockKinematic(); }
                transform.SetPositionAndRotation(targetPos, targetRot);
                foreach (var l in DrawerLock.All)
                {
                    if (!l.TryCapture(this, out rollSign)) continue;
                    Insert(l);
                    BeginTurn();
                    break;
                }
                return;
            }

            var angle = refAngle + TwistDegrees(g.rotation * Quaternion.Inverse(refGrabRot), TurnAxis);
            var min = inserted.CanTurnBack ? 0f : 90f;
            angle = Mathf.Clamp(angle, min, 90f);
            ApplyInsertedPose(angle);

            // 0도로 되돌린 상태에서 뒤로 당기면 빼냄
            var pulled = Vector3.Dot(g.position - refGrabPos, inserted.Outward);
            if (angle <= 3f && pulled > PullOutDistance)
            {
                Remove();
                BeginFree();
                hold.Begin();
            }
        }

        public void EndTransform()
        {
            if (nearLock) { nearLock = false; body.UnlockKinematic(); }
            if (inserted == null) { hold.End(); return; } // 자유 상태: 중력으로 떨어짐
            // 손을 놓으면 가까운 쪽(0도 또는 90도)으로 맞춤
            var snapped = inserted.Angle >= 45f || !inserted.CanTurnBack ? 90f : 0f;
            ApplyInsertedPose(snapped);
        }

        // 꽂혀 있는 동안은 매 프레임 자물쇠 위치에 맞춰 서랍과 함께 움직임
        private void LateUpdate()
        {
            if (inserted != null) ApplyInsertedPose(inserted.Angle);
            else if (restDrawer != null)
            {
                var t = restDrawer.transform;
                transform.SetPositionAndRotation(t.TransformPoint(restLocalPos), t.rotation * restLocalRot);
                if (handGrab != null) handGrab.enabled = !restDrawer.IsClosed && Time.frameCount > suppressGrabUntil;
            }
            else if (handGrab != null && !hold.Active)
                handGrab.enabled = Time.frameCount > suppressGrabUntil && !DrawerSlide.IsInsideClosedDrawer(transform.position);
        }

        private bool NearAnyLock(Vector3 tip)
        {
            foreach (var l in DrawerLock.All)
                if (l != null && (tip - l.FrontPoint).sqrMagnitude < LockZone * LockZone) return true;
            return false;
        }

        // 물체는 막혔는데 손만 멀리 가 버린 경우: 손에서 놓침
        private void ForceRelease()
        {
            suppressGrabUntil = Time.frameCount + 2;
            if (handGrab != null) handGrab.enabled = false; // 잡기가 취소되며 EndTransform 호출됨
            hold.End();
        }

        private void FixedUpdate()
        {
            if (hold.Active)
            {
                if (!hold.Step(Time.fixedDeltaTime)) ForceRelease();
                return;
            }
            if (inserted != null || body.isKinematic) return;
            if (body.IsSleeping()) respawns = 0; // 어딘가에 안착하면 횟수 초기화
            // 열린 서랍 안에 놓여 멈추면 그 서랍에 보관 → 서랍과 함께 움직이고, 닫히면 잡을 수 없음
            if (body.linearVelocity.sqrMagnitude < 0.0004f)
            {
                slowTime += Time.fixedDeltaTime;
                if (slowTime > 0.3f)
                {
                    slowTime = 0f;
                    var drawer = DrawerSlide.FindContaining(body.position);
                    if (drawer != null) { StoreIn(drawer); return; }
                }
            }
            else slowTime = 0f;
            var start = Home;
            if (transform.position.y < start.position.y - RespawnDrop)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.position = start.position;
                body.rotation = start.rotation;
                // 처음 위치 아래에 받쳐 줄 바닥이 없으면 무한히 떨어졌다 돌아오므로, 몇 번 반복되면 그 자리에 고정
                if (++respawns >= 3)
                {
                    body.useGravity = false; // Kinematic 대신 중력만 꺼서, 손으로 집었다 놓으면 다시 떨어지게 함
                    Debug.LogWarning($"[DrawerKey] {name}: no surface under its start position; holding it in place.", this);
                }
            }
        }

        private int respawns;

        private void Insert(DrawerLock l)
        {
            inserted = l;
            hold.End();
            if (nearLock) nearLock = false; // 이미 Kinematic 고정 중 → 그대로 꽂힘 상태로 넘김
            else body.LockKinematic(); // 손을 놓아도 꽂힌 채 고정
            ApplyInsertedPose(0f);
            Play(InsertSound);
        }

        private void Play(AudioClip clip, float volume = 1f)
        {
            if (sfx != null && clip != null) sfx.PlayOneShot(clip, volume);
        }

        // 놓은 열쇠가 어딘가에 부딪힐 때: 세게 부딪힐수록 크게
        private void OnCollisionEnter(Collision c)
        {
            if (DropSound == null || hold.Active || inserted != null || restDrawer != null) return;
            if (Time.timeSinceLevelLoad < 1f || Time.time - lastDropSound < 0.12f) return; // 시작 직후 자리 잡을 때·연속 튕김은 무시
            var speed = c.relativeVelocity.magnitude;
            if (speed < DropMinSpeed) return;
            lastDropSound = Time.time;
            var vol = Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(DropMinSpeed, DropFullSpeed, speed));
            if (dropSfx != null) dropSfx.PlayOneShot(DropSound, vol);
            else Play(DropSound, vol);
        }

        private void Remove()
        {
            if (inserted == null) return;
            inserted.Release(this);
            inserted = null;
            body.UnlockKinematic();
        }

        private Vector3 TurnAxis => inserted.Outward; // 정면에서 볼 때 시계 방향이 + 방향

        private void BeginFree()
        {
            var g = grabbable.GrabPoints[0];
            var inv = Quaternion.Inverse(g.rotation);
            offsetPos = inv * (transform.position - g.position);
            offsetRot = inv * transform.rotation;
        }

        private void BeginTurn()
        {
            var g = grabbable.GrabPoints[0];
            refGrabRot = g.rotation;
            refGrabPos = g.position;
            refAngle = inserted.Angle;
        }

        private void ApplyInsertedPose(float angle)
        {
            var baseRot = Quaternion.LookRotation(-inserted.Outward, inserted.SlotUp * rollSign);
            transform.SetPositionAndRotation(inserted.InsertedTip(BladeLength), Quaternion.AngleAxis(angle, TurnAxis) * baseRot);
            var wasUnlocked = inserted.IsUnlocked;
            inserted.SetAngle(angle);
            if (!wasUnlocked && inserted.IsUnlocked) Play(UnlockSound); // 잠금이 풀리는 순간 한 번
        }

        // 회전 delta 중 axis 축을 도는 성분(twist)의 각도(도, -180~180)
        private static float TwistDegrees(Quaternion delta, Vector3 axis)
        {
            var v = new Vector3(delta.x, delta.y, delta.z);
            var a = 2f * Mathf.Atan2(Vector3.Dot(v, axis), delta.w) * Mathf.Rad2Deg;
            return Mathf.DeltaAngle(0f, a);
        }

        private void OnDisable() => Remove();
    }
}
