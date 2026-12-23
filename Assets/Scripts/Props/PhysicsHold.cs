using UnityEngine;

namespace Classroom.Props
{
    // 손에 쥔 물체를 '순간이동'이 아니라 속도로 손을 따라가게 해서, 벽·서랍·가구 같은 충돌체를 뚫지 못하게 합니다.
    // 물체가 막혀서 손과 너무 멀어지면(손만 벽 너머로 들어간 경우) Step이 false를 돌려주고, 쓰는 쪽에서 손을 놓게 합니다.
    // (실제 손은 물리적으로 막을 수 없으므로, 막는 대상은 손에 든 가상 물체입니다.)
    public sealed class PhysicsHold
    {
        public float MaxSpeed = 6f;            // m/s
        public float MaxAngularSpeed = 40f;    // rad/s
        public float BreakDistance = 0.2f;     // 손과 이만큼 떨어진 상태가
        public float BreakTime = 0.15f;        // 이 시간 이상 계속되면 놓침
        public float ReleaseSpeed = 2.5f;      // 놓을 때 이어받는 최대 속도

        private readonly Rigidbody body;
        private Vector3 targetPos;
        private Quaternion targetRot;
        private bool hasTarget;
        private float farTime;

        public bool Active { get; private set; }

        public PhysicsHold(Rigidbody body) => this.body = body;

        public void Begin()
        {
            if (Active) return;
            Active = true;
            hasTarget = false;
            farTime = 0f;
            body.useGravity = false;
            body.maxAngularVelocity = MaxAngularSpeed;
        }

        public void SetTarget(Vector3 position, Quaternion rotation)
        {
            targetPos = position;
            targetRot = rotation;
            hasTarget = true;
        }

        // FixedUpdate에서 호출. 손과 너무 오래 떨어져 있으면 false
        public bool Step(float dt)
        {
            if (!Active || !hasTarget || body.isKinematic) return true;
            var delta = targetPos - body.position;
            farTime = delta.magnitude > BreakDistance ? farTime + dt : 0f;
            if (farTime > BreakTime) return false;

            body.linearVelocity = Vector3.ClampMagnitude(delta / dt, MaxSpeed);
            var dq = targetRot * Quaternion.Inverse(body.rotation);
            dq.ToAngleAxis(out var angle, out var axis);
            if (angle > 180f) angle -= 360f;
            body.angularVelocity = float.IsFinite(axis.x) && Mathf.Abs(angle) > 0.01f
                ? Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad / dt), MaxAngularSpeed)
                : Vector3.zero;
            return true;
        }

        public void End()
        {
            if (!Active) return;
            Active = false;
            body.useGravity = true; // 놓으면 중력으로 떨어짐
            if (!body.isKinematic)
                body.linearVelocity = Vector3.ClampMagnitude(body.linearVelocity, ReleaseSpeed);
        }
    }
}
