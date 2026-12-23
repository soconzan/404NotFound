using UnityEngine;
namespace Classroom.SpaceTools
{
    // 두 방 사이 공유 문 배치 설정. Tools > MR Space > 6 메뉴가 Resources/MRSpaceTools/SharedDoorPlacement.asset 으로 생성합니다.
    // 값을 바꾸면 기기에서는 다음 실행부터, Classroom 미리보기는 메뉴 6 재실행 후 반영됩니다.
    public sealed class SharedDoorPlacement : ScriptableObject
    {
        public GameObject DoorPrefab;
        public string RoomUuidA;   // 문 방향/크기 기준 방
        public string RoomUuidB;
        public float OpenAngle = 90f;
        public float OpenSpeed = 120f;          // 도/초
        public float TriggerDepth = 1.2f;       // 문 앞뒤로 감지할 거리(m)
        public float LeafThickness = 0.06f;     // 문판 두께(m)
        public float LeafTotalDepth = 0.30f;    // 손잡이 포함 두께(m)
        public bool HingeOnLeftFromA = true;    // 방 A 안에서 문을 볼 때 경첩이 왼쪽
        public bool OpenTowardA = true;         // 방 A 쪽으로 열림
        public float OffsetTowardA = 0.05f;     // 문 전체를 방 A 쪽으로 이동(m)
        public float ExtraWidthHingeSide = 0.08f; // 경첩 쪽으로만 폭 확장(m), 손잡이 쪽 모서리는 고정
        public float FixedHeight = 0f;          // 0보다 크면 스캔한 문틀 높이 대신 이 높이(m). 바닥 쪽 모서리는 그대로
        public float ShiftRightFromA = 0f;      // 방 A 안에서 문을 볼 때 오른쪽으로 이동(m). 음수면 왼쪽
        public bool HandleOperated = true;      // 다가가면 자동으로 열리는 대신 손잡이를 돌려서 엶 (HandleDoor)
        public string LockId = "ClassroomDoor"; // 이 잠금이 풀려야 손잡이가 끝까지 돌아감 (키패드 UnlocksDoorId와 같게)

        [Header("문짝 키패드 (도어락처럼 A 방 쪽 손잡이 바로 위에 자동으로 붙고, 문을 열면 같이 돌아감)")]
        public GameObject KeypadPrefab;
        public float KeypadGapAboveHandle = 0.05f; // 손잡이 윗면 ~ 키패드 아랫면 (m)
        public Quaternion KeypadRotation = new Quaternion(0f, 1f, 0f, 0f);
        public Vector3 KeypadScale = new Vector3(0.5f, 0.5f, 0.5f);

        public SharedDoorBuilder.Options ToOptions() => new SharedDoorBuilder.Options
        {
            OpenAngle = OpenAngle, OpenSpeed = OpenSpeed, TriggerDepth = TriggerDepth,
            LeafThickness = LeafThickness, LeafTotalDepth = LeafTotalDepth,
            HingeOnLeftFromA = HingeOnLeftFromA, OpenTowardA = OpenTowardA,
            OffsetTowardA = OffsetTowardA, ExtraWidthHingeSide = ExtraWidthHingeSide,
            FixedHeight = FixedHeight, ShiftRightFromA = ShiftRightFromA,
            HandleOperated = HandleOperated, LockId = LockId,
            KeypadPrefab = KeypadPrefab, KeypadGapAboveHandle = KeypadGapAboveHandle, KeypadRotation = KeypadRotation, KeypadScale = KeypadScale,
        };
    }
}
