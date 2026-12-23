using System.Collections.Generic;
using Classroom.Props;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 단서 종이를 잡으면 플레이어 대사를 방송처럼(2D) 재생하고 자막을 띄움 (설정: ClueVoiceSettings)
    public sealed class ClueVoiceLines : MonoBehaviour
    {
        private ClueVoiceSettings settings;
        private AudioSource voice;
        private readonly HashSet<ClueVoiceSettings.Line> played = new HashSet<ClueVoiceSettings.Line>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("Clue voice lines").AddComponent<ClueVoiceLines>();
        }

        private void Awake()
        {
            settings = Resources.Load<ClueVoiceSettings>("MRSpaceTools/ClueVoiceSettings");
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;        // 플레이어 대사: 위치와 상관없이 들림
            voice.bypassReverbZones = true;
        }

        private bool boardWordPlayed;

        private void OnEnable() { CluePaper.Grabbed += OnGrabbed; BoardPostItGrab.NoteReleased += OnNoteReleased; }
        private void OnDisable() { CluePaper.Grabbed -= OnGrabbed; BoardPostItGrab.NoteReleased -= OnNoteReleased; }

        // 포스트잇을 붙일 때마다 순서 확인 → MASTER가 되면 대사
        private void OnNoteReleased(BoardPostItGrab board)
        {
            if (boardWordPlayed || settings == null || settings.BoardWordLine == null || string.IsNullOrEmpty(settings.BoardWord)) return;
            var cam = Camera.main;
            if (cam == null) return;
            string order = board.LettersLeftToRight(cam.transform.position);
            Debug.Log($"[ClueVoice] Board notes left to right: {order}");
            if (order != settings.BoardWord.ToUpperInvariant()) return;
            boardWordPlayed = true;
            Play(settings.BoardWordLine, settings.BoardWordVolume);
            Debug.Log($"[ClueVoice] Board spells {order}; playing {settings.BoardWordLine.name}.");
        }

        private void Play(AudioClip clip, float volume)
        {
            voice.Stop();
            voice.clip = clip;
            voice.volume = volume;
            voice.Play();
            Subtitles.ShowFor(clip);
        }

        private void OnGrabbed(CluePaper paper)
        {
            if (settings == null || paper == null) return;
            foreach (var l in settings.Lines)
            {
                if (l == null || l.Clip == null || l.PaperImage != paper.FrontImageResource) continue;
                if (l.Once && played.Contains(l)) continue;
                played.Add(l);
                voice.Stop();
                voice.clip = l.Clip;
                voice.volume = l.Volume;
                voice.Play();
                Subtitles.ShowFor(l.Clip);
                Debug.Log($"[ClueVoice] '{l.PaperImage}' grabbed; playing {l.Clip.name}.");
            }
        }
    }
}
