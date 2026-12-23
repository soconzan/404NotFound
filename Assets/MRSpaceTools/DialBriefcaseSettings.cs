using UnityEngine;

namespace Classroom.SpaceTools
{
    // 다이얼 잠금 서류가방 설정 (Resources/MRSpaceTools/DialBriefcaseSettings.asset)
    // 서류가방은 실행 시 DialBriefcase가 Suitcase 모델(뚜껑·몸통 분리)과 패드락의 숫자 바퀴로 만들어 책상 위 빈 곳에 놓습니다.
    public sealed class DialBriefcaseSettings : ScriptableObject
    {
        public bool Enabled = true;
        [Tooltip("올려 둘 책상(TABLE) 앵커")]
        public string TableAnchorUuid = "8aa11bb6-af9b-af8f-a7e0-0c903c0c6a1f";

        [Header("번호 (앞에서 볼 때 왼쪽 잠금, 오른쪽 잠금. 각 3자리)")]
        [Tooltip("켜면 숫자 대신 알파벳 바퀴 (정답도 알파벳, 예: KEY)")]
        public bool UseLetters = true;
        public string CodeLeft = "MAS";
        public string CodeRight = "TER";
        [Tooltip("알파벳 바퀴 한 개에 들어가는 글자 수 (적을수록 맞추기 쉬움)")]
        [Range(3, 26)] public int LettersPerWheel = 6;
        [Tooltip("알파벳 바퀴 6개(왼쪽 3 → 오른쪽 3)에 들어갈 글자 (LettersPerWheel자씩). 비우면 정답 글자 + 무작위")]
        public string[] WheelLetters = new string[0];
        public Color LetterColor = new Color(0.08f, 0.06f, 0.03f);
        [Tooltip("손가락 움직임 대비 바퀴가 도는 비율 (낮을수록 둔함)")]
        [Range(0.2f, 1.5f)] public float DialGain = 0.6f;
        [Tooltip("칸 사이에서 바퀴가 따라 움직이는 정도 (0 = 칸에 딱 걸려 있다가 반 칸 넘기면 넘어감, 1 = 부드럽게)")]
        [Range(0f, 1f)] public float DetentGive = 0.25f;
        [Tooltip("바퀴가 한 칸 넘어갈 때마다 이 중 하나를 랜덤으로 재생")]
        public AudioClip[] DialClickSounds = new AudioClip[0];
        [Range(0f, 1f)] public float DialClickVolume = 0.8f;
        [Tooltip("번호가 모두 맞아 잠금이 풀릴 때 나는 소리")]
        public AudioClip UnlockSound;
        [Range(0f, 1f)] public float UnlockVolume = 1f;

        [Header("모양")]
        public float Width = 0.46f;                 // 가방 가로 길이(m)
        public GameObject SuitcaseModel;            // Julliretta Suitcase.fbx (Read/Write 켜짐)
        public Material SuitcaseMaterial;           // URP Suitcase.mat
        public Color CaseTint = new Color(0.26f, 0.26f, 0.28f); // 갈색 가죽을 검은 서류가방처럼 어둡게
        public Color LiningColor = new Color(0.08f, 0.07f, 0.07f);
        public GameObject PadlockModel;             // Combination PadLock.fbx (숫자 바퀴 Ruller1 메시 사용)
        public Texture2D DialAlbedo, DialNormal, DialMetallic;
        public Color DialTint = new Color(1f, 0.86f, 0.55f); // 금색 다이얼
        public float DialDiameter = 0.016f;         // 숫자 바퀴 지름(m)
        [Tooltip("숫자 0이 앞을 보는 바퀴 각도 (패드락 에셋 기준 -144)")]
        public float DialZeroAngle = -144f;

        [Header("안에 든 것")]
        [Tooltip("이 이름이 들어간 기존 물건(예: 서랍장 위 빨간 열쇠)을 가방 안으로 옮김")]
        public string InsideObjectName = "DrawerKey_Red";
        public GameObject CluePrefab;               // 비우면 없음 (CluePaper 등 새로 만들어 넣을 물건)
        public string ClueImageResource = "";       // Resources 안 이미지 이름 (비우면 빈 종이)
    }
}
