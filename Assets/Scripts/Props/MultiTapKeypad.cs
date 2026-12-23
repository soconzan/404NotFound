using System.Collections;
using System.Collections.Generic;
using Oculus.Interaction.Input;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace Classroom.Props
{
    // Assets/Keypad 모델(NavKeypad)을 휴대폰 문자 입력 방식으로 쓰는 키패드. 손가락 끝으로 버튼을 눌러 입력합니다.
    //   2~9: 같은 키를 연달아 누르면 글자가 바뀜 (6 → M, 6 6 → N, 6 6 6 → O). 다른 키를 누르거나 잠시 기다리면 글자 확정.
    //   1: 한 글자 지우기   0: 모두 지우기   ENTER: 확인
    //   맞으면 초록 화면 + 잠금 해제(OnUnlocked), 틀리면 빨간 화면 후 입력 화면으로 돌아감.
    // 원래 에셋의 Keypad(숫자 비밀번호)는 쓰지 않으므로 같은 오브젝트에서 꺼 둡니다.
    // IKeepOriginalMaterials: 앵커 배치 시 가림 재질로 바뀌면 화면 발광색과 글씨가 사라지므로 원래 재질 유지
    public sealed class MultiTapKeypad : MonoBehaviour, Classroom.SpaceTools.IKeepOriginalMaterials
    {
        [Header("정답")]
        [Tooltip("영어 대소문자 구분 없음")]
        public string Answer = "NEXT";
        [Tooltip("맞으면 이 이름의 문 잠금을 풀어 줌 (HandleDoor.LockId와 같게)")]
        public string UnlocksDoorId = "ClassroomDoor";
        public UnityEvent OnUnlocked;
        public UnityEvent OnDenied;

        [Header("입력")]
        [Tooltip("같은 키를 이 시간(초) 안에 다시 누르면 다음 글자로 바뀜")]
        public float MultiTapTimeout = 1.2f;
        public int MaxLength = 9;
        [Tooltip("같은 버튼이 연달아 눌리지 않도록 하는 최소 간격(초)")]
        public float PressCooldown = 0.2f;

        [Header("화면")]
        public string GrantedText = "OPEN";
        public string DeniedText = "ERROR";
        public float DeniedTime = 1f;
        [Range(0f, 5f)] public float ScreenIntensity = 2.5f;
        public Color ScreenNormalColor = new Color(0.98f, 0.50f, 0.032f, 1f);
        public Color ScreenDeniedColor = new Color(1f, 0f, 0f, 1f);
        public Color ScreenGrantedColor = new Color(0f, 0.62f, 0.07f, 1f);

        [Header("효과음 (3D 공간 음향, 비워 두면 소리 없음)")]
        public AudioClip ClickSound;
        public AudioClip GrantedSound;
        public AudioClip DeniedSound;
        [Range(0f, 1f)] public float SoundVolume = 1f;
        [Range(0f, 20f)] public float SoundGainBoostDb = 6f; // Meta XR Audio(HRTF) 공간화로 작아지는 만큼 보정
        public float SoundMinDistance = 0.3f;
        public float SoundMaxDistance = 4f;

        [Header("손가락 누르기")]
        [Tooltip("버튼 앞면을 이 깊이(m)만큼 넘어가면 눌림")]
        public float PressDepth = 0.004f;
        [Tooltip("버튼 앞으로 이 거리(m) 이상 손가락을 떼야 다시 누를 수 있음")]
        public float ReleaseDistance = 0.01f;
        [Tooltip("버튼 크기보다 이 배율만큼 넓게 판정")]
        public float HitScale = 1.15f;
        public float ButtonTravel = 0.0025f;

        [Header("참조 (비워 두면 자식에서 이름으로 찾음)")]
        public TMP_Text Display;
        public Renderer Panel;
        public AudioSource Audio;

        static readonly string[] Letters = { "", "", "ABC", "DEF", "GHI", "JKL", "MNO", "PQRS", "TUV", "WXYZ" };

        sealed class Button
        {
            public string Value;
            public Transform T;
            public BoxCollider Box;
            public Vector3 RestLocal;
            public bool Pressed;
            public float LastPress = -10f;
        }

        private readonly List<Button> buttons = new List<Button>();
        private readonly List<Hand> hands = new List<Hand>();
        private float nextHandRefresh;

        private string committed = "";
        private int pendingKey = -1, pendingIndex;
        private float lastTapTime;
        private bool busy;

        public bool IsUnlocked { get; private set; }
        // 어느 키패드든 맞춰서 풀렸을 때 (게임 성공 판정 등)
        public static event System.Action<MultiTapKeypad> Unlocked;
        public string CurrentText => committed + PendingChar;
        private string PendingChar => pendingKey >= 2 ? Letters[pendingKey][pendingIndex].ToString() : "";

        private void Awake()
        {
            // 원래 에셋의 숫자 키패드 로직은 끔 (버튼 모델·화면·소리만 재사용)
            foreach (var mb in GetComponents<MonoBehaviour>())
                if (mb != this && mb.GetType().FullName == "NavKeypad.Keypad") mb.enabled = false;
            if (Display == null) Display = GetComponentInChildren<TMP_Text>(true);
            if (Panel == null)
            {
                var panel = FindChild("panel"); // Unity 오브젝트에는 ?. 대신 == null 확인
                if (panel != null) Panel = panel.GetComponent<Renderer>();
            }
            // 에셋에 들어 있던 2D AudioSource 대신 키패드 위치에서 나는 3D 소리 사용
            if (Audio == null && (ClickSound != null || GrantedSound != null || DeniedSound != null))
                Audio = SpatialAudio.Create(gameObject, SoundVolume, SoundMinDistance, SoundMaxDistance, SoundGainBoostDb);

            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("bttn")) continue;
                var v = t.name.Substring(4);
                var value = v == "Enter" ? "enter" : v;
                if (value != "enter" && (value.Length != 1 || !char.IsDigit(value[0]))) continue;
                buttons.Add(new Button { Value = value, T = t, Box = t.GetComponent<BoxCollider>(), RestLocal = t.localPosition });
            }
        }

        private void Start()
        {
            SetScreen(ScreenNormalColor);
            Refresh();
        }

        // ---------- 손가락 감지 ----------
        private void Update()
        {
            if (Time.time >= nextHandRefresh)
            {
                nextHandRefresh = Time.time + 2f;
                hands.Clear();
                hands.AddRange(FindObjectsByType<Hand>(FindObjectsSortMode.None));
            }

            // 손가락 끝 위치들
            tips.Clear();
            foreach (var h in hands)
                if (h != null && h.isActiveAndEnabled && h.IsTrackedDataValid && h.GetJointPose(HandJointId.HandIndexTip, out var pose))
                    tips.Add(pose.position);

            foreach (var b in buttons)
            {
                if (b.Box == null) continue;
                var half = b.Box.size * 0.5f;
                var front = b.Box.center.z - half.z; // 버튼 앞면(로컬 -Z 쪽). 누르는 방향 = 로컬 +Z
                var lossy = b.T.lossyScale.z;
                bool inside = false, away = true;
                foreach (var tip in tips)
                {
                    var p = b.T.InverseTransformPoint(tip);
                    var p0 = p - b.Box.center;
                    var inArea = Mathf.Abs(p0.x) <= half.x * HitScale && Mathf.Abs(p0.y) <= half.y * HitScale;
                    var depth = (p.z - front) * lossy; // 월드 m, +면 앞면을 넘어 들어감
                    if (inArea && depth > PressDepth && depth < PressDepth + 0.05f) inside = true;
                    if (inArea && depth > -ReleaseDistance) away = false;
                }
                if (!b.Pressed && inside && Time.time - b.LastPress > PressCooldown)
                {
                    b.Pressed = true;
                    b.LastPress = Time.time;
                    StartCoroutine(Animate(b));
                    Press(b.Value);
                }
                else if (b.Pressed && away) b.Pressed = false;
            }

            // 같은 키를 다시 누르지 않고 기다리면 글자 확정
            if (pendingKey >= 2 && Time.time - lastTapTime > MultiTapTimeout) { CommitPending(); Refresh(); }
        }

        private readonly List<Vector3> tips = new List<Vector3>();

        private IEnumerator Animate(Button b)
        {
            var down = b.RestLocal + new Vector3(0f, 0f, ButtonTravel / Mathf.Max(b.T.parent.lossyScale.z, 1e-4f));
            for (float t = 0f; t < 0.08f; t += Time.deltaTime) { b.T.localPosition = Vector3.Lerp(b.RestLocal, down, t / 0.08f); yield return null; }
            yield return new WaitForSeconds(0.08f);
            for (float t = 0f; t < 0.08f; t += Time.deltaTime) { b.T.localPosition = Vector3.Lerp(down, b.RestLocal, t / 0.08f); yield return null; }
            b.T.localPosition = b.RestLocal;
        }

        // ---------- 입력 처리 (다른 스크립트에서도 호출 가능) ----------
        public void Press(string value)
        {
            Play(ClickSound);
            if (busy || IsUnlocked) return;
            if (value == "enter") { CommitPending(); Check(); return; }
            int d = value[0] - '0';
            if (d == 1) { if (pendingKey >= 2) pendingKey = -1; else if (committed.Length > 0) committed = committed.Substring(0, committed.Length - 1); }
            else if (d == 0) { committed = ""; pendingKey = -1; }
            else
            {
                if (pendingKey == d && Time.time - lastTapTime <= MultiTapTimeout)
                    pendingIndex = (pendingIndex + 1) % Letters[d].Length;
                else
                {
                    CommitPending();
                    if (committed.Length >= MaxLength) { Refresh(); return; }
                    pendingKey = d;
                    pendingIndex = 0;
                }
                lastTapTime = Time.time;
            }
            Refresh();
        }

        private void CommitPending()
        {
            if (pendingKey < 2) return;
            if (committed.Length < MaxLength) committed += PendingChar;
            pendingKey = -1;
        }

        private void Check()
        {
            var ok = string.Equals(committed.Trim(), Answer.Trim(), System.StringComparison.OrdinalIgnoreCase);
            StartCoroutine(ok ? Granted() : Denied());
        }

        private IEnumerator Granted()
        {
            IsUnlocked = true;
            DoorLockRegistry.Unlock(UnlocksDoorId);
            SetText(GrantedText);
            SetScreen(ScreenGrantedColor);
            Play(GrantedSound);
            OnUnlocked?.Invoke();
            Unlocked?.Invoke(this);
            yield break;
        }

        private IEnumerator Denied()
        {
            busy = true;
            SetText(DeniedText);
            SetScreen(ScreenDeniedColor);
            Play(DeniedSound);
            OnDenied?.Invoke();
            yield return new WaitForSeconds(DeniedTime);
            committed = "";
            pendingKey = -1;
            SetScreen(ScreenNormalColor);
            busy = false;
            Refresh();
        }

        private void Refresh() => SetText(CurrentText);

        private void SetText(string s)
        {
            if (Display != null) Display.text = s;
        }

        private void SetScreen(Color c)
        {
            if (Panel != null) Panel.material.SetVector("_EmissionColor", c * ScreenIntensity);
        }

        private void Play(AudioClip clip)
        {
            if (Audio != null && clip != null) Audio.PlayOneShot(clip);
        }

        private Transform FindChild(string n)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == n) return t;
            return null;
        }
    }
}
