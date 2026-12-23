using System.Collections.Generic;
using UnityEngine;

namespace Classroom.Props
{
    public enum KeyColor { Red, Green, Blue }

    // 서랍 앞판에 박힌 실린더 자물쇠(key_lock/prf_lock_01).
    // 로컬 +Y = 바깥쪽(열쇠가 들어오는 반대 방향), 로컬 +X = 열쇠 홈의 넓은 방향(돌리기 전에는 위쪽).
    // 맞는 색의 열쇠를 꽂고 90도 돌리면 잠금이 풀립니다.
    public sealed class DrawerLock : MonoBehaviour
    {
        public static readonly List<DrawerLock> All = new List<DrawerLock>();

        public KeyColor KeyId;
        public DrawerSlide Drawer;
        [Tooltip("안쪽 실린더(열쇠와 함께 돌아가는 부분)")]
        public Transform Plug;

        [Header("크기 (월드 기준)")]
        [Tooltip("서랍장 크기와 상관없이 이 배율로 보이도록 맞춤 (열쇠 DrawerKey와 같은 0.1)")]
        public float WorldScale = 0.1f;
        [Tooltip("서랍 로컬 좌표에서 자물쇠 장식판 뒷면이 닿는 앞판 표면 위치")]
        public Vector3 MountPoint;

        [Header("열쇠 꽂기 판정 (월드 m / 도)")]
        public float CaptureRadius = 0.012f;
        public float CaptureAngle = 30f;
        public float UnlockAngle = 85f;

        // prf_lock_01 로컬 기준 치수
        private const float FrontY = 0.099f;   // 실린더 앞면
        private const float MountY = -0.075f;  // 장식판 뒷면

        public DrawerKey InsertedKey { get; private set; }
        public float Angle { get; private set; }
        public bool IsUnlocked => InsertedKey != null && Angle >= UnlockAngle;
        public bool CanTurnBack => Drawer == null || Drawer.IsClosed;

        public Vector3 Outward => transform.up;
        public Vector3 SlotUp => transform.right;
        public Vector3 FrontPoint => transform.TransformPoint(0f, FrontY, 0f);

        private Quaternion plugClosed;

        private void Awake()
        {
            FitWorldScale();
            if (Plug != null) plugClosed = Plug.localRotation;
        }

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        // 서랍장을 0.5배 등으로 줄여 배치해도 자물쇠는 열쇠와 같은 크기를 유지
        private void FitWorldScale()
        {
            var parent = transform.parent;
            if (parent == null) return;
            var s = WorldScale / Mathf.Max(parent.lossyScale.x, 1e-5f);
            transform.localScale = Vector3.one * s;
            var outwardLocal = transform.localRotation * Vector3.up;
            transform.localPosition = MountPoint - outwardLocal * (MountY * s);
        }

        // 열쇠 끝이 꽂혀 있어야 할 위치 (실린더 앞면에서 날 길이만큼 안쪽)
        public Vector3 InsertedTip(float bladeLength) => FrontPoint - Outward * bladeLength;

        // 자유 상태의 열쇠가 근처에 오면 호출됨. 맞는 열쇠가 정렬되어 들어오면 true(꽂힘),
        // 아니면 열쇠가 앞면을 뚫고 들어가지 않도록 밀어냄.
        public bool TryCapture(DrawerKey key, out float rollSign)
        {
            rollSign = 1f;
            if (InsertedKey != null && InsertedKey != key) return false;
            var tip = key.transform.position;
            var rel = tip - FrontPoint;
            var along = Vector3.Dot(rel, Outward);
            var lateral = (rel - along * Outward).magnitude;
            if (lateral > CaptureRadius || along > 0.02f || along < -0.06f) return false;

            var forwardOk = Vector3.Angle(key.transform.forward, -Outward) < CaptureAngle;
            var roll = Vector3.Dot(key.transform.up, SlotUp);
            var rollOk = Mathf.Abs(roll) > Mathf.Cos(CaptureAngle * Mathf.Deg2Rad);
            if (key.KeyId == KeyId && forwardOk && rollOk && along < 0.005f)
            {
                rollSign = roll >= 0f ? 1f : -1f;
                InsertedKey = key;
                SetAngle(0f);
                return true;
            }
            if (along < 0f) key.transform.position -= Outward * along; // 안 맞는 열쇠는 앞면에서 막힘
            return false;
        }

        public void SetAngle(float angle)
        {
            Angle = angle;
            if (Plug != null) Plug.localRotation = plugClosed * Quaternion.AngleAxis(angle, Vector3.up); // 열쇠와 같은 방향(정면에서 시계 방향)
        }

        public void Release(DrawerKey key)
        {
            if (InsertedKey != key) return;
            InsertedKey = null;
            SetAngle(0f);
        }
    }
}
