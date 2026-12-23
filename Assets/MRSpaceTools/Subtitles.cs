using System.Collections.Generic;
using UnityEngine;

namespace Classroom.SpaceTools
{
    // 영화 자막처럼 시야 가운데 아래에 대사 자막을 띄웁니다 (설정: SubtitleSettings)
    //   Subtitles.ShowFor(clip)       : 설정의 대사 목록에서 이 소리의 자막을 소리 길이만큼 표시
    //   Subtitles.Show(text, seconds) : 직접 표시. '/'로 나눈 토막은 대사 길이 안에서 차례로 표시
    public sealed class Subtitles : MonoBehaviour
    {
        private static Subtitles instance;
        private static SubtitleSettings settings;

        private TextMesh text;
        private Transform bg;
        private float hideAt;

        // speaker: 말하는 캐릭터(입 위치). 캐릭터가 시야 밖이면 자막을 그쪽(좌우)으로 옮겨 보여 줌. null = 플레이어 대사(가운데)
        public static void ShowFor(AudioClip clip, Transform speaker = null)
        {
            if (clip == null || !Load()) return;
            if (instance == null) instance = new GameObject("Subtitles").AddComponent<Subtitles>();
            instance.speaker = speaker;
            foreach (var l in settings.Lines)
                if (l != null && l.Clip == clip && !string.IsNullOrWhiteSpace(l.Text)) { Show(l.Text, clip.length, l.CueTimes); return; }
        }

        // 문장을 '/'로 나누면 한 토막씩 차례로 보여 줌 (토막마다 글자 수에 비례해 시간 배분)
        public static void Show(string message, float seconds) => Show(message, seconds, null);

        public static void Show(string message, float seconds, float[] cueTimes)
        {
            if (!Load() || string.IsNullOrWhiteSpace(message)) return;
            if (instance == null) instance = new GameObject("Subtitles").AddComponent<Subtitles>();
            var cues = new List<string>();
            foreach (var c in message.Split('/')) if (!string.IsNullOrWhiteSpace(c)) cues.Add(c.Trim());
            if (instance.sequence != null) instance.StopCoroutine(instance.sequence);
            instance.sequence = null;
            if (cues.Count <= 1) { instance.Display(cues.Count == 1 ? cues[0] : message, seconds + settings.Linger); return; }
            if (!instance.gameObject.activeSelf) { instance.gameObject.SetActive(true); instance.Follow(1f); } // 코루틴은 켜진 오브젝트에서만 돎
            instance.sequence = instance.StartCoroutine(cueTimes != null && cueTimes.Length == cues.Count
                ? instance.Timed(cues, cueTimes, seconds)
                : instance.Sequence(cues, seconds));
        }

        private Coroutine sequence;
        private Transform speaker;
        private float side; // -1 왼쪽 ~ +1 오른쪽 (부드럽게 바뀜)

        // 토막마다 정해진 시각(대사 소리 분석값)에 바꿈. 다음 토막 시작까지 보여 주고, 마지막은 소리 끝 + Linger
        private System.Collections.IEnumerator Timed(List<string> cues, float[] times, float seconds)
        {
            float start = Time.time;
            hideAt = float.MaxValue;
            text.text = ""; FitBackground(); // 첫 토막 전엔 아무것도 안 보이게
            for (int i = 0; i < cues.Count; i++)
            {
                float wait = start + times[i] - Time.time;
                if (wait > 0f) yield return new WaitForSeconds(wait);
                float until = i + 1 < cues.Count ? times[i + 1] + 0.1f : seconds + settings.Linger;
                Display(cues[i], start + until - Time.time);
            }
            sequence = null;
        }

        private System.Collections.IEnumerator Sequence(List<string> cues, float seconds)
        {
            float total = 0f;
            foreach (var c in cues) total += c.Replace(" ", "").Length + 2f; // 짧은 토막도 최소 시간
            for (int i = 0; i < cues.Count; i++)
            {
                float d = seconds * (cues[i].Replace(" ", "").Length + 2f) / total;
                bool last = i == cues.Count - 1;
                Display(cues[i], d + (last ? settings.Linger : 0.2f));
                yield return new WaitForSeconds(d);
            }
            sequence = null;
        }

        public static void Hide() { if (instance != null) instance.hideAt = 0f; }

        private static bool Load()
        {
            if (settings == null) settings = Resources.Load<SubtitleSettings>("MRSpaceTools/SubtitleSettings");
            return settings != null;
        }

        private void Awake()
        {
            var font = settings.Font != null ? settings.Font : SystemGothic();
            // 배경: 반투명 검은 띠
            var bgGo = new GameObject("Background");
            bgGo.transform.SetParent(transform, false);
            var sr = bgGo.AddComponent<SpriteRenderer>();
            var tex = Texture2D.whiteTexture;
            sr.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            sr.color = settings.BackgroundColor;
            sr.sortingOrder = 32000; // 종료 화면 검정 막(31000)보다 위
            bg = bgGo.transform;
            // 글자
            var tGo = new GameObject("Text");
            tGo.transform.SetParent(transform, false);
            tGo.transform.localPosition = new Vector3(0f, 0f, -0.001f);
            text = tGo.AddComponent<TextMesh>();
            text.font = font; text.fontSize = 64; text.characterSize = 1f;
            text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
            text.color = settings.TextColor;
            var mr = tGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.sortingOrder = 32001;
            tGo.transform.localScale = Vector3.one * (settings.LetterHeight / (0.1f * text.fontSize)); // TextMesh 한 줄 ≈ 0.1 × fontSize
            gameObject.SetActive(false);
        }

        // 기기에 있는 고딕(산세리프) 한글 글꼴. Quest(안드로이드)는 Noto Sans CJK가 기본
        private static Font SystemGothic()
        {
            var names = new[] { "Noto Sans CJK KR", "NotoSansCJK-Regular", "Noto Sans KR", "NanumGothic", "Apple SD Gothic Neo", "Malgun Gothic", "sans-serif" };
            try
            {
                var f = Font.CreateDynamicFontFromOSFont(names, 64);
                if (f != null) return f;
            }
            catch { }
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        private void Display(string message, float seconds)
        {
            text.text = Wrap(message.Trim(), Mathf.Max(6, settings.MaxCharsPerLine));
            hideAt = Time.time + seconds;
            bool wasHidden = !gameObject.activeSelf;
            gameObject.SetActive(true);
            if (wasHidden) Follow(1f);
            FitBackground();

        }

        // 배경 상자를 글자에 맞춤. 글자 메시 자체 좌표(localBounds)로 재서 머리 방향과 상관없이 정확
        // (예전: 월드 좌표 축 상자로 재서 고개를 돌리면 크기가 틀어졌고, 글자 메시가 새로 만들어지기 전 값을 쓰기도 했음)
        private void FitBackground()
        {
            if (string.IsNullOrEmpty(text.text)) { bg.localScale = Vector3.zero; return; }
            var mr = text.GetComponent<MeshRenderer>();
            var lb = mr.localBounds;                       // 글자 Transform 기준
            var tr = text.transform;
            var center = tr.localPosition + Vector3.Scale(lb.center, tr.localScale);
            var size = Vector3.Scale(lb.size, tr.localScale);
            if (size.x < 1e-4f || size.y < 1e-4f) { bg.localScale = Vector3.zero; return; } // 아직 글자 메시가 안 만들어짐 → 다음 프레임
            float pad = settings.LetterHeight * 0.45f;
            bg.localPosition = new Vector3(center.x, center.y, 0f);
            bg.localScale = new Vector3(size.x + pad * 2f, size.y + pad * 1.4f, 1f);
        }

        // 띄어쓰기 단위로 줄바꿈 (이미 넣은 줄바꿈은 유지)
        private static string Wrap(string s, int max)
        {
            var outLines = new List<string>();
            foreach (var para in s.Split('\n'))
            {
                var line = "";
                foreach (var word in para.Split(' '))
                {
                    if (line.Length > 0 && line.Length + 1 + word.Length > max) { outLines.Add(line); line = word; }
                    else line = line.Length > 0 ? line + " " + word : word;
                }
                outLines.Add(line);
            }
            return string.Join("\n", outLines);
        }

        private void LateUpdate()
        {
            if (Time.time >= hideAt) { gameObject.SetActive(false); speaker = null; side = 0f; return; }
            Follow(1f - Mathf.Exp(-settings.FollowSharpness * Time.deltaTime));
            FitBackground(); // 글자 메시는 렌더링 직전에 갱신되므로 매 프레임 다시 맞춤
        }

        // 머리 앞 Distance, DownAngle만큼 아래. 고개를 기울여도 자막은 수평 유지
        private void Follow(float k)
        {
            var cam = Camera.main;
            if (cam == null) return;
            var head = cam.transform;
            var fwd = head.forward;
            var flat = Vector3.ProjectOnPlane(fwd, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(head.up, Vector3.up);
            var right = Vector3.Cross(Vector3.up, flat.normalized);
            var dir = Quaternion.AngleAxis(settings.DownAngle, right) * fwd;
            // 말하는 캐릭터가 화면 밖이면 그 방향(좌우만)으로 자막을 옮김
            float goal = 0f;
            if (speaker != null)
            {
                var vp = cam.WorldToViewportPoint(speaker.position);
                bool visible = vp.z > 0f && vp.x > 0.05f && vp.x < 0.95f && vp.y > 0.05f && vp.y < 0.95f;
                if (!visible) goal = Vector3.Dot(speaker.position - head.position, right) >= 0f ? 1f : -1f;
            }
            side = k >= 1f ? goal : Mathf.MoveTowards(side, goal, Time.deltaTime * 4f);
            dir = Quaternion.AngleAxis(side * settings.SpeakerSideAngle, Vector3.up) * dir;
            var targetPos = head.position + dir.normalized * settings.Distance;
            var targetRot = Quaternion.LookRotation(targetPos - head.position, Vector3.up);
            transform.position = Vector3.Lerp(transform.position, targetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, k);
        }
    }
}
