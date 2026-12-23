using Oculus.Interaction;
using Oculus.Interaction.Grab;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace Classroom.Props
{
    // 손으로 집는 단서 종이 (기본 A4). 진짜 천 물리 대신 가볍게 '종이처럼 보이게' 흉내 냅니다.
    //   손에 쥐었을 때: 잡은 지점에서 먼 쪽이 무게로 처지고, 손을 빨리 움직이면 한 박자 늦게 펄럭임.
    //                  종이는 손을 '속도로' 따라가서 벽·서랍을 뚫지 못함(막힌 채 손이 너무 멀어지면 놓침).
    //   놓았을 때: 공기 저항으로 천천히, 좌우로 미끄러지듯 흔들리며 떨어지고 바닥/책상/서랍에 평평하게 놓임.
    //   보관: 서랍 안에 놓인 상태(처음, 또는 열린 서랍 안에 떨어져 멈춘 뒤). 서랍을 따라 움직이고, 닫혀 있으면 잡을 수 없음.
    // 메시·충돌체·Rigidbody·손 잡기(Interaction SDK)는 실행 시 이 스크립트가 직접 만들어 붙입니다.
    // 앞면(로컬 +Y)에 FrontImage가 보이고, 이미지 위쪽 = 로컬 +Z 방향입니다.
    public sealed class CluePaper : MonoBehaviour, ITransformer
    {
        [Header("종이")]
        [Tooltip("가로 x 세로 (m). A4 = 0.21 x 0.297")]
        public Vector2 Size = new Vector2(0.21f, 0.297f);
        public float Thickness = 0.002f;
        [Tooltip("종이 재질 (앞면은 이 재질에 이미지를 입힌 복사본, 뒷면은 그대로 사용)")]
        public Material PaperMaterial;
        [Tooltip("앞면 이미지. 비워 두면 FrontImageResource 경로(Resources 폴더 기준)에서 불러옴")]
        public Texture2D FrontImage;
        public string FrontImageResource;

        [Header("손에 쥐었을 때 휘어짐")]
        [Tooltip("종이가 수평일 때 무게로 처지는 정도")]
        public float Droop = 0.9f;
        [Tooltip("손 움직임(가속)에 끝이 늦게 따라오는 정도")]
        public float MotionLag = 0.05f;
        public float BendStiffness = 90f;
        public float BendDamping = 7f;
        [Tooltip("최대 휘어짐 (끝부분이 최대 몇 m 휘는지 정도의 크기)")]
        public float MaxBend = 1.6f;

        [Header("떨어질 때")]
        [Tooltip("면에 수직인 공기 저항 (클수록 천천히 떨어짐)")]
        public float NormalDrag = 12f;
        [Tooltip("면을 따라 미끄러지는 방향의 저항 (작을수록 옆으로 많이 미끄러짐)")]
        public float GlideDrag = 1.2f;
        [Tooltip("기울어진 종이를 수평으로 되돌리려는 힘 → 좌우로 흔들리며 떨어짐")]
        public float LevelTorque = 25f;
        public float FlutterTorque = 6f;
        public float FlutterFrequency = 1.7f;
        [Tooltip("떨어질 때 바람에 가장자리가 휘는 정도")]
        public float FallCurl = 0.6f;
        [Tooltip("처음 위치보다 이만큼 아래로 떨어지면(바닥을 뚫는 등) 처음 위치로 되돌림 (m)")]
        public float RespawnDrop = 3f;

        const int SegX = 7, SegZ = 10;

        private Rigidbody body;
        private IGrabbable grabbable;
        private HandGrabInteractable handGrab;
        private Mesh mesh;
        private Vector3[] flat, verts;
        private Material frontMat, backMat;

        // 휘어짐 상태: 로컬 높이 = bend * (pivot까지 거리)^2
        private float bend, bendVel;
        private Vector2 pivot;
        private bool held;
        private Vector3 lastPos, lastVel, smoothAccel;
        private float flutterPhase;
        private int contacts;
        private float lastContactTime = -1f;

        // 잡기: 잡은 지점 기준 상대 위치/회전
        private Vector3 offsetPos;
        private Quaternion offsetRot;

        // 보관 상태
        private DrawerSlide restDrawer;
        private Vector3 restLocalPos;
        private Quaternion restLocalRot;

        private Pose home;
        private int respawns;
        private PhysicsHold hold;
        private int suppressGrabUntil;
        private float slowTime;

        public bool IsStored => restDrawer != null;

        private void Awake()
        {
            BuildMesh();
            var col = gameObject.AddComponent<BoxCollider>();
            col.size = new Vector3(Size.x, Thickness, Size.y);

            if (!TryGetComponent(out body)) body = gameObject.AddComponent<Rigidbody>();
            body.mass = 0.005f;
            body.useGravity = true;
            body.linearDamping = 0f;
            body.angularDamping = 0.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            // 실행 중에 붙인 컴포넌트는 Start 전에 Inject 하면 Inspector에서 설정한 것과 같음
            var g = gameObject.AddComponent<Grabbable>();
            g.InjectOptionalRigidbody(body);
            g.InjectOptionalOneGrabTransformer(this);
            g.InjectOptionalTwoGrabTransformer(this);
            g.InjectOptionalThrowWhenUnselected(false);
            g.InjectOptionalKinematicWhileSelected(false); // 잡는 동안에도 물리로 움직여 충돌체에 막힘
            hold = new PhysicsHold(body);
            handGrab = gameObject.AddComponent<HandGrabInteractable>();
            handGrab.InjectRigidbody(body);
            handGrab.InjectOptionalPointableElement(g);
            handGrab.InjectSupportedGrabTypes(GrabTypeFlags.All);

            home = new Pose(transform.position, transform.rotation);
            lastPos = transform.position;
        }

        private void Start()
        {
            ApplyImage();
            // 서랍장처럼 실제 물체(손·의자 등) 뒤로 가려지게 — 안 하면 서랍장만 가려지고 안의 종이가 비쳐 보임
            Classroom.SpaceTools.PropOcclusion.Apply(gameObject);
        }

        public void ApplyImage()
        {
            var image = FrontImage;
            if (image == null && !string.IsNullOrEmpty(FrontImageResource))
                image = Resources.Load<Texture2D>(FrontImageResource);
            if (image == null)
            {
                if (!string.IsNullOrEmpty(FrontImageResource))
                    Debug.Log($"[CluePaper] {name}: no image at Resources/{FrontImageResource} yet; showing blank paper.", this);
                return;
            }
            image.anisoLevel = Mathf.Max(image.anisoLevel, 4); // 비스듬히 볼 때 글씨가 덜 뭉개짐
            if (frontMat.HasProperty("_BaseMap")) frontMat.SetTexture("_BaseMap", image);
            frontMat.mainTexture = image;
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
            body.UnlockKinematic();
            if (handGrab != null) handGrab.enabled = true;
        }

        // ---------- 손 잡기 (Grabbable Transformer) ----------
        public void Initialize(IGrabbable g) => grabbable = g;

        // 손으로 잡을 때마다 알림 (예: 맨 위 서랍 단서를 처음 잡으면 대사 재생 — ClueVoiceLines)
        public static event System.Action<CluePaper> Grabbed;

        public void BeginTransform()
        {
            Grabbed?.Invoke(this);
            ReleaseFromDrawer();
            if (!body.useGravity) { body.useGravity = true; respawns = 0; }
            held = true;
            hold.Begin();
            var g = grabbable.GrabPoints[0];
            var inv = Quaternion.Inverse(g.rotation);
            offsetPos = inv * (transform.position - g.position);
            offsetRot = inv * transform.rotation;
            // 잡은 지점(종이 위 로컬 좌표)을 휘어짐 기준점으로
            var local = transform.InverseTransformPoint(g.position);
            pivot = new Vector2(Mathf.Clamp(local.x, -Size.x / 2, Size.x / 2), Mathf.Clamp(local.z, -Size.y / 2, Size.y / 2));
        }

        public void UpdateTransform()
        {
            var g = grabbable.GrabPoints[0];
            hold.SetTarget(g.position + g.rotation * offsetPos, g.rotation * offsetRot); // FixedUpdate에서 속도로 따라감
        }

        public void EndTransform()
        {
            held = false;
            hold.End(); // 손을 따라가던 속도를 조금 이어받아 자연스럽게 떨어짐
        }

        // 물체는 막혔는데 손만 멀리 가 버린 경우: 손에서 놓침
        private void ForceRelease()
        {
            suppressGrabUntil = Time.frameCount + 2;
            if (handGrab != null) handGrab.enabled = false; // 잡기가 취소되며 EndTransform 호출됨
            held = false;
            hold.End();
        }

        // ---------- 떨어질 때 공기 저항 ----------
        private void FixedUpdate()
        {
            if (hold.Active)
            {
                if (!hold.Step(Time.fixedDeltaTime)) ForceRelease();
                return;
            }
            if (body.isKinematic) return;
            if (body.IsSleeping()) respawns = 0;
            if (transform.position.y < home.position.y - RespawnDrop) { Respawn(); return; }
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
            if (!body.useGravity || Grounded) return;

            var n = transform.up;
            var v = body.linearVelocity;
            var vn = Vector3.Dot(v, n);
            // 면에 수직인 방향은 강하게, 면을 따라서는 약하게 저항 → 기울면 옆으로 미끄러지며 떨어짐
            body.AddForce(-NormalDrag * vn * n - GlideDrag * (v - vn * n), ForceMode.Acceleration);
            // 앞면·뒷면 중 위를 보는 쪽을 수평으로 되돌림 + 주기적으로 흔들림
            var faceUp = Vector3.Dot(n, Vector3.up) >= 0f ? n : -n;
            var level = Vector3.Cross(faceUp, Vector3.up) * LevelTorque;
            flutterPhase += Time.fixedDeltaTime * FlutterFrequency * Mathf.PI * 2f;
            var side = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
            var flutter = side * (Mathf.Sin(flutterPhase) * FlutterTorque * Mathf.Clamp01(v.magnitude * 2f));
            body.AddTorque(level + flutter - body.angularVelocity * 3f, ForceMode.Acceleration);
        }

        private bool Grounded => contacts > 0 || Time.time - lastContactTime < 0.1f;
        private void OnCollisionEnter(Collision c) { contacts++; lastContactTime = Time.time; }
        private void OnCollisionStay(Collision c) => lastContactTime = Time.time;
        private void OnCollisionExit(Collision c) => contacts = Mathf.Max(0, contacts - 1);

        private void Respawn()
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = home.position;
            body.rotation = home.rotation;
            if (++respawns >= 3)
            {
                body.useGravity = false; // 받쳐 줄 바닥이 없으면 그 자리에 멈춤 (집었다 놓으면 다시 떨어짐)
                Debug.LogWarning($"[CluePaper] {name}: no surface under its start position; holding it in place.", this);
            }
        }

        // ---------- 휘어짐 (메시 변형) ----------
        private void LateUpdate()
        {
            if (restDrawer != null)
            {
                var t = restDrawer.transform;
                transform.SetPositionAndRotation(t.TransformPoint(restLocalPos), t.rotation * restLocalRot);
                if (handGrab != null) handGrab.enabled = !restDrawer.IsClosed && Time.frameCount > suppressGrabUntil;
            }
            else if (handGrab != null && !hold.Active)
                handGrab.enabled = Time.frameCount > suppressGrabUntil && !DrawerSlide.IsInsideClosedDrawer(transform.position);

            var dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var vel = (transform.position - lastPos) / dt;
            smoothAccel = Vector3.Lerp(smoothAccel, (vel - lastVel) / dt, 0.3f);
            lastPos = transform.position;
            lastVel = vel;

            var up = transform.up;
            float target;
            if (held)
            {
                // 무게로 처짐(수평일수록 큼) + 손 가속의 반대쪽으로 늦게 따라옴
                target = Droop * -up.y - MotionLag * Vector3.Dot(smoothAccel, up);
            }
            else if (restDrawer == null && !body.isKinematic && !Grounded && body.useGravity)
            {
                // 떨어지는 중: 바람에 가장자리가 진행 반대쪽으로 휘고, 조금씩 출렁임
                pivot = Vector2.zero;
                target = -FallCurl * Vector3.Dot(body.linearVelocity, up) + 0.15f * Mathf.Sin(flutterPhase * 1.3f);
            }
            else target = 0f; // 놓여 있을 때는 평평하게

            target = Mathf.Clamp(target, -MaxBend, MaxBend);
            bendVel += (BendStiffness * (target - bend) - BendDamping * bendVel) * dt;
            bend = Mathf.Clamp(bend + bendVel * dt, -MaxBend, MaxBend);
            if (Mathf.Abs(bend) < 1e-4f && Mathf.Abs(bendVel) < 1e-3f) { if (bend != 0f) { bend = 0f; bendVel = 0f; Deform(); } return; }
            Deform();
        }

        private void Deform()
        {
            var n = flat.Length / 2;
            for (int i = 0; i < n; i++)
            {
                var p = flat[i];
                var dx = p.x - pivot.x; var dz = p.z - pivot.y;
                var h = bend * (dx * dx + dz * dz);
                verts[i] = new Vector3(p.x, h, p.z);
                verts[i + n] = verts[i];
            }
            mesh.vertices = verts;
            mesh.RecalculateNormals(); // 앞면/뒷면은 감는 방향이 반대라 각자 올바른 법선이 나옴
        }

        private void BuildMesh()
        {
            int nx = SegX + 1, nz = SegZ + 1, n = nx * nz;
            flat = new Vector3[n * 2];
            var uv = new Vector2[n * 2];
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    float u = (float)i / SegX, v = (float)j / SegZ;
                    var p = new Vector3((u - 0.5f) * Size.x, 0f, (v - 0.5f) * Size.y);
                    flat[j * nx + i] = p; uv[j * nx + i] = new Vector2(u, v);
                    flat[n + j * nx + i] = p; uv[n + j * nx + i] = new Vector2(1f - u, v); // 뒷면은 좌우 반전
                }
            var front = new int[SegX * SegZ * 6];
            var back = new int[SegX * SegZ * 6];
            int k = 0;
            for (int j = 0; j < SegZ; j++)
                for (int i = 0; i < SegX; i++)
                {
                    int a = j * nx + i, b = a + nx, c = a + 1, d = b + 1;
                    // 위(+Y)에서 볼 때 시계 방향 = 앞면
                    front[k] = a; front[k + 1] = b; front[k + 2] = c;
                    front[k + 3] = b; front[k + 4] = d; front[k + 5] = c;
                    back[k] = n + a; back[k + 1] = n + c; back[k + 2] = n + b;
                    back[k + 3] = n + b; back[k + 4] = n + c; back[k + 5] = n + d;
                    k += 6;
                }
            verts = (Vector3[])flat.Clone();
            mesh = new Mesh { name = "CluePaper" };
            mesh.MarkDynamic();
            mesh.vertices = verts;
            mesh.uv = uv;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(front, 0);
            mesh.SetTriangles(back, 1);
            mesh.RecalculateNormals();
            // 휘어져도 화면 밖으로 잘리지 않도록 넉넉한 범위
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(Size.x, Mathf.Max(Size.x, Size.y), Size.y) * 1.2f);

            if (!TryGetComponent<MeshFilter>(out var mf)) mf = gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            if (!TryGetComponent<MeshRenderer>(out var mr)) mr = gameObject.AddComponent<MeshRenderer>();
            frontMat = PaperMaterial != null ? new Material(PaperMaterial) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            backMat = PaperMaterial != null ? PaperMaterial : frontMat;
            mr.sharedMaterials = new[] { frontMat, backMat };
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (frontMat != null && frontMat != PaperMaterial) Destroy(frontMat);
        }
    }
}
