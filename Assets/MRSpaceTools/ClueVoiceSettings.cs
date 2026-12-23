using UnityEngine;

namespace Classroom.SpaceTools
{
    // 단서를 잡을 때 나오는 플레이어 대사 (Resources/MRSpaceTools/ClueVoiceSettings.asset). 동작은 ClueVoiceLines
    public sealed class ClueVoiceSettings : ScriptableObject
    {
        [System.Serializable]
        public sealed class Line
        {
            [Tooltip("이 이미지(Resources 경로)를 단 단서 종이를 잡으면 재생. 예: Clues/Drawer1_Top = 맨 위 서랍 단서")]
            public string PaperImage;
            public AudioClip Clip;
            [Range(0f, 1f)] public float Volume = 1f;
            [Tooltip("켜면 처음 잡을 때 한 번만")]
            public bool Once = true;
        }

        public Line[] Lines = new Line[0];

        [Header("화이트보드 포스트잇 순서 맞추기")]
        [Tooltip("보드를 볼 때 왼쪽→오른쪽 포스트잇 글자가 이 순서가 되면 대사 재생 (한 번만)")]
        public string BoardWord = "MASTER";
        public AudioClip BoardWordLine;
        [Range(0f, 1f)] public float BoardWordVolume = 1f;
    }
}
