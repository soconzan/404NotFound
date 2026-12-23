using System;
using UnityEngine;

namespace Classroom.SpaceTools
{
    // 게임 시작 장소 설정 (Resources/MRSpaceTools/GameStartSettings.asset). 동작은 GameStartFlow
    public sealed class GameStartSettings : ScriptableObject
    {
        public bool Enabled = true;

        [Header("시작 장소")]
        [Tooltip("이 이름의 소품(벽걸이 시계) 앞이 시작 장소")]
        public string ClockObjectName = "Prop - WallClock_WallA07";
        [Tooltip("벽에서 방 안쪽으로 떨어진 거리(m) = 원의 중심")]
        public float DistanceFromWall = 1.0f;
        [Tooltip("원의 반지름(m). 머리가 이 안에 들어오면 시작")]
        public float Radius = 0.45f;
        public float RingWidth = 0.04f;
        public Color RingColor = new Color(0.2f, 0.9f, 1f);

        [Header("시계 (시작 전엔 이 시각에 멈춰 있다가 시작하면 흐름)")]
        [Range(0, 23)] public int ClockHour = 1;
        [Range(0, 59)] public int ClockMinute = 50;

        [Header("안내 글자")]
        public string Message = "여기로 오세요";
        public Font Font;                           // 한글 글꼴 (SD유니세프해맑음체)
        [Tooltip("바닥에서 글자 중심까지 높이(m)")]
        public float TextHeight = 1.5f;
        [Tooltip("글자 한 줄 높이(m)")]
        public float LetterHeight = 0.12f;
        public Color TextColor = Color.white;
        public Color ShadowColor = new Color(0f, 0f, 0f, 0.8f);

        [Header("재생 버튼 (화이트보드 오른쪽 벽)")]
        [Tooltip("버튼을 옆에 붙일 화이트보드 오브젝트 이름 (방에서 볼 때 오른쪽, 가운데 높이)")]
        public string ButtonBesideName = "WallWhiteboard";
        [Tooltip("화이트보드 오른쪽 끝과 버튼 사이 간격(m)")]
        public float ButtonGap = 0.2f;
        [Tooltip("버튼 두께(m)")]
        public float ButtonDepth = 0.025f;
        public Color ButtonBodyColor = new Color(0.36f, 0.38f, 0.42f);
        public Sprite PlaySprite, PlayPressedSprite;        // 처음: 재생 버튼
        public Sprite ReplaySprite, ReplayPressedSprite;    // 한 번 누른 뒤: 새로고침(다시 듣기) 버튼
        [Tooltip("버튼 지름(m)")]
        public float ButtonSize = 0.14f;
        public AudioClip ButtonClickSound;
        [Range(0f, 1f)] public float ButtonClickVolume = 0.8f;
        [Tooltip("버튼을 누르면 방송처럼 전체로 들리는 안내 대사 (2D)")]
        public AudioClip StartLine;
        [Range(0f, 1f)] public float StartLineVolume = 1f;
        [Tooltip("(사용 안 함: 안내 대사가 2D 방송으로 바뀌어 증폭 없이 StartLineVolume만 씀)")]
        [Range(0f, 24f)] public float StartLineGainDb = 9.5f;

        [Header("우주복 캐릭터 대사 (문이 쾅 닫힌 뒤)")]
        [Tooltip("대사를 말할 캐릭터 오브젝트 이름 (머리 위치에서 소리가 남)")]
        public string AstronautName = "SeatedAstronaut";
        public AudioClip AstronautLine;
        [Tooltip("문 닫히는 소리가 난 뒤 대사까지 기다리는 시간(초)")]
        public float AstronautLineDelay = 0.8f;
        [Range(0f, 1f)] public float AstronautVolume = 1f;
        [Range(0f, 24f)] public float AstronautGainDb = 6f;
        [Tooltip("시작 원 안에서 들리는 대사 크기 배율 (처음 설정(최대 크기 거리 0.8m) 대비). 원까지는 거리로 작아지지 않게 하고 이 배율만큼 키움")]
        public float AstronautLoudnessAtSpot = 6f;

        [Header("제한 시간 (문이 닫히고 시계가 흐를 때 시작, GameTimer)")]
        [Tooltip("게임 제한 시간(분). 시계 1시 50분 + 10분 = 2시")]
        public float GameDurationMinutes = 10f;
        [Tooltip("남은 시간이 이 초 이하가 되면 배경음악을 FinalBgm으로 바꿈")]
        public float FinalMinuteSeconds = 60f;
        public AudioClip FinalBgm;
        [Tooltip("지금 배경음악 크기 대비 배율")]
        public float FinalBgmVolumeScale = 1f;
        [Tooltip("음악을 바꿀 때 줄였다 키우는 전체 시간(초)")]
        public float FinalBgmFade = 1.5f;
        [Tooltip("남은 시간 알림 플레이어 대사 (방송처럼 2D + 자막). 남은 초가 Seconds 이하가 되면 한 번")]
        public TimeLine[] TimeLines = new TimeLine[0];

        [Serializable]
        public sealed class TimeLine
        {
            public float Seconds = 300f;
            public AudioClip Clip;
            [Range(0f, 1f)] public float Volume = 1f;
        }

        [Header("종료 화면 (시간이 다 됐을 때, EndScreen)")]
        public AudioClip EndBgm;
        [Tooltip("검정 화면이 뜰 때 나오는 대사 (방송처럼 2D, 자막은 SubtitleSettings)")]
        public AudioClip EndLine;
        [Range(0f, 1f)] public float EndLineVolume = 1f;
        [Tooltip("지금 배경음악 크기 대비 배율")]
        public float EndBgmVolumeScale = 1f;
        [Tooltip("시야에 까는 막 색 (검정 반투명)")]
        public Color EndDimColor = new Color(0f, 0f, 0f, 0.7f);
        public string EndButtonLabel = "Replay";
        [Tooltip("버튼 크기 (가로, 세로 m)")]
        public Vector2 EndButtonSize = new Vector2(0.22f, 0.08f);
        [Tooltip("눈에서 버튼까지 거리(m). 손이 닿는 거리")]
        public float EndButtonDistance = 0.45f;
        public Color EndButtonColor = new Color(1f, 1f, 1f, 0.95f);
        public Color EndButtonPressedColor = new Color(0.75f, 0.75f, 0.75f, 0.95f);
        public Color EndButtonTextColor = new Color(0.08f, 0.08f, 0.08f, 1f);
        [Tooltip("버튼 글꼴. 비우면 위의 Font")]
        public Font EndFont;

        [Header("성공 뒤 교수님 연구실 문 앞 (OfficeDoorVoice)")]
        [Tooltip("교수님 연구실 문 앵커 (복도 DOOR_FRAME - B05)")]
        public string OfficeDoorAnchorUuid = "4f62d48f-65a7-fa42-471d-665acc794bca";
        public AudioClip OfficeLine;
        [Tooltip("문 중심에서 이 거리(m, 바닥 기준) 안, 복도 쪽에 머리가 오면 재생")]
        public float OfficeTriggerDistance = 1.2f;
        [Tooltip("소리를 문 뒤(연구실 안)로 얼마나 들여놓을지(m)")]
        public float OfficeVoiceBehindDoor = 1f;
        [Tooltip("문에 막힌 소리처럼 이 주파수(Hz) 위를 깎음. 클수록 또렷")]
        public float OfficeMuffleHz = 1500f;
        [Range(0f, 1f)] public float OfficeVolume = 1f;
        [Range(0f, 24f)] public float OfficeGainDb = 9f;
        [Tooltip("연구실 대사가 끝난 뒤 바꿀 배경음악")]
        public AudioClip SuccessBgm;
        [Tooltip("bgm success로 바꿀 때 줄였다 키우는 전체 시간(초)")]
        public float SuccessBgmFade = 4f;
        [Tooltip("음악을 바꾼 뒤 성공 대사까지 기다리는 시간(초)")]
        public float SuccessLineDelay = 2f;
        [Tooltip("성공 플레이어 대사 (방송처럼 2D + 자막). 끝나면 Replay 버튼")]
        public AudioClip SuccessLine;
        [Range(0f, 1f)] public float SuccessLineVolume = 1f;

        [Header("태블릿 해제 뒤 문 키패드 앞 힌트 대사 (소리는 태블릿의 NextAstronautLine)")]
        [Tooltip("문 키패드에서 이 거리(m, 바닥 기준) 안에 머리가 있으면 '앞에 있음'")]
        public float KeypadHintDistance = 1.2f;
        [Tooltip("태블릿 해제 뒤 문 키패드 앞에 연속으로 이만큼(초) 머무르면 우주복 캐릭터 대사")]
        public float KeypadHintSeconds = 10f;

        [Header("배경음악")]
        [Tooltip("시작 전(우주복 캐릭터 대사가 끝날 때까지) 배경음악 크기 배율")]
        [Range(0f, 1f)] public float BgmDuckFactor = 0.5f;
        [Tooltip("대사가 끝난 뒤 원래 크기로 돌아가는 시간(초)")]
        public float BgmRestoreFade = 1.5f;

        [Header("문")]
        [Tooltip("이 잠금 이름의 문(HandleDoor)을 사용")]
        public string DoorLockId = "ClassroomDoor";
        [Tooltip("시작할 때 열어 둘 각도(도)")]
        public float DoorStartOpenAngle = 90f;
        [Tooltip("시작 장소에 오면 문이 쾅 닫히며 나는 소리")]
        public AudioClip SlamSound;
        [Range(0f, 1f)] public float SlamVolume = 1f;
        [Tooltip("추가 증폭(dB). +6dB = 2배")]
        [Range(0f, 24f)] public float SlamGainDb = 12f;
    }
}
