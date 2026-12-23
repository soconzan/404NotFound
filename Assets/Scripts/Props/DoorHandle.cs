using Oculus.Interaction;
using UnityEngine;

namespace Classroom.Props
{
    // 문 손잡이 하나(안쪽/바깥쪽). 손으로 잡은 움직임을 HandleDoor에 전달합니다. HandleDoor가 실행 시 붙입니다.
    public sealed class DoorHandle : MonoBehaviour, ITransformer
    {
        public HandleDoor Door;
        private IGrabbable grabbable;

        public void Initialize(IGrabbable g) => grabbable = g;
        public void BeginTransform() => Door.BeginGrab(this, grabbable.GrabPoints[0].position);
        public void UpdateTransform() => Door.UpdateGrab(this, grabbable.GrabPoints[0].position);
        public void EndTransform() => Door.EndGrab(this);
    }
}
