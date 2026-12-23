using System.Collections.Generic;
using Classroom.Props;
using Meta.XR.MRUtilityKit;
using Oculus.Interaction.Input;
using UnityEngine;

namespace Classroom.SpaceTools
{
    // 화이트보드 오른쪽 벽에 붙는 입체 재생 버튼 (GameStartFlow가 만듦, 설정: GameStartSettings)
    //   검지 끝으로 누르면 안내 대사(start_line)가 방송처럼 전체로(2D) 재생됨
    //   한 번 누른 뒤에는 새로고침 버튼으로 바뀌고, 다시 누르면 대사를 처음부터 다시 들려줌
    public sealed class StartLineButton : MonoBehaviour
    {
        private const float PressDepth = 0.008f;   // 눌렸을 때 벽 쪽으로 들어가는 거리(m)
        private const float Cooldown = 0.6f;

        private GameStartSettings s;
        private SpriteRenderer face;
        private Transform visual;
        private AudioSource voice, click;
        private bool used, pressed;
        private float lastPress = -10f;
        private readonly List<Hand> hands = new List<Hand>();
        private float nextHandRefresh;

        public bool WasPressed => used;

        // 화이트보드(board) 오른쪽(방에서 볼 때) 빈 벽에 버튼을 만듦. 버튼 뒷면은 화이트보드 뒷면과 같은 벽면에 붙음
        public static StartLineButton CreateBesideBoard(GameStartSettings s, Transform board, MRUKRoom room)
        {
            var center = BoundsOf(board).center;
            // 화이트보드가 걸린 벽 앵커 (평면까지 가장 가까운 세로 벽)
            MRUKAnchor wall = null; float best = float.MaxValue;
            if (room != null)
                foreach (var a in room.Anchors)
                {
                    if (a == null || !a.PlaneRect.HasValue || Mathf.Abs(a.transform.forward.y) > 0.3f) continue;
                    var l = a.transform.InverseTransformPoint(center);
                    var rect = a.PlaneRect.Value;
                    if (l.x < rect.xMin - 0.3f || l.x > rect.xMax + 0.3f) continue;
                    if (Mathf.Abs(l.z) < best) { best = Mathf.Abs(l.z); wall = a; }
                }
            var frame = wall != null ? wall.transform : board;   // 벽 앵커: +x = 방에서 볼 때 왼쪽, +z = 방 안쪽
            float minX = float.PositiveInfinity, minZ = float.PositiveInfinity, minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            foreach (var r in board.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                var bb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = new Vector3((i & 1) == 0 ? bb.min.x : bb.max.x, (i & 2) == 0 ? bb.min.y : bb.max.y, (i & 4) == 0 ? bb.min.z : bb.max.z);
                    var l = frame.InverseTransformPoint(c);
                    minX = Mathf.Min(minX, l.x); minZ = Mathf.Min(minZ, l.z);
                    minY = Mathf.Min(minY, c.y); maxY = Mathf.Max(maxY, c.y);
                }
            }
            // 오른쪽 = 앵커 -x. 화이트보드 오른쪽 끝에서 ButtonGap + 반지름만큼, 벽 끝을 넘지 않게
            float x = minX - s.ButtonGap - s.ButtonSize * 0.5f;
            if (wall != null) x = Mathf.Max(x, wall.PlaneRect.Value.xMin + 0.1f + s.ButtonSize * 0.5f);
            float wallZ = wall != null ? Mathf.Max(minZ, 0f) : minZ;  // 화이트보드 뒷면(= 실제 벽면)
            var pos = frame.TransformPoint(new Vector3(x, 0f, wallZ));
            pos.y = float.IsInfinity(minY) ? center.y : (minY + maxY) * 0.5f;   // 화이트보드 가운데 높이

            var go = new GameObject("Start line button");
            go.transform.SetParent(board, true);
            go.transform.position = pos;
            var into = -frame.forward; into.y = 0f;   // 방에서 벽을 보는 방향
            go.transform.rotation = Quaternion.LookRotation(into.normalized, Vector3.up); // 버튼 앞면(로컬 -z)이 방을 봄
            var btn = go.AddComponent<StartLineButton>();
            btn.Init(s);
            Debug.Log($"[GameStart] Start line button beside '{board.name}' on wall {(wall != null ? wall.name : "(none)")} at {pos}.");
            return btn;
        }

        private static Bounds BoundsOf(Transform t)
        {
            var b = new Bounds(t.position, Vector3.zero); bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        private void Init(GameStartSettings settings)
        {
            s = settings;
            // 눌리는 부분(몸체 + 앞면 그림)을 한 덩어리로 → 누르면 함께 벽 쪽으로 들어감
            visual = new GameObject("Cap").transform;
            visual.SetParent(transform, false);
            // 팔각기둥 몸체: 뒷면 = 벽(로컬 z 0), 앞면 = 로컬 z -ButtonDepth
            var body = new GameObject("Body");
            body.transform.SetParent(visual, false);
            body.AddComponent<MeshFilter>().sharedMesh = Octagon(s.ButtonSize * 0.5f * 0.93f, s.ButtonDepth);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var mat = new Material(lit != null ? lit : Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", s.ButtonBodyColor);
            mat.SetFloat("_Smoothness", 0.35f);
            body.AddComponent<MeshRenderer>().sharedMaterial = mat;
            // 앞면 그림 (에셋은 입체감 있게 그린 2D 이미지)
            var faceGo = new GameObject("Face");
            faceGo.transform.SetParent(visual, false);
            faceGo.transform.localPosition = new Vector3(0f, 0f, -s.ButtonDepth - 0.0015f);
            face = faceGo.AddComponent<SpriteRenderer>();
            face.sprite = s.PlaySprite;
            if (s.PlaySprite != null)
            {
                var size = s.PlaySprite.bounds.size;
                faceGo.transform.localScale = Vector3.one * (s.ButtonSize / Mathf.Max(size.x, size.y, 1e-4f));
            }
            // 안내 대사는 방송처럼 위치와 상관없이 그대로 들림 (2D 소리)
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0f;
            voice.volume = s.StartLineVolume;
            voice.bypassReverbZones = true;
            click = SpatialAudio.Create(faceGo, s.ButtonClickVolume, 0.5f, 6f, 6f);
        }

        // 축이 z인 팔각기둥 (윗변이 수평). 뒷면 z = 0, 앞면 z = -depth. 앞면·옆면만 (뒷면은 벽에 붙어 안 보임)
        private static Mesh Octagon(float r, float depth)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            Vector3 P(int i, float z) { var a = (i + 0.5f) * Mathf.PI / 4f; return new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z); }
            // 앞면 (로컬 -z 쪽에서 보임 → 시계 방향)
            int c0 = v.Count; v.Add(new Vector3(0f, 0f, -depth)); n.Add(Vector3.back);
            for (int i = 0; i < 8; i++) { v.Add(P(i, -depth)); n.Add(Vector3.back); }
            for (int i = 0; i < 8; i++) { tri.Add(c0); tri.Add(c0 + 1 + (i + 1) % 8); tri.Add(c0 + 1 + i); }
            // 옆면
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8;
                var mid = (P(i, 0f) + P(j, 0f)) * 0.5f; mid.z = 0f;
                var nn = mid.normalized;
                int k = v.Count;
                v.Add(P(i, -depth)); v.Add(P(j, -depth)); v.Add(P(i, 0f)); v.Add(P(j, 0f));
                n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
                tri.Add(k); tri.Add(k + 1); tri.Add(k + 2);       // 바깥쪽을 보도록
                tri.Add(k + 1); tri.Add(k + 3); tri.Add(k + 2);
            }
            var m = new Mesh { name = "Button body" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        private void Update()
        {
            float now = Time.time;
            if (now >= nextHandRefresh) { nextHandRefresh = now + 2f; hands.Clear(); hands.AddRange(FindObjectsByType<Hand>(FindObjectsSortMode.None)); }

            // 검지 끝이 버튼 면 앞 1.5cm ~ 뒤 4cm 안, 버튼 원 안에 있으면 눌림
            bool touching = false;
            float r = s.ButtonSize * 0.5f;
            foreach (var hd in hands)
            {
                if (hd == null || !hd.isActiveAndEnabled || !hd.IsTrackedDataValid || !hd.GetJointPose(HandJointId.HandIndexTip, out var pose)) continue;
                var l = transform.InverseTransformPoint(pose.position); // 로컬 -z = 방 쪽(버튼 앞)
                if (new Vector2(l.x, l.y).magnitude < r * 0.95f && l.z > -s.ButtonDepth - 0.015f && l.z < 0.02f) { touching = true; break; }
            }
            if (touching && !pressed && now - lastPress > Cooldown) Press(now);
            pressed = touching;
            face.sprite = touching ? (used ? s.ReplayPressedSprite : s.PlayPressedSprite) ?? face.sprite : (used ? s.ReplaySprite : s.PlaySprite);
            visual.localPosition = new Vector3(0f, 0f, touching ? PressDepth : 0f);
        }

        private void Press(float now)
        {
            lastPress = now;
            if (s.ButtonClickSound != null) click.PlayOneShot(s.ButtonClickSound);
            if (used)
            {
                // 새로고침(Replay) 버튼: 종료 화면 Replay와 똑같이 처음부터 다시 시작
                Debug.Log("[GameStart] Replay button on the wall pressed; restarting.");
                GameRestart.Restart();
                return;
            }
            if (s.StartLine != null)
            {
                voice.Stop();
                voice.clip = s.StartLine;
                voice.Play();   // 처음부터 다시
                Subtitles.ShowFor(s.StartLine);
            }
            if (!used) Debug.Log("[GameStart] Start line button pressed.");
            used = true;    // 이후로는 새로고침(Replay) 버튼 → 누르면 처음부터 다시 시작
        }
    }
}
