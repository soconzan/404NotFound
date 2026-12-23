using System;
using Classroom.Props;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 문이 쾅 닫힌 뒤(게임 시작) 교실 문 잠금이 풀리기 전까지, 플레이어가 가상 문을 뚫고 복도(방 B) 쪽으로 머리를 넣으면
    // 시야 전체를 검게 덮고 "잠금 해제 후 진행하세요"를 띄움. 교실 쪽으로 돌아오면 걷힘. 잠금이 풀리면 꺼짐.
    //   문 너머 판정: 문(QR 교정으로 옮겨진 위치) 면보다 복도 쪽으로 10cm 넘게 + 문 옆 1.2m 안,
    //   또는 스캔한 복도(방 B) 안이면서 교실(방 A) 밖
    public sealed class LockedDoorBlackout : MonoBehaviour
    {
        public const string Message = "잠금 해제 후 진행하세요";
        private const float Depth = 0.10f;    // 문 면에서 복도 쪽으로 이만큼 넘어가면
        private const float Side = 1.2f;      // 문 가운데에서 좌우로 이 안
        private const float Distance = 0.3f;  // 눈앞 30cm에 덮개
        private const float Fade = 0.15f;     // 덮이고 걷히는 시간(초)
        private const int Sort = 33000;       // 자막·종료 화면보다 위

        private GameStartSettings s;
        private SharedDoorPlacement placement;
        private HandleDoor door;
        private MRUKRoom roomA, roomB;
        private Transform cover;
        private SpriteRenderer black;
        private TextMesh text;
        private float amount, nextSearch;
        private bool wasDark;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("Locked door blackout").AddComponent<LockedDoorBlackout>();
        }

        private void Awake()
        {
            s = Resources.Load<GameStartSettings>("MRSpaceTools/GameStartSettings");
            placement = Resources.Load<SharedDoorPlacement>("MRSpaceTools/SharedDoorPlacement");
            Build();
        }

        private void Build()
        {
            cover = new GameObject("Cover").transform;
            cover.SetParent(transform, false);
            var tex = Texture2D.whiteTexture;
            black = new GameObject("Black").AddComponent<SpriteRenderer>();
            black.transform.SetParent(cover, false);
            black.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            black.transform.localScale = new Vector3(3f, 3f, 1f); // 30cm 앞 3m × 3m → 시야 전체
            black.sortingOrder = Sort;
            var tGo = new GameObject("Message");
            tGo.transform.SetParent(cover, false);
            tGo.transform.localPosition = new Vector3(0f, 0f, -0.001f);
            text = tGo.AddComponent<TextMesh>();
            var font = s != null ? (s.EndFont != null ? s.EndFont : s.Font) : null;
            if (font != null) { text.font = font; tGo.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            text.text = Message;
            text.fontSize = 64; text.characterSize = 1f;
            text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
            tGo.GetComponent<MeshRenderer>().sortingOrder = Sort + 1;
            tGo.transform.localScale = Vector3.one * (0.018f / (0.1f * text.fontSize)); // 30cm 앞 글자 1.8cm (1m 앞 6cm 정도)
            SetAmount(0f);
            cover.gameObject.SetActive(false);
        }

        private void Update()
        {
            bool active = s != null && GameStartFlow.HasStarted && !DoorLockRegistry.IsUnlocked(s.DoorLockId);
            var cam = Camera.main;
            bool dark = active && cam != null && Beyond(cam.transform.position);
            if (dark != wasDark) { wasDark = dark; Debug.Log(dark ? "[Blackout] Player went through the locked door; view blacked out." : "[Blackout] Player back in the classroom."); }
            amount = Mathf.MoveTowards(amount, dark ? 1f : 0f, Time.deltaTime / Fade);
            cover.gameObject.SetActive(amount > 0f);
            if (amount > 0f) SetAmount(amount);
        }

        private void LateUpdate()
        {
            if (!cover.gameObject.activeSelf) return;
            var cam = Camera.main;
            if (cam == null) return;
            var head = cam.transform;
            cover.SetPositionAndRotation(head.position + head.forward * Distance, Quaternion.LookRotation(head.forward, head.up));
        }

        private void SetAmount(float a)
        {
            black.color = new Color(0f, 0f, 0f, a);
            text.color = new Color(1f, 1f, 1f, a);
        }

        // 머리가 잠긴 문 너머(복도 쪽)에 있는지
        private bool Beyond(Vector3 head)
        {
            if (Time.time >= nextSearch && (door == null || roomA == null || roomB == null))
            {
                nextSearch = Time.time + 1f;
                if (door == null)
                    foreach (var d in FindObjectsByType<HandleDoor>(FindObjectsSortMode.None))
                        if (d.LockId == s.DoorLockId) { door = d; break; }
                if (MRUK.Instance != null && placement != null)
                    foreach (var r in MRUK.Instance.Rooms)
                    {
                        if (r == null || r.Anchor == null) continue;
                        var id = r.Anchor.Uuid.ToString();
                        if (string.Equals(id, placement.RoomUuidA, StringComparison.OrdinalIgnoreCase)) roomA = r;
                        if (string.Equals(id, placement.RoomUuidB, StringComparison.OrdinalIgnoreCase)) roomB = r;
                    }
            }
            if (door != null)
            {
                var l = door.transform.InverseTransformPoint(head); // 문 +z = 교실(방 A) 쪽
                if (l.z < -Depth && Mathf.Abs(l.x) < Side) return true;
            }
            if (roomB != null && roomB.IsPositionInRoom(head, false) && (roomA == null || !roomA.IsPositionInRoom(head, false))) return true;
            return false;
        }
    }
}
