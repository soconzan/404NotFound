using UnityEngine;
namespace Classroom.SpaceTools
{
    // 사용자(헤드셋 카메라)나 Rigidbody 달린 콜라이더가 트리거 영역에 들어오면 문을 열고, 나가면 닫습니다.
    // 문은 한 방향(OpenTowardPositiveZ: holder +z = 기준 방 쪽)으로만 열립니다. 다른 스크립트/UI에서 Open/Close/Toggle 호출도 가능합니다.
    public sealed class DoorOpener : MonoBehaviour
    {
        public Transform Leaf;
        public BoxCollider Zone;
        public float OpenAngle = 90f;
        public float Speed = 120f;
        public bool OpenOnApproach = true;
        public bool OpenTowardPositiveZ = true;

        private Quaternion closed;
        private float angle, target;
        private float plusTowardPositiveZ = 1f; // +각도 회전 시 문짝이 holder +z 쪽으로 가면 1
        private int overlapCount;
        private bool manualOpen;
        private Transform viewer;

        public bool IsOpen => Mathf.Abs(target) > 0.01f;

        // Start: 런타임 AddComponent 직후(Awake)에는 Leaf가 아직 비어 있으므로 Start에서 초기화
        private void Start()
        {
            if (Leaf == null) { enabled = false; return; }
            closed = Leaf.localRotation;
            var renderer = Leaf.GetComponentInChildren<Renderer>();
            if (renderer != null)
            {
                var z0 = transform.InverseTransformPoint(renderer.bounds.center).z;
                Leaf.localRotation = Quaternion.AngleAxis(30f, Vector3.up) * closed;
                var z1 = transform.InverseTransformPoint(renderer.bounds.center).z;
                Leaf.localRotation = closed;
                plusTowardPositiveZ = z1 >= z0 ? 1f : -1f;
            }
        }

        private Transform Viewer()
        {
            if (viewer != null) return viewer;
            var rig = FindFirstObjectByType<OVRCameraRig>();
            if (rig != null && rig.centerEyeAnchor != null) viewer = rig.centerEyeAnchor;
            else if (Camera.main != null) viewer = Camera.main.transform;
            return viewer;
        }

        private void Update()
        {
            bool inside = overlapCount > 0;
            var v = Viewer();
            if (v != null && Zone != null)
            {
                var local = transform.InverseTransformPoint(v.position) - Zone.center;
                var h = Zone.size * 0.5f;
                if (Mathf.Abs(local.x) <= h.x && Mathf.Abs(local.y) <= h.y + 0.5f && Mathf.Abs(local.z) <= h.z) inside = true;
            }
            bool wantOpen = manualOpen || (OpenOnApproach && inside);
            target = wantOpen ? OpenAngle * plusTowardPositiveZ * (OpenTowardPositiveZ ? 1f : -1f) : 0f;

            angle = Mathf.MoveTowards(angle, target, Speed * Time.deltaTime);
            Leaf.localRotation = Quaternion.AngleAxis(angle, Vector3.up) * closed;
        }

        public void Open() => manualOpen = true;
        public void Close() { manualOpen = false; target = 0f; }
        public void Toggle() { if (manualOpen) Close(); else Open(); }

        private void OnTriggerEnter(Collider other) { if (other.attachedRigidbody != null) overlapCount++; }
        private void OnTriggerExit(Collider other) { if (other.attachedRigidbody != null) overlapCount = Mathf.Max(0, overlapCount - 1); }
    }
}
