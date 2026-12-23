using System;
using UnityEngine;
namespace Classroom.SpaceTools
{
    // QR 코드 정합 교정 설정. Resources/MRSpaceTools/QrCalibrationSettings.asset
    // QR 위치는 줄자로 잰 값(실측)을 씁니다. 교실 안에서 벽을 바라볼 때 기준으로 왼쪽/오른쪽.
    public sealed class QrCalibrationSettings : ScriptableObject
    {
        public enum Edge { Left, Right }

        [Serializable]
        public sealed class MeasuredQr
        {
            [Tooltip("QR 내용 (예: 404NF-QR-DESK)")] public string Payload;
            [Tooltip("QR이 붙은 스캔 앵커 UUID (벽 WALL_FACE 또는 문틀 DOOR_FRAME)")] public string AnchorUuid;
            [Tooltip("교실 안에서 볼 때 앵커의 어느 끝에서 쟀는지")] public Edge From;
            [Tooltip("체크: 앵커 바깥쪽으로 잼 (예: 문 오른쪽 끝에서 오른쪽으로). 해제: 앵커 안쪽으로 잼 (벽 끝에서 벽 가운데 쪽으로)")] public bool Outward;
            [Tooltip("그 끝에서 QR 왼쪽 위 모서리까지 가로 거리 (m)")] public float Distance;
            [Tooltip("실제 바닥에서 QR 왼쪽 위 모서리까지 높이 (m)")] public float TopHeight = 1.5f;
        }

        [Tooltip("QR 코드로 소품 위치를 교정할지")]
        public bool Enabled = true;
        [Tooltip("인쇄한 QR 검은 사각형 한 변 (m)")]
        public float QrSize = 0.15f;
        public MeasuredQr[] Qrs = new MeasuredQr[0];
        [Tooltip("일치하는 측정값이 이만큼 모이면 사용 (QR은 약 1초에 한 번 갱신)")]
        public int SamplesPerQr = 5;
        [Tooltip("벽을 따라 이보다 크게(m) 어긋나면 잘못 인식한 것으로 보고 교정하지 않음")]
        public float MaxShift = 0.15f;
        [Tooltip("소품은 가장 가까운 QR로 교정. 이 거리(m)보다 먼 QR로는 교정하지 않음")]
        public float MaxAssignDistance = 6f;
        [Tooltip("QR 결과를 헤드셋 화면에 글자로 보여 줌")]
        public bool ShowLabels = true;
    }
}
