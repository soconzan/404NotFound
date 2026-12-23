using System;
using System.Collections;
using Classroom.Props;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 성공(제한 시간 안에 교실 문 키패드 NEXT) 뒤, 교실 문을 열고 나가 교수님 연구실 문(복도 DOOR_FRAME - B05) 앞에 가면
    // 문 너머(연구실 안)에서 들리는 소리로 "교수님 연구실" 음성을 재생 (한 번).
    //   문 너머 느낌: 소리 위치를 문 뒤쪽에 두고 고음을 깎아(먹먹하게) 재생
    // 설정: GameStartSettings (OfficeDoorAnchorUuid, OfficeLine, OfficeTriggerDistance ...)
    public sealed class OfficeDoorVoice : MonoBehaviour
    {
        private GameStartSettings s;
        private MRUKAnchor door;
        private bool played;
        private float nextSearch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (SceneManager.GetActiveScene().name != "SampleScene") return;
            new GameObject("Office door voice").AddComponent<OfficeDoorVoice>();
        }

        private void Awake()
        {
            s = Resources.Load<GameStartSettings>("MRSpaceTools/GameStartSettings");
            if (s != null && s.OfficeLine != null) s.OfficeLine.LoadAudioData();
            if (s != null && s.SuccessBgm != null) s.SuccessBgm.LoadAudioData();
            if (s != null && s.SuccessLine != null) s.SuccessLine.LoadAudioData();
        }

        private void Update()
        {
            if (played || s == null || s.OfficeLine == null || !GameTimer.IsSucceeded) return;
            var cam = Camera.main;
            if (cam == null) return;
            if (door == null)
            {
                if (Time.time < nextSearch) return;
                nextSearch = Time.time + 1f;
                door = FindAnchor(s.OfficeDoorAnchorUuid);
                if (door == null) return;
                Debug.Log($"[OfficeDoor] Office door anchor found at {DoorCenter()}.");
            }
            var center = DoorCenter();
            var outward = Vector3.ProjectOnPlane(door.transform.forward, Vector3.up).normalized; // 문틀 앵커 +z = 복도 쪽
            var head = cam.transform.position;
            var rel = head - center; rel.y = 0f;
            if (rel.magnitude > s.OfficeTriggerDistance || Vector3.Dot(rel, outward) < 0.05f) return; // 복도 쪽, 문 앞
            played = true;
            Play(center, outward);
        }

        private Vector3 DoorCenter()
        {
            if (door.PlaneRect.HasValue) return door.transform.TransformPoint(door.PlaneRect.Value.center);
            return door.transform.position;
        }

        private void Play(Vector3 center, Vector3 outward)
        {
            var go = new GameObject("Office voice (behind the door)");
            go.transform.position = new Vector3(center.x, FloorCorrection.FloorY(door.Room) + 1.5f, center.z) - outward * s.OfficeVoiceBehindDoor;
            var src = SpatialAudio.Create(go, s.OfficeVolume, 1f, 8f, s.OfficeGainDb);
            var lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = s.OfficeMuffleHz; // 문에 막힌 듯 먹먹하게
            src.clip = s.OfficeLine;
            src.Play();
            Subtitles.ShowFor(s.OfficeLine, go.transform);
            Destroy(go, s.OfficeLine.length + 1f);
            Debug.Log($"[OfficeDoor] Player at the office door; playing {s.OfficeLine.name} from behind the door.");
            StartCoroutine(Ending(s.OfficeLine.length));
        }

        // 연구실 대사가 끝나면 → 서서히 bgm success → 잠시 뒤 성공 대사 → Replay 버튼
        private IEnumerator Ending(float officeLength)
        {
            yield return new WaitForSeconds(officeLength + 0.3f);
            if (s.SuccessBgm != null)
            {
                StartCoroutine(GameTimer.SwitchBgm(s.SuccessBgm, 1f, s.SuccessBgmFade));
                yield return new WaitForSeconds(s.SuccessBgmFade);
            }
            yield return new WaitForSeconds(s.SuccessLineDelay);
            if (s.SuccessLine != null)
            {
                var voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 0f;   // 플레이어 대사: 방송처럼
                voice.bypassReverbZones = true;
                voice.volume = s.SuccessLineVolume;
                voice.clip = s.SuccessLine;
                voice.Play();
                Subtitles.ShowFor(s.SuccessLine);
                Debug.Log($"[OfficeDoor] Playing success line {s.SuccessLine.name}.");
                yield return new WaitForSeconds(s.SuccessLine.length + 0.3f);
            }
            EndScreen.ShowReplayButton();
        }

        private static MRUKAnchor FindAnchor(string uuid)
        {
            if (MRUK.Instance == null || !Guid.TryParse(uuid, out var g)) return null;
            foreach (var room in MRUK.Instance.Rooms)
                foreach (var a in room.Anchors)
                    if (a != null && a.Anchor.Uuid == g) return a;
            return null;
        }
    }
}
