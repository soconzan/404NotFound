using System;
using UnityEngine;

namespace Classroom.Props
{
    // Assets/Clock 시계 모델의 시침/분침/초침을 돌립니다. (에셋에 들어 있는 Clock.cs를 대신함)
    //   RealTime: 매 프레임 기기의 현재 시각을 읽어 바늘을 맞춤 → 앱이 멈췄다 다시 켜져도 밀리지 않음
    //   Manual:   Inspector에서 정한 시각에서 시작해 Speed 배속으로 흐름 (Running을 끄면 멈춤)
    // 다른 스크립트에서 SetTime(시, 분, 초)으로 시각을 바꿀 수 있습니다.
    public sealed class WallClock : MonoBehaviour
    {
        public enum TimeMode { RealTime, Manual }

        [Header("시간")]
        public TimeMode Mode = TimeMode.RealTime;
        [Range(0, 23)] public int StartHour = 10;
        [Range(0, 59)] public int StartMinute = 10;
        [Range(0, 59)] public int StartSecond = 0;
        [Tooltip("Manual 모드에서 시간이 흐를지 여부")]
        public bool Running = true;
        [Tooltip("Manual 모드의 시간 배속 (1 = 실제 속도)")]
        public float Speed = 1f;

        [Header("바늘 움직임")]
        [Tooltip("켜면 초침이 1초마다 한 칸씩 뚝뚝 움직임 (끄면 부드럽게 돎)")]
        public bool TickSeconds = true;
        [Tooltip("켜면 분침이 부드럽게 돌고, 끄면 1분마다 한 칸씩 움직임")]
        public bool SmoothMinutes = true;

        [Header("바늘 (비워 두면 이름 HourHand/MinuteHand/SecondHand로 자동 연결)")]
        public Transform HourHand;
        public Transform MinuteHand;
        public Transform SecondHand;

        [Header("초침 소리 (3D 공간 음향)")]
        [Tooltip("1초 간격 틱 소리가 정수 초 길이로 반복되는 클립")]
        public AudioClip TickLoop;
        [Tooltip("클립 안에서 각 틱이 초 경계보다 늦게 시작하는 시간(초). 초침이 넘어가는 순간과 맞추는 데 사용")]
        public float TickLeadIn = 0.08f;
        [Range(0f, 1f)] public float TickVolume = 1f;
        [Tooltip("Meta XR Audio(HRTF) 공간화 시 작아지는 소리를 보정하는 추가 게인(dB)")]
        [Range(0f, 20f)] public float TickGainBoostDb = 6f;
        [Tooltip("이 거리(m)까지는 최대 크기로 들림")]
        public float HearMinDistance = 0.4f;
        [Tooltip("이 거리(m)를 넘으면 들리지 않음")]
        public float HearMaxDistance = 3.5f;

        private double manualSeconds; // 자정부터 흐른 초 (Manual 모드)
        private AudioSource tick;
        private float nextSyncCheck;

        public double SecondsOfDay => Mode == TimeMode.RealTime ? DateTime.Now.TimeOfDay.TotalSeconds : manualSeconds;

        private void Awake()
        {
            // 에셋 기본 스크립트(Clock.cs)가 같은 바늘을 덮어쓰지 않도록 끔
            foreach (var legacy in GetComponentsInChildren<MonoBehaviour>(true))
                if (legacy != this && legacy.GetType().Name == "Clock") legacy.enabled = false;
            // Unity 오브젝트의 빈 참조는 진짜 null이 아닐 수 있어 ??= 대신 == null로 확인
            if (HourHand == null) HourHand = Find("HourHand");
            if (MinuteHand == null) MinuteHand = Find("MinuteHand");
            if (SecondHand == null) SecondHand = Find("SecondHand");
            SetTime(StartHour, StartMinute, StartSecond);
            SetupSound();
        }

        public void SetTime(int hour, int minute, int second)
        {
            manualSeconds = ((hour % 24) * 60 + minute) * 60.0 + second;
            Apply();
            if (tick != null && tick.isPlaying) ScheduleTick(); // 바뀐 시각에 소리 다시 맞춤
        }

        private void Update()
        {
            if (Mode == TimeMode.Manual && Running)
                manualSeconds = (manualSeconds + Time.deltaTime * Speed) % 86400.0;
            Apply();
            UpdateSound();
        }

        private void Apply()
        {
            var t = SecondsOfDay;
            var sec = TickSeconds ? Math.Floor(t) % 60.0 : t % 60.0;
            var min = SmoothMinutes ? (t / 60.0) % 60.0 : Math.Floor(t / 60.0) % 60.0;
            var hour = (t / 3600.0) % 12.0; // 시침은 항상 분에 맞춰 조금씩 이동
            // 에셋과 같은 방식: 바늘 로컬 Z축 회전, 12시 = 0도
            Rotate(SecondHand, sec * 6.0);
            Rotate(MinuteHand, min * 6.0);
            Rotate(HourHand, hour * 30.0);
        }

        // 시계 위치에서 나는 3D 소리: 가까울수록 크게, 머리 방향에 따라 좌우가 달라짐
        private void SetupSound()
        {
            if (TickLoop == null) return;
            // 3D 공간 음향(Meta XR Audio) + HearMaxDistance에서 소리가 0이 되는 거리 감쇠
            tick = SpatialAudio.Create(gameObject, TickVolume, HearMinDistance, HearMaxDistance, TickGainBoostDb);
            tick.clip = TickLoop;
            tick.loop = true;
        }

        private void UpdateSound()
        {
            if (tick == null) return;
            // 초침이 1초마다 움직이고 실제 속도로 흐를 때만 소리 재생
            var want = TickSeconds && (Mode == TimeMode.RealTime || (Running && Mathf.Approximately(Speed, 1f)));
            if (!want) { if (tick.isPlaying) tick.Stop(); return; }
            if (!tick.isPlaying) { ScheduleTick(); return; }
            // 프레임 끊김 등으로 어긋나면 다시 맞춤 (2초마다 확인)
            if (Time.unscaledTime < nextSyncCheck) return;
            nextSyncCheck = Time.unscaledTime + 2f;
            var audioPhase = ((tick.time - TickLeadIn) % 1.0 + 1.0) % 1.0;
            var clockPhase = SecondsOfDay % 1.0;
            var diff = Math.Abs(audioPhase - clockPhase);
            if (Math.Min(diff, 1.0 - diff) > 0.06) ScheduleTick();
        }

        // 다음 초 경계에 틱 소리가 나도록 재생 시작 시점을 예약
        private void ScheduleTick()
        {
            var t = SecondsOfDay;
            var delay = (1.0 - (t - Math.Floor(t))) - TickLeadIn;
            while (delay < 0.02) delay += 1.0;
            tick.Stop();
            tick.PlayScheduled(AudioSettings.dspTime + delay);
            nextSyncCheck = Time.unscaledTime + 2f + (float)delay;
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused && tick != null && tick.isPlaying) ScheduleTick();
        }

        private static void Rotate(Transform hand, double degrees)
        {
            if (hand != null) hand.localEulerAngles = new Vector3(0f, 0f, (float)degrees);
        }

        private Transform Find(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            Debug.LogWarning("[WallClock] Hand not found: " + name, this);
            return null;
        }
    }
}

