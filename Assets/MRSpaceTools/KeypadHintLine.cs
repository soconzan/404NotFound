using Classroom.Props;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 태블릿 비밀번호를 푼 뒤, 플레이어가 문 키패드 앞에 10초 넘게 머무르면
    // 우주복 캐릭터가 "다음으로 넘어가면 되는데" (태블릿의 NextAstronautLine, 3D 소리 + 자막). 한 번만.
    // 거리·시간 설정: GameStartSettings (KeypadHintDistance, KeypadHintSeconds)
    public sealed class KeypadHintLine : MonoBehaviour
    {
        private GameStartSettings settings;
        private TabletPasswordKeypad tablet;
        private Transform keypad;
        private float stay;
        private float nextSearch;
        private bool played;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("Keypad hint line").AddComponent<KeypadHintLine>();
        }

        private void Awake() => settings = Resources.Load<GameStartSettings>("MRSpaceTools/GameStartSettings");
        private void OnEnable() => TabletPasswordKeypad.Unlocked += OnUnlocked;
        private void OnDisable() => TabletPasswordKeypad.Unlocked -= OnUnlocked;

        private void OnUnlocked(TabletPasswordKeypad t)
        {
            tablet = t;
            stay = 0f;
            Debug.Log("[KeypadHint] Tablet unlocked; waiting for the player to stay at the door keypad.");
        }

        private void Update()
        {
            if (played || tablet == null || settings == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            if (keypad == null)
            {
                if (Time.time < nextSearch) return;
                nextSearch = Time.time + 1f;
                var go = GameObject.Find(SharedDoorBuilder.KeypadName);
                if (go == null) return;
                keypad = go.transform;
            }
            var head = cam.transform.position;
            var flat = head - keypad.position; flat.y = 0f;
            if (flat.magnitude > settings.KeypadHintDistance) { stay = 0f; return; } // 벗어나면 처음부터
            stay += Time.deltaTime;
            if (stay < settings.KeypadHintSeconds) return;
            played = true;
            GameStartFlow.PlayAstronaut(settings, tablet.NextAstronautLine, head);
            Debug.Log($"[KeypadHint] Player stayed {settings.KeypadHintSeconds:F0} s at the door keypad after unlocking the tablet.");
        }
    }
}
