using Oculus.Interaction;
using Oculus.Interaction.Grab;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace Classroom.Props
{
    // 손으로 집어 돌려 볼 수 있는 단단한 단서 물건 (예: 공책). 종이처럼 휘지는 않습니다.
    //   손에 쥐었을 때: 손을 '속도로' 따라가서 벽·서랍을 뚫지 못함(막힌 채 손이 너무 멀어지면 놓침).
    //   놓았을 때: 중력으로 떨어져 바닥/책상/서랍에 놓임. 열린 서랍 안에 멈추면 그 서랍에 보관됨.
    //   보관: 서랍을 따라 움직이고, 서랍이 닫혀 있으면 잡을 수 없음.
    // 덧씌움 이미지(Overlays): 투명 PNG를 표지·뒷면 위에 덮어 원래 색 위에 글씨·무늬만 보이게 함.
    //   Image가 비어 있으면 ImageResource(Resources 폴더 기준)에서 불러오고, 둘 다 없으면 그 덮개는 숨김.
    // 충돌체(BoxCollider 등)는 프리팹에 직접 두고, Rigidbody와 손 잡기(Interaction SDK)는 실행 시 붙입니다.
    public sealed class ClueProp : MonoBehaviour, ITransformer
    {
        [System.Serializable]
        public sealed class Overlay
        {
            public Renderer Target;
            public Texture2D Image;
            public string ImageResource;
        }

        public Overlay[] Overlays;
        public float Mass = 0.2f;
        [Tooltip("처음 위치보다 이만큼 아래로 떨어지면(바닥을 뚫는 등) 처음 위치로 되돌림 (m)")]
        public float RespawnDrop = 3f;

        private Rigidbody body;
        private IGrabbable grabbable;
        private HandGrabInteractable handGrab;
        private PhysicsHold hold;
        private Vector3 offsetPos;
        private Quaternion offsetRot;
        private DrawerSlide restDrawer;
        private Vector3 restLocalPos;
        private Quaternion restLocalRot;
        private Pose home;
        private int respawns;
        private int suppressGrabUntil;
        private float slowTime;
        private readonly System.Collections.Generic.List<Material> created = new System.Collections.Generic.List<Material>();

        public bool IsStored => restDrawer != null;

        private void Awake()
        {
            if (!TryGetComponent(out body)) body = gameObject.AddComponent<Rigidbody>();
            body.mass = Mass;
            body.useGravity = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            hold = new PhysicsHold(body);

            // 실행 중에 붙인 컴포넌트는 Start 전에 Inject 하면 Inspector에서 설정한 것과 같음
            var g = gameObject.AddComponent<Grabbable>();
            g.InjectOptionalRigidbody(body);
            g.InjectOptionalOneGrabTransformer(this);
            g.InjectOptionalTwoGrabTransformer(this);
            g.InjectOptionalThrowWhenUnselected(false);
            g.InjectOptionalKinematicWhileSelected(false); // 잡는 동안에도 물리로 움직여 충돌체에 막힘
            handGrab = gameObject.AddComponent<HandGrabInteractable>();
            handGrab.InjectRigidbody(body);
            handGrab.InjectOptionalPointableElement(g);
            handGrab.InjectSupportedGrabTypes(GrabTypeFlags.All);

            home = new Pose(transform.position, transform.rotation);
        }

        private void Start()
        {
            ApplyOverlays();
            // 서랍장처럼 실제 물체(손·의자 등) 뒤로 가려지게 — 안 하면 서랍장만 가려지고 안의 공책이 비쳐 보임
            Classroom.SpaceTools.PropOcclusion.Apply(gameObject);
        }

        public void ApplyOverlays()
        {
            if (Overlays == null) return;
            foreach (var o in Overlays)
            {
                if (o == null || o.Target == null) continue;
                var image = o.Image;
                if (image == null && !string.IsNullOrEmpty(o.ImageResource)) image = Resources.Load<Texture2D>(o.ImageResource);
                o.Target.enabled = image != null; // 이미지가 없으면 덮개를 숨겨 원래 표지가 그대로 보이게
                if (image == null)
                {
                    if (!string.IsNullOrEmpty(o.ImageResource))
                        Debug.Log($"[ClueProp] {name}: no image at Resources/{o.ImageResource} yet; overlay hidden.", this);
                    continue;
                }
                image.anisoLevel = Mathf.Max(image.anisoLevel, 4);
                var m = o.Target.material; // 이 물체 전용 복사본
                created.Add(m);
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", image);
                m.mainTexture = image;
            }
        }

        // 현재 위치 그대로 서랍 안에 보관: 잡기 전까지 서랍과 함께 움직임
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
        }

        // ---------- 손 잡기 (Grabbable Transformer) ----------
        public void Initialize(IGrabbable g) => grabbable = g;

        public void BeginTransform()
        {
            ReleaseFromDrawer();
            respawns = 0;
            var g = grabbable.GrabPoints[0];
            var inv = Quaternion.Inverse(g.rotation);
            offsetPos = inv * (transform.position - g.position);
            offsetRot = inv * transform.rotation;
            hold.Begin();
        }

        public void UpdateTransform()
        {
            var g = grabbable.GrabPoints[0];
            hold.SetTarget(g.position + g.rotation * offsetPos, g.rotation * offsetRot); // FixedUpdate에서 속도로 따라감
        }

        public void EndTransform() => hold.End();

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
                    if (drawer != null) StoreIn(drawer);
                }
            }
            else slowTime = 0f;
        }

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
        }

        private void Respawn()
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = home.position;
            body.rotation = home.rotation;
            if (++respawns >= 3)
            {
                body.useGravity = false; // 받쳐 줄 바닥이 없으면 그 자리에 멈춤 (집었다 놓으면 다시 떨어짐)
                Debug.LogWarning($"[ClueProp] {name}: no surface under its start position; holding it in place.", this);
            }
        }

        private void OnDestroy()
        {
            foreach (var m in created)
                if (m != null) Destroy(m);
        }
    }
}
