using System;
using System.Collections;
using Classroom.Props;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 게임 시작 장소 안내 (설정: Resources/MRSpaceTools/GameStartSettings.asset)
    //   1) 연구실 문(HandleDoor)을 열어 둔 채로 시작
    //   2) 벽걸이 시계 앞 바닥에 원을 그리고, 그 위에 "여기로 오세요" 글자를 띄움 (항상 플레이어 쪽을 봄)
    //   3) 시계는 1시 50분에 멈춰 있음
    //   +) 화이트보드 오른쪽의 재생 버튼을 누르면 안내 대사(start_line)와 함께 원·글자가 나타남.
    //      누른 뒤엔 새로고침(다시 듣기) 버튼으로 바뀜 (StartLineButton)
    //   4) 플레이어(머리)가 원 안에 들어오면 표시를 숨기고 문을 쾅 닫고 시계가 흐르기 시작(째깍 소리),
    //      잠시 뒤 우주복 캐릭터가 "어 저거 닫히면 못 나가는데" (3D 소리) → GameStarted 이벤트
    public sealed class GameStartFlow : MonoBehaviour
    {
        public static bool HasStarted { get; private set; }
        public static event Action GameStarted;   // 다음 게임 단계는 여기에 연결

        private GameStartSettings settings;
        private MRUK kit;
        private Transform clock;
        private WallClock clockHands;
        private StartLineButton button;
        private AudioSource bgm;
        private float bgmVolume;
        private Vector3 startSpot;
        private HandleDoor door;
        private GameObject marker;
        private Transform ring, label;
        private float labelBaseY;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            HasStarted = false;
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("Game start flow").AddComponent<GameStartFlow>();
        }

        private IEnumerator Start()
        {
            settings = Resources.Load<GameStartSettings>("MRSpaceTools/GameStartSettings");
            if (settings == null || !settings.Enabled) yield break;
            while (MRUK.Instance == null) yield return null;
            kit = MRUK.Instance;
            kit.RegisterSceneLoadedCallback(() => StartCoroutine(Setup()));
        }

        private IEnumerator Setup()
        {
            if (marker != null || HasStarted) yield break;
            StartCoroutine(DuckBgm());
            // 시계·문이 만들어질 때까지 기다림 (최대 15초). 시계는 생기자마자 멈추도록 매 프레임 확인
            for (float t = 0f; t < 15f && (clock == null || door == null); t += Time.deltaTime)
            {
                if (clock == null) { var c = GameObject.Find(settings.ClockObjectName); if (c != null) { clock = c.transform; FreezeClock(); } }
                if (door == null) door = FindDoor();
                if (clock == null || door == null) yield return null;
            }
            if (door != null) door.SetOpen(settings.DoorStartOpenAngle);
            else Debug.LogWarning("[GameStart] Door (HandleDoor) not found; door stays as is.");
            if (clock == null) { Debug.LogWarning($"[GameStart] '{settings.ClockObjectName}' not found; start marker not shown."); yield break; }
            BuildMarker();
            Debug.Log($"[GameStart] Start marker placed at {marker.transform.position}.");
            BuildButton();
            // 재생 버튼을 누르기 전까지 원·글자를 숨김 (버튼을 못 만들었으면 바로 보여 줌)
            marker.SetActive(button == null);
        }

        // 화이트보드 오른쪽 벽에 재생 버튼
        private void BuildButton()
        {
            if (settings.PlaySprite == null || button != null) return;
            var boardGo = GameObject.Find(settings.ButtonBesideName); // 켜져 있는 화이트보드
            if (boardGo == null) { Debug.LogWarning($"[GameStart] '{settings.ButtonBesideName}' not found; start line button not placed."); return; }
            var anchor = boardGo.GetComponentInParent<MRUKAnchor>();
            var room = anchor != null ? anchor.Room : kit.GetCurrentRoom();
            button = StartLineButton.CreateBesideBoard(settings, boardGo.transform, room);
        }

        private Vector3 DoorPosition()
        {
            var r = door.Leaf != null ? door.Leaf.GetComponentInChildren<Renderer>() : null;
            return r != null ? r.bounds.center : door.transform.position;
        }

        // 배경음악(팀원 ClassroomBackgroundMusic)을 시작 전엔 작게
        private IEnumerator DuckBgm()
        {
            for (float t = 0f; t < 10f && bgm == null; t += 0.1f)
            {
                var m = FindFirstObjectByType<ClassroomBackgroundMusic>();
                if (m != null) bgm = m.GetComponent<AudioSource>();
                if (bgm == null) yield return new WaitForSeconds(0.1f);
            }
            if (bgm == null || HasStarted) yield break;
            bgmVolume = bgm.volume;
            bgm.volume = bgmVolume * settings.BgmDuckFactor;
            Debug.Log($"[GameStart] BGM ducked {bgmVolume:F2} -> {bgm.volume:F2}.");
        }

        private IEnumerator RestoreBgm(float wait)
        {
            if (bgm == null) yield break;
            yield return new WaitForSeconds(wait);
            float from = bgm.volume;
            for (float t = 0f; t < settings.BgmRestoreFade; t += Time.deltaTime)
            {
                bgm.volume = Mathf.Lerp(from, bgmVolume, t / settings.BgmRestoreFade);
                yield return null;
            }
            bgm.volume = bgmVolume;
            Debug.Log($"[GameStart] BGM restored to {bgmVolume:F2}.");
        }

        // 문이 쾅 닫힌 뒤 우주복 캐릭터 머리 위치에서 대사 (3D 공간 음향)
        private IEnumerator AstronautLine()
        {
            if (settings.AstronautLine == null) { StartCoroutine(RestoreBgm(0.5f)); yield break; }
            yield return new WaitForSeconds(0.35f + settings.AstronautLineDelay); // 문이 닫히는 시간 + 여유
            if (!PlayAstronaut(settings, settings.AstronautLine, startSpot)) { StartCoroutine(RestoreBgm(0f)); yield break; }
            StartCoroutine(RestoreBgm(settings.AstronautLine.length));
        }

        // 우주복 캐릭터 머리 위치에서 대사 (3D 공간 음향) + 자막(캐릭터가 화면 밖이면 그쪽으로)
        // listenSpot: 플레이어가 들을 곳. 거기까지는 거리로 작아지지 않고, 크기는 원래 설정(0.8m까지 최대, 이후 거리에 반비례)의
        // AstronautLoudnessAtSpot배
        public static bool PlayAstronaut(GameStartSettings settings, AudioClip clip, Vector3 listenSpot)
        {
            if (settings == null || clip == null) return false;
            var who = GameObject.Find(settings.AstronautName);
            if (who == null)
                foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    if (t.name == settings.AstronautName) { who = t.gameObject; break; }
            if (who == null) { Debug.LogWarning($"[GameStart] '{settings.AstronautName}' not found; astronaut line {clip.name} not played."); return false; }
            var b = new Bounds(who.transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in who.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            var mouth = new GameObject("Astronaut voice " + clip.name);
            mouth.transform.SetParent(who.transform, false);
            mouth.transform.position = any ? new Vector3(b.center.x, b.max.y - 0.12f, b.center.z) : who.transform.position + Vector3.up * 1.2f;
            float d = Vector3.Distance(mouth.transform.position, listenSpot);
            float oldLevel = Mathf.Min(1f, 0.8f / Mathf.Max(d, 0.01f));
            float gainDb = Mathf.Clamp(settings.AstronautGainDb + 20f * Mathf.Log10(settings.AstronautLoudnessAtSpot * oldLevel), 0f, 24f);
            float minDist = Mathf.Max(d + 0.5f, 0.8f);
            var src = SpatialAudio.Create(mouth, settings.AstronautVolume, minDist, minDist + 15f, gainDb);
            src.clip = clip;
            src.Play();
            Subtitles.ShowFor(clip, mouth.transform);
            Destroy(mouth, clip.length + 1f);
            Debug.Log($"[GameStart] Astronaut line {clip.name} played at {mouth.transform.position} ({d:F2} m from the listening spot, flat to {minDist:F2} m, +{gainDb:F1} dB).");
            return true;
        }

        // 시계를 정해진 시각(1시 50분)에 멈춰 둠 → 시작하면 그 시각부터 흐르며 초침 소리가 남
        private void FreezeClock()
        {
            clockHands = clock.GetComponentInChildren<WallClock>();
            if (clockHands == null) { Debug.LogWarning("[GameStart] WallClock not found on the clock prop."); return; }
            clockHands.Mode = WallClock.TimeMode.Manual;
            clockHands.Running = false; // 멈춰 있는 동안은 초침 소리도 안 남 (WallClock이 알아서 끔)
            clockHands.SetTime(settings.ClockHour, settings.ClockMinute, 0);
        }

        private HandleDoor FindDoor()
        {
            var all = FindObjectsByType<HandleDoor>(FindObjectsSortMode.None);
            foreach (var d in all) if (d.LockId == settings.DoorLockId) return d;
            return all.Length > 0 ? all[0] : null;
        }

        // 시계 앞, 벽에서 DistanceFromWall 떨어진 실제 바닥 위 (QR 교정으로 시계가 움직이면 따라감)
        private Vector3 SpotPosition()
        {
            var anchor = clock.GetComponentInParent<MRUKAnchor>();
            var fwd = anchor != null ? anchor.transform.forward : clock.forward; // 벽 앵커 +Z = 방 안쪽
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            var p = clock.position + fwd.normalized * settings.DistanceFromWall;
            var room = anchor != null ? anchor.Room : kit.GetCurrentRoom();
            p.y = FloorCorrection.FloorY(room) + 0.005f;
            return p;
        }

        private void BuildMarker()
        {
            marker = new GameObject("Game start marker");
            marker.transform.position = SpotPosition();

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", settings.RingColor);
            mat.color = settings.RingColor;
            var r = new GameObject("Ring");
            r.transform.SetParent(marker.transform, false);
            r.AddComponent<MeshFilter>().sharedMesh = RingMesh(settings.Radius, settings.RingWidth, 96);
            r.AddComponent<MeshRenderer>().sharedMaterial = mat;
            ring = r.transform;

            label = new GameObject("Label").transform;
            label.SetParent(marker.transform, false);
            labelBaseY = settings.TextHeight;
            label.localPosition = new Vector3(0f, labelBaseY, 0f);
            var font = settings.Font != null ? settings.Font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // 그림자(뒤) + 글자(앞): 밝은 곳에서도 잘 보이게
            AddText(label, font, settings.ShadowColor, new Vector3(0.006f, -0.006f, 0.004f));
            AddText(label, font, settings.TextColor, Vector3.zero);
        }

        private void AddText(Transform parent, Font font, Color color, Vector3 offset)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = offset;
            var tm = go.AddComponent<TextMesh>();
            tm.font = font; tm.fontSize = 96; tm.characterSize = 1f;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.text = settings.Message; tm.color = color;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            // 글자 높이를 LetterHeight(m)에 맞춤 (TextMesh 기본: 글자 높이 ≈ 0.1 × fontSize × characterSize)
            go.transform.localScale = Vector3.one * (settings.LetterHeight / (0.1f * tm.fontSize));
        }

        private static Mesh RingMesh(float radius, float width, int seg)
        {
            var v = new Vector3[seg * 2];
            var tris = new int[seg * 12];
            float r0 = radius - width * 0.5f, r1 = radius + width * 0.5f;
            for (int i = 0; i < seg; i++)
            {
                var a = i * Mathf.PI * 2f / seg;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v[i * 2] = d * r0; v[i * 2 + 1] = d * r1;
                int j = (i + 1) % seg, k = i * 12;
                int a0 = i * 2, a1 = i * 2 + 1, b0 = j * 2, b1 = j * 2 + 1;
                // 위에서 보이는 면 + 아래 면 (양면)
                tris[k] = a0; tris[k + 1] = b0; tris[k + 2] = a1;
                tris[k + 3] = a1; tris[k + 4] = b0; tris[k + 5] = b1;
                tris[k + 6] = a0; tris[k + 7] = a1; tris[k + 8] = b0;
                tris[k + 9] = a1; tris[k + 10] = b1; tris[k + 11] = b0;
            }
            var m = new Mesh { name = "Start ring", vertices = v, triangles = tris };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private void Update()
        {
            if (marker == null || HasStarted || clock == null) return;
            if (!marker.activeSelf)
            {
                if (button == null || !button.WasPressed) return;
                marker.SetActive(true);
                Debug.Log("[GameStart] Start marker shown after the button press.");
            }
            var cam = Camera.main;
            if (cam == null) return;
            marker.transform.position = SpotPosition();

            // 글자는 위아래로 살짝 떠다니며 항상 플레이어 쪽을 봄 (좌우 회전만)
            label.localPosition = new Vector3(0f, labelBaseY + Mathf.Sin(Time.time * 2f) * 0.03f, 0f);
            var toText = label.position - cam.transform.position;
            toText.y = 0f;
            if (toText.sqrMagnitude > 1e-4f) label.rotation = Quaternion.LookRotation(toText.normalized, Vector3.up);
            // 원은 천천히 숨쉬듯
            ring.localScale = Vector3.one * (1f + Mathf.Sin(Time.time * 3f) * 0.04f);

            var d = cam.transform.position - marker.transform.position;
            d.y = 0f;
            if (d.magnitude <= settings.Radius) Begin();
        }

        private void Begin()
        {
            HasStarted = true;
            startSpot = marker.transform.position + Vector3.up * 1.6f; // 원 안에 선 사람의 귀 높이
            Destroy(marker);
            marker = null;
            if (door != null) door.Slam(settings.SlamSound, settings.SlamVolume, settings.SlamGainDb);
            if (clockHands != null) { clockHands.Speed = 1f; clockHands.Running = true; } // 시계가 다시 흐르고 째깍 소리 시작
            if (door != null) StartCoroutine(AstronautLine());
            Debug.Log("[GameStart] Player reached the start spot; door slammed.");
            GameStarted?.Invoke();
        }
    }
}
