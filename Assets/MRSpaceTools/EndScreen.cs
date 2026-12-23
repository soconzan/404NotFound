using System;
using System.Collections.Generic;
using Classroom.Props;
using Oculus.Interaction.Input;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 종료 화면: 제한 시간이 끝나면(GameTimer.TimeUp)
    //   - 시야 전체에 검정 반투명 막을 깔고 (머리를 따라옴)
    //   - 배경음악을 don-dondon으로 바꾸고, 벽시계를 멈춤
    //   - 눈앞 가운데에 "Replay" 버튼 (손가락으로 누름 → ReplayPressed 이벤트)
    // 설정: GameStartSettings (EndBgm, EndDimColor, EndButton...)
    public sealed class EndScreen : MonoBehaviour
    {
        public static bool IsShown { get; private set; }
        public static event Action ReplayPressed;   // 다시 시작 동작은 여기에 연결

        private const float DimDistance = 0.25f;  // 막: 눈앞 25cm (가까운 가상 소품도 덮도록)
        private const float DimSize = 2f;         // 25cm 앞 2m × 2m → 시야 전체
        private const int SortBase = 31000;       // 다른 화면 요소보다 위, 자막(32000)보다는 아래

        private GameStartSettings s;
        private Transform dim, button, visual;
        private SpriteRenderer face;
        private AudioSource click;
        private readonly List<Hand> hands = new List<Hand>();
        private float nextHandRefresh, lastPress = -10f;
        private bool pressed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            IsShown = false;
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("End screen").AddComponent<EndScreen>();
        }

        private static EndScreen instance;
        private void Awake() { instance = this; s = Resources.Load<GameStartSettings>("MRSpaceTools/GameStartSettings"); }

        // 성공 때: 검정 막 없이 Replay 버튼만 (OfficeDoorVoice가 성공 대사 뒤에 부름)
        public static void ShowReplayButton()
        {
            if (instance == null || instance.button != null || instance.s == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            IsShown = true;
            instance.BuildButton(cam.transform);
            Debug.Log("[EndScreen] Replay button shown after success.");
        }
        private void OnEnable() => GameTimer.TimeUp += Show;
        private void OnDisable() => GameTimer.TimeUp -= Show;

        private void Show()
        {
            if (IsShown || s == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            IsShown = true;
            Subtitles.Hide();
            foreach (var c in FindObjectsByType<WallClock>(FindObjectsSortMode.None)) c.Running = false; // 2시에서 멈춤
            if (s.EndBgm != null) StartCoroutine(GameTimer.SwitchBgm(s.EndBgm, s.EndBgmVolumeScale, s.FinalBgmFade));
            if (s.EndLine != null)
            {
                var voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 0f;          // 방송처럼
                voice.bypassReverbZones = true;
                voice.volume = s.EndLineVolume;
                voice.clip = s.EndLine;
                voice.Play();
                Subtitles.ShowFor(s.EndLine);     // 자막은 검정 막보다 위에 보임
            }

            var white = WhiteSprite();
            // 검정 반투명 막 (머리를 따라옴)
            dim = new GameObject("End dim").transform;
            dim.SetParent(transform, false);
            var dr = dim.gameObject.AddComponent<SpriteRenderer>();
            dr.sprite = white; dr.color = s.EndDimColor; dr.sortingOrder = SortBase;
            dim.localScale = new Vector3(DimSize, DimSize, 1f);
            FollowHead(cam.transform);
            BuildButton(cam.transform);
            Debug.Log("[EndScreen] Time up; end screen shown.");
        }

        private void BuildButton(Transform head)
        {
            var white = WhiteSprite();
            // Replay 버튼: 보고 있던 방향 정면, 눈높이 조금 아래에 고정 (손으로 누를 수 있게 머리를 따라가지 않음)
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            fwd.Normalize();
            button = new GameObject("Replay button").transform;
            button.SetParent(transform, false);
            button.position = head.position + fwd * s.EndButtonDistance + Vector3.down * 0.08f;
            button.rotation = Quaternion.LookRotation(fwd, Vector3.up); // 앞면(로컬 -z)이 플레이어 쪽
            visual = new GameObject("Cap").transform;
            visual.SetParent(button, false);
            var size = s.EndButtonSize;
            var bg = new GameObject("Plate");
            bg.transform.SetParent(visual, false);
            face = bg.AddComponent<SpriteRenderer>();
            face.sprite = white; face.color = s.EndButtonColor; face.sortingOrder = SortBase + 1;
            bg.transform.localScale = new Vector3(size.x, size.y, 1f);
            var label = new GameObject("Label");
            label.transform.SetParent(visual, false);
            label.transform.localPosition = new Vector3(0f, 0f, -0.001f);
            var text = label.AddComponent<TextMesh>();
            var font = s.EndFont != null ? s.EndFont : s.Font;
            if (font != null) { text.font = font; label.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            text.text = s.EndButtonLabel;
            text.fontSize = 64; text.characterSize = 1f;
            text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
            text.color = s.EndButtonTextColor;
            label.GetComponent<MeshRenderer>().sortingOrder = SortBase + 2;
            label.transform.localScale = Vector3.one * (size.y * 0.5f / (0.1f * text.fontSize)); // 글자 높이 = 버튼 높이의 절반
            click = SpatialAudio.Create(bg, s.ButtonClickVolume, 0.5f, 6f, 6f);
            Debug.Log($"[EndScreen] Replay button at {button.position}.");
        }

        private static Sprite whiteSprite;
        private static Sprite WhiteSprite()
        {
            if (whiteSprite == null)
            {
                var tex = Texture2D.whiteTexture;
                whiteSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            }
            return whiteSprite;
        }

        private void FollowHead(Transform head)
        {
            dim.position = head.position + head.forward * DimDistance;
            dim.rotation = Quaternion.LookRotation(head.forward, head.up);
        }

        private void LateUpdate()
        {
            if (!IsShown) return;
            var cam = Camera.main;
            if (cam != null && dim != null) FollowHead(cam.transform);
        }

        // 손가락 끝으로 버튼 누르기
        private void Update()
        {
            if (!IsShown || button == null) return;
            float now = Time.time;
            if (now >= nextHandRefresh) { nextHandRefresh = now + 2f; hands.Clear(); hands.AddRange(FindObjectsByType<Hand>(FindObjectsSortMode.None)); }
            bool touching = false;
            var half = s.EndButtonSize * 0.5f;
            foreach (var hd in hands)
            {
                if (hd == null || !hd.isActiveAndEnabled || !hd.IsTrackedDataValid || !hd.GetJointPose(HandJointId.HandIndexTip, out var pose)) continue;
                var l = button.InverseTransformPoint(pose.position); // 로컬 -z = 플레이어 쪽
                if (Mathf.Abs(l.x) < half.x && Mathf.Abs(l.y) < half.y && l.z > -0.02f && l.z < 0.03f) { touching = true; break; }
            }
            if (touching && !pressed && now - lastPress > 0.6f)
            {
                lastPress = now;
                if (s.ButtonClickSound != null) click.PlayOneShot(s.ButtonClickSound);
                Debug.Log("[EndScreen] Replay pressed.");
                ReplayPressed?.Invoke();
            }
            pressed = touching;
            face.color = touching ? s.EndButtonPressedColor : s.EndButtonColor;
            visual.localPosition = new Vector3(0f, 0f, touching ? 0.008f : 0f);
        }
    }
}
