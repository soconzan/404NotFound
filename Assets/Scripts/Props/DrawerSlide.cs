using Oculus.Interaction;
using UnityEngine;

namespace Classroom.Props
{
    // 서랍(shelf_N)을 손잡이를 잡고 당긴 만큼 앞(-Z)으로 빼거나 밀어 넣습니다.
    // Grabbable의 One/Two Grab Transformer로 연결됩니다. 연결된 자물쇠가 풀려 있을 때만 움직입니다.
    public sealed class DrawerSlide : MonoBehaviour, ITransformer
    {
        public DrawerLock Lock;
        [Tooltip("최대로 열리는 거리 (서랍장 로컬 단위, 서랍장 크기에 비례)")]
        public float MaxOpen = 0.5f;

        [Header("효과음 (3D 공간 음향, 비워 두면 소리 없음)")]
        [Tooltip("닫힌 서랍을 당겨 열기 시작할 때")]
        public AudioClip OpenSound;
        [Tooltip("서랍이 끝까지 들어가 닫히는 순간")]
        public AudioClip CloseSound;
        [Range(0f, 1f)] public float SoundVolume = 1f;
        [Range(0f, 20f)] public float SoundGainBoostDb = 9.5f; // 6dB 보정 + 1.5배(+3.5dB)
        public float SoundMinDistance = 0.3f;
        public float SoundMaxDistance = 4f;
        [Tooltip("이만큼(서랍장 로컬 단위) 열려야 '열림' 소리, 다시 이보다 많이 열렸다가 닫혀야 '닫힘' 소리 (손 떨림으로 반복 재생 방지)")]
        public float SoundThreshold = 0.03f;
        private AudioSource sfx;
        private bool soundOpen; // 마지막으로 낸 소리가 '열림'이면 true

        private IGrabbable grabbable;
        private Vector3 closedLocal;
        private bool hasClosed;
        private float offset, startOffset, startGrabZ;

        public bool IsClosed => offset < 0.01f;
        private bool Unlocked => Lock == null || Lock.IsUnlocked;

        // 켜져 있는 모든 서랍 (열쇠·종이가 어느 서랍 안에 있는지 찾을 때 사용)
        public static readonly System.Collections.Generic.List<DrawerSlide> All = new System.Collections.Generic.List<DrawerSlide>();
        private Bounds localBounds;
        private bool hasBounds;

        private void Awake()
        {
            CaptureClosed();
            if (OpenSound != null || CloseSound != null)
                sfx = SpatialAudio.Create(gameObject, SoundVolume, SoundMinDistance, SoundMaxDistance, SoundGainBoostDb);
            if (TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
            {
                localBounds = mf.sharedMesh.bounds;
                hasBounds = true;
            }
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        // 월드 위치가 이 서랍 상자(메시 범위) 안에 있는지
        public bool Contains(Vector3 world)
        {
            return hasBounds && localBounds.Contains(transform.InverseTransformPoint(world));
        }

        public static DrawerSlide FindContaining(Vector3 world)
        {
            foreach (var d in All)
                if (d != null && d.Contains(world)) return d;
            return null;
        }

        // 닫힌 서랍 안 = 손이 앞판을 뚫어야만 닿는 곳
        public static bool IsInsideClosedDrawer(Vector3 world)
        {
            foreach (var d in All)
                if (d != null && d.IsClosed && d.Contains(world)) return true;
            return false;
        }

        private void CaptureClosed()
        {
            if (hasClosed) return;
            closedLocal = transform.localPosition;
            hasClosed = true;
        }

        public void Initialize(IGrabbable g) { grabbable = g; CaptureClosed(); }

        public void BeginTransform()
        {
            startOffset = offset;
            startGrabZ = GrabLocalZ();
        }

        public void UpdateTransform()
        {
            var pulled = startGrabZ - GrabLocalZ(); // 앞(-Z)으로 당긴 거리
            offset = Mathf.Clamp(startOffset + pulled, 0f, Unlocked ? MaxOpen : 0f);
            transform.localPosition = closedLocal + Vector3.back * offset;
            UpdateSound();
        }

        private void UpdateSound()
        {
            if (sfx == null) return;
            if (!soundOpen && offset > SoundThreshold) { soundOpen = true; Play(OpenSound); }
            else if (soundOpen && offset <= 0.001f) { soundOpen = false; Play(CloseSound); }
        }

        private void Play(AudioClip clip)
        {
            if (clip == null) return;
            sfx.Stop(); // 열림 소리가 아직 나는 중에 닫으면 끊고 닫힘 소리
            sfx.PlayOneShot(clip);
        }

        public void EndTransform() { }

        private float GrabLocalZ()
        {
            var parent = transform.parent;
            var p = grabbable.GrabPoints[0].position;
            return parent != null ? parent.InverseTransformPoint(p).z : p.z;
        }
    }
}
