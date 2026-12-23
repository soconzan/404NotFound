using System;
using UnityEngine;

namespace Classroom.SpaceTools
{
    // 자막 설정 (Resources/MRSpaceTools/SubtitleSettings.asset). 동작은 Subtitles
    public sealed class SubtitleSettings : ScriptableObject
    {
        [Serializable]
        public sealed class Line
        {
            public AudioClip Clip;
            [Tooltip("'/'로 나눈 토막마다 시작 시각(초, 대사 소리 기준). 토막 수와 같으면 이 시각에 맞춰 바뀌고, 아니면 글자 수 비례")]
            public float[] CueTimes = new float[0];
            [TextArea(1, 6)] public string Text;   // 비우면 자막 없음. '/'로 나누면 토막씩 차례로 표시(글자 수 비례). 길면 자동 줄바꿈
        }

        [Tooltip("대사 소리 → 자막 내용")]
        public Line[] Lines = new Line[0];

        [Header("모양 (영화 자막처럼 시야 가운데 아래)")]
        [Tooltip("고딕 글꼴. 비우면 기기(Quest) 시스템 고딕 글꼴을 찾아 씀")]
        public Font Font;
        [Tooltip("눈에서 자막까지 거리(m)")]
        public float Distance = 1.0f;
        [Tooltip("시선 가운데에서 아래로 내린 각도(도)")]
        public float DownAngle = 20f;
        [Tooltip("글자 한 줄 높이(m, Distance 기준)")]
        public float LetterHeight = 0.032f;
        [Tooltip("한 줄 최대 글자 수 (넘으면 띄어쓰기에서 줄바꿈)")]
        public int MaxCharsPerLine = 22;
        public Color TextColor = Color.white;
        public Color BackgroundColor = new Color(0f, 0f, 0f, 0.55f);
        [Tooltip("머리를 돌릴 때 자막이 따라오는 빠르기 (클수록 딱 붙음)")]
        public float FollowSharpness = 12f;
        [Tooltip("말하는 캐릭터가 화면 밖일 때 자막을 그 방향(좌우)으로 옮기는 각도(도)")]
        public float SpeakerSideAngle = 25f;
        [Tooltip("대사가 끝난 뒤 자막을 더 보여 주는 시간(초)")]
        public float Linger = 0.4f;
    }
}
