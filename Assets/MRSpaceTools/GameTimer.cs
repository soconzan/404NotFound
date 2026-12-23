using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 게임 제한 시간 (기본 10분). 문이 쾅 닫히고 시계가 흐르기 시작할 때(GameStartFlow.GameStarted) 시작.
    // 벽시계도 같은 순간 1시 50분부터 흐르므로 끝나는 시각은 2시.
    //   GameTimer.Remaining / Elapsed / IsRunning : 다른 코드에서 남은 시간 확인
    //   GameTimer.FinalMinute : 1분 남았을 때 (이때 배경음악을 dundundundun으로 바꿈)
    //   GameTimer.TimeUp      : 시간이 다 됐을 때 (다음 단계는 여기에 연결)
    // 설정: GameStartSettings (GameDurationMinutes, FinalMinuteSeconds, FinalBgm, FinalBgmFade)
    public sealed class GameTimer : MonoBehaviour
    {
        public static bool IsRunning { get; private set; }
        public static bool IsOver { get; private set; }
        public static float Duration { get; private set; }
        public static float Elapsed => IsRunning ? Mathf.Min(Time.time - startTime, Duration) : IsOver ? Duration : Mathf.Max(0f, stoppedAt);
        public static float Remaining => Mathf.Max(0f, Duration - Elapsed);
        public static event Action FinalMinute;
        public static event Action TimeUp;
        public static bool IsSucceeded { get; private set; }
        public static event Action Succeeded;   // 제한 시간 안에 문 키패드(NEXT)를 풀었을 때

        private static float startTime;
        private GameStartSettings settings;
        private bool finalMinuteFired;
        private readonly System.Collections.Generic.HashSet<int> linesPlayed = new System.Collections.Generic.HashSet<int>();
        private AudioSource voice;
        private int lastLoggedMinute = -1;
        // 성공 뒤엔 Elapsed가 멈춘 값으로 남도록
        private static float stoppedAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            IsRunning = IsOver = IsSucceeded = false;
            stoppedAt = -1f;
            baseVolume = -1f;
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("Game timer").AddComponent<GameTimer>();
        }

        private void Awake()
        {
            settings = Resources.Load<GameStartSettings>("MRSpaceTools/GameStartSettings");
            Duration = (settings != null ? settings.GameDurationMinutes : 10f) * 60f;
        }

        private void OnEnable() { GameStartFlow.GameStarted += Begin; Classroom.Props.MultiTapKeypad.Unlocked += OnKeypad; }
        private void OnDisable() { GameStartFlow.GameStarted -= Begin; Classroom.Props.MultiTapKeypad.Unlocked -= OnKeypad; }

        // 제한 시간 안에 교실 문 키패드를 풀면 성공: 타이머 멈춤, 배경음악이 bgm_final이 아니면 자연스럽게 되돌림
        private void OnKeypad(Classroom.Props.MultiTapKeypad keypad)
        {
            if (!IsRunning || keypad == null || settings == null || keypad.UnlocksDoorId != settings.DoorLockId) return;
            stoppedAt = Elapsed;
            IsRunning = false;
            IsSucceeded = true;
            Debug.Log($"[GameTimer] Success: door keypad solved with {Remaining:F0} s left.");
            var music = FindFirstObjectByType<ClassroomBackgroundMusic>();
            var bgm = music != null ? music.GetComponent<AudioSource>() : null;
            var normal = Resources.Load<AudioClip>("MRSpaceTools/bgm_final");
            if (bgm != null && normal != null && bgm.clip != normal) StartCoroutine(SwitchBgm(normal, 1f, settings.FinalBgmFade * 2f));
            Succeeded?.Invoke();
        }

        private void Begin()
        {
            if (IsRunning || IsOver) return;
            startTime = Time.time;
            IsRunning = true;
            if (settings != null && settings.FinalBgm != null) settings.FinalBgm.LoadAudioData(); // 미리 불러 두어 바꿀 때 끊김 없게
            if (settings != null && settings.EndBgm != null) settings.EndBgm.LoadAudioData();
            Debug.Log($"[GameTimer] Started: {Duration / 60f:F0} min.");
        }

        private void Update()
        {
            if (!IsRunning) return;
            float left = Remaining;
            int minute = Mathf.CeilToInt(left / 60f);
            if (minute != lastLoggedMinute) { lastLoggedMinute = minute; Debug.Log($"[GameTimer] {left:F0} s left."); }
            PlayTimeLines(left);
            float finalAt = settings != null ? settings.FinalMinuteSeconds : 60f;
            if (!finalMinuteFired && left <= finalAt)
            {
                finalMinuteFired = true;
                Debug.Log("[GameTimer] Final minute.");
                StartCoroutine(SwitchBgm());
                FinalMinute?.Invoke();
            }
            if (left <= 0f)
            {
                IsRunning = false;
                IsOver = true;
                Debug.Log("[GameTimer] Time up.");
                TimeUp?.Invoke();
            }
        }

        // 남은 시간 알림 대사 (5분, 1분 등)
        private void PlayTimeLines(float left)
        {
            if (settings == null || settings.TimeLines == null) return;
            for (int i = 0; i < settings.TimeLines.Length; i++)
            {
                var l = settings.TimeLines[i];
                if (l == null || l.Clip == null || left > l.Seconds || linesPlayed.Contains(i)) continue;
                linesPlayed.Add(i);
                if (voice == null)
                {
                    voice = gameObject.AddComponent<AudioSource>();
                    voice.playOnAwake = false;
                    voice.spatialBlend = 0f;   // 플레이어 대사: 방송처럼
                    voice.bypassReverbZones = true;
                }
                voice.Stop();
                voice.clip = l.Clip;
                voice.volume = l.Volume;
                voice.Play();
                Subtitles.ShowFor(l.Clip);
                Debug.Log($"[GameTimer] {left:F0} s left; playing {l.Clip.name}.");
            }
        }

        private IEnumerator SwitchBgm() => SwitchBgm(settings != null ? settings.FinalBgm : null, settings != null ? settings.FinalBgmVolumeScale : 1f, settings != null ? settings.FinalBgmFade : 1.5f);

        // 배경음악(ClassroomBackgroundMusic)을 잠깐 줄였다가 clip으로 바꿔 (지금 크기 × scale)로 반복 재생. 종료 화면도 씀
        public static IEnumerator SwitchBgm(AudioClip clip, float scale, float fadeTotal)
        {
            if (clip == null) yield break;
            var music = FindFirstObjectByType<ClassroomBackgroundMusic>();
            var bgm = music != null ? music.GetComponent<AudioSource>() : null;
            if (bgm == null) { Debug.LogWarning($"[GameTimer] Background music not found; {clip.name} not played."); yield break; }
            float volume = baseVolume >= 0f ? baseVolume : bgm.volume; // 바꾸기 전 원래 크기 (중간에 또 바뀌어도 기준 유지)
            baseVolume = volume;
            float start = bgm.volume;
            float fade = Mathf.Max(0.01f, fadeTotal * 0.5f);
            for (float t = 0f; t < fade; t += Time.deltaTime) { bgm.volume = Mathf.Lerp(start, 0f, t / fade); yield return null; }
            bgm.Stop();
            bgm.clip = clip;
            bgm.loop = true;
            bgm.Play();
            float target = volume * scale;
            for (float t = 0f; t < fade; t += Time.deltaTime) { bgm.volume = Mathf.Lerp(0f, target, t / fade); yield return null; }
            bgm.volume = target;
            Debug.Log($"[GameTimer] Background music switched to {clip.name}.");
        }

        private static float baseVolume = -1f;
    }
}
