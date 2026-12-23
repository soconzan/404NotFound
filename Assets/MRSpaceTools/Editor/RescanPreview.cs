using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Classroom.SpaceTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// 재스캔(2026-11-23)한 공간을 Unity 씬에서 눈으로 보고, 소품 위치를 고쳐 저장하는 도구.
//   14 - Show rescan preview : 새 스캔의 책상·벽·문 등을 반투명 상자로 보여 주고, 기기와 같은 방식으로 소품을 올림
//   15 - Save prop positions from rescan preview : 옮긴 소품 위치를 배치 설정(.asset)과 Classroom 미리보기에 저장
//   Remove rescan preview : 미리보기 지우기
// 미리보기 오브젝트는 씬 파일에 저장되지 않습니다(DontSave). Play를 누르면 자동으로 지워집니다.
// 새 스캔은 기존 Classroom 미리보기(10/30 스캔) 위에 겹치도록 정렬해서 보여 줍니다.
[InitializeOnLoad]
public static class RescanPreview
{
    const string JsonPath = "Assets/MRSpaceTools/Imports/classroom-20261123-014724-869.json";
    const string RootName = "Rescan Preview"; // 편집용, 씬에 저장 안 됨
    const string OldRootName = "Rescan Preview (편집용 - 씬에 저장 안 됨)";
    // 10/30 스캔 좌표 → 11/23 스캔 좌표 정렬(벽 기준, 평균 오차 3.4cm)의 역변환.
    // 새 스캔을 기존 Classroom 미리보기와 같은 자리에 겹쳐 보이게 함 (기기 배치에는 영향 없음)
    static readonly Quaternion AlignRot = Quaternion.Euler(0f, 54.19265f, 0f);
    static readonly Vector3 AlignPos = new Vector3(-1.08886f, -0.09297f, -0.07936f);
    const string ClassroomConfig = "ClassroomPropsPlacement";

    // 메뉴 14로 켜 두면 기억했다가, Play를 끝내고 돌아올 때·씬을 다시 열 때·스크립트가 다시 컴파일될 때 자동으로 다시 띄움.
    // 'Remove rescan preview' 메뉴를 누르면 자동 띄우기도 꺼짐.
    const string KeepShownKey = "MRSpaceTools.RescanPreview.KeepShown";
    static bool KeepShown { get => EditorPrefs.GetBool(KeepShownKey, false); set => EditorPrefs.SetBool(KeepShownKey, value); }

    static RescanPreview()
    {
        // Play 중에 소품 스크립트가 미리보기 복사본에서 돌지 않도록, Play 전에 지움 (Play 끝나면 다시 띄움)
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.ExitingEditMode) Clear();
            if (s == PlayModeStateChange.EnteredEditMode) ShowLater();
        };
        EditorSceneManager.sceneOpened += (scene, mode) => ShowLater();
        ShowLater(); // 스크립트 다시 컴파일·Unity 시작 직후
    }

    static void ShowLater()
    {
        if (!KeepShown) return;
        EditorApplication.delayCall += () =>
        {
            if (!KeepShown || EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer) return;
            if (FindRoot() != null || FindClassroom() == null) return; // 이미 떠 있거나 SampleScene이 아님
            Build(false);
        };
    }

    [Serializable] class V2 { public float x, y; }
    [Serializable] class V3 { public float x, y, z; }
    [Serializable] class V4 { public float x, y, z, w; }
    [Serializable] class Ext2 { public float width, height; }
    [Serializable] class Ext3 { public float width, height, depth; }
    [Serializable] class Loc { public V3 position; public V4 orientation; }
    [Serializable] class B2 { public V2 offset; public Ext2 extent; }
    [Serializable] class B3 { public V3 offset; public Ext3 extent; }
    [Serializable] class Layout { public string floorUuid; }
    [Serializable] class Container { public string[] uuids; }
    [Serializable] class TriMesh { public string vertices; }
    [Serializable] class Entity
    {
        public string uuid, semanticLabelMETA;
        public Loc locatableMETA; public B2 bounded2DMETA; public B3 bounded3DMETA;
        public Layout roomLayoutMETA; public Container spaceContainerMETA; public TriMesh triangleMeshMETA;
    }
    [Serializable] class SpaceFile { public Entity[] spatialEntities; }

    // JSON의 uuid 문자열은 바이트 순서가 Unity Guid 표기와 달라서 변환 (MRUK 앵커 Uuid와 같은 표기로)
    static Guid ToGuid(string jsonUuid)
    {
        var hex = jsonUuid.Replace("-", "");
        var bytes = new byte[16];
        for (int i = 0; i < 16; i++) bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return new Guid(bytes);
    }

    // Classroom 미리보기(10/30 스캔)와 같은 이름. 옛 앵커와 위치로 짝지은 것은 옛 이름 그대로,
    // 새로 생긴 앵커는 옛 번호 다음 번호. A = 교실, B = 복도
    static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "b273a418-31a8-9caa-4261-39b8bf0f5d49", "CEILING - A" },
        { "caa40b81-34c2-ec57-5add-fcd1cb46f7c6", "CEILING - B" },
        { "16509311-600e-5c7e-a8a2-00fba8b61ef0", "DOOR_FRAME - A01" },
        { "63bbccee-e86f-ad9d-ef63-cce54ea5663b", "DOOR_FRAME - A02" },
        { "3c85570f-6d57-dea3-d962-f01ce5806898", "DOOR_FRAME - B01" },
        { "e53060a3-e763-636e-deea-225bdd82e11c", "DOOR_FRAME - B03" },
        { "4f62d48f-65a7-fa42-471d-665acc794bca", "DOOR_FRAME - B05" },
        { "48f74507-f1d6-c494-fd23-12b35415f29c", "DOOR_FRAME - B06" },
        { "8bf74721-b5ef-dfaf-26cf-8a42f1b386bd", "DOOR_FRAME - B07" },
        { "5b8b6f72-c9fb-7222-bbae-1b9e968e6b25", "FLOOR - A" },
        { "853818b3-2536-f6dd-f345-454b05e278cf", "FLOOR - B" },
        { "51d56cb2-5b84-d078-f97c-f71b9f8e04f1", "INVISIBLE_WALL_FACE - B01" },
        { "c8eae6a8-d292-d5bf-d918-c5f23d7a6e6c", "STORAGE - A01" },
        { "7bb2dca3-0908-8f10-b0ca-ddfa694618c1", "STORAGE - A02" },
        { "712bdf9b-5182-9ef3-76ee-e4f8d944841b", "STORAGE - A04" },
        { "044a2d74-6396-f93e-ff76-909bdde5c5ec", "STORAGE - A05" },
        { "cf328452-8e10-5cac-63de-0ad3749b6bae", "STORAGE - A07" },
        { "59955b45-03f9-f161-794a-b5063397e8e8", "STORAGE - B01" },
        { "8aa11bb6-af9b-af8f-a7e0-0c903c0c6a1f", "TABLE - A01" },
        { "2106d966-905a-5401-d5b9-2b45d9cc7880", "TABLE - A02" },
        { "47fbc5db-395b-9fab-cfed-f60844304d7b", "TABLE - A03" },
        { "611966f6-dea3-1d23-9cd9-448e819fa49d", "TABLE - A04" },
        { "fb84c2fe-845d-2d07-8649-82a836c75208", "TABLE - A06" },
        { "56a50f0a-e199-eb17-448a-5b496f0dd4fd", "TABLE - A08" },
        { "42bb8d96-3e29-d1e8-b891-47c5a582f830", "TABLE - A09" },
        { "d1ddd62a-c045-9112-0469-b97d21d4f06d", "TABLE - A10" },
        { "e25eca7c-1b90-50cb-eedf-100e029e6a5e", "TABLE - A11" },
        { "130a289f-8013-7a3f-48c4-ec8069943a0c", "WALL_ART - A" },
        { "ac52dde8-c91a-0eab-7a4d-3786145d7bda", "WALL_ART - A01" },
        { "ac22feeb-d1bd-53db-b144-d8408602cfe5", "WALL_ART - A02" },
        { "4bda7979-c146-fb4f-2ab2-5bd74e913603", "WALL_FACE - A01" },
        { "f3591ba3-a68e-0ef1-0b17-e9b5f70f9c29", "WALL_FACE - A04" },
        { "ea6d67c3-f88f-79e5-19f8-2594a37c2bab", "WALL_FACE - A05" },
        { "dfbc2beb-4e06-1321-ff1a-51ae6ec9a4f6", "WALL_FACE - A06" },
        { "65e9efc5-7ab0-ed6a-f70a-7fc15684618a", "WALL_FACE - A07" },
        { "16ad7ac0-7b3a-d01f-2d6b-cb02b2be0115", "WALL_FACE - A08" },
        { "24f4d996-ce12-1020-ba1c-950851c8620a", "WALL_FACE - B04" },
        { "3108e54a-0d2c-a6e4-95ef-edb18659dce0", "WALL_FACE - B05" },
        { "1b0b6295-30b6-e3ba-f0e2-d61c642cfb4f", "WALL_FACE - B06" },
        { "8976a6c9-7ab5-705a-2007-bb054e2b7879", "WINDOW_FRAME - A01" },
        { "2a90cc7e-85c4-0c36-f2ee-ddf13ead2d7a", "WINDOW_FRAME - A02" },
        { "882a3c67-d4ea-2253-0086-19bd3c9c29c0", "WINDOW_FRAME - B01" }
    };

    static string DisplayName(string label, Guid guid)
    {
        var id = guid.ToString();
        return Names.TryGetValue(id, out var name) ? name : label + " - " + id.Substring(0, 8);
    }

    // 씬에 저장되지 않는 오브젝트라 씬을 다시 열어도 남을 수 있음 → 열린 씬 전체에서 모두 찾음
    static List<GameObject> FindRoots() => Resources.FindObjectsOfTypeAll<GameObject>()
        .Where(g => g != null && g.transform.parent == null && (g.name == RootName || g.name == OldRootName) && !EditorUtility.IsPersistent(g))
        .ToList();
    static GameObject FindRoot() => FindRoots().FirstOrDefault();
    static GameObject FindClassroom() => SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "Classroom");

    static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>
    {
        { "TABLE", new Color(1f, 0.6f, 0.1f, 0.45f) },
        { "STORAGE", new Color(0.6f, 0.3f, 1f, 0.4f) },
        { "SCREEN", new Color(0.1f, 0.1f, 0.1f, 0.6f) },
        { "WALL_FACE", new Color(0.4f, 0.75f, 1f, 0.18f) },
        { "INVISIBLE_WALL_FACE", new Color(0.4f, 0.75f, 1f, 0.08f) },
        { "DOOR_FRAME", new Color(0.2f, 0.9f, 0.3f, 0.5f) },
        { "WINDOW_FRAME", new Color(0.3f, 1f, 1f, 0.35f) },
        { "WALL_ART", new Color(1f, 0.9f, 0.2f, 0.5f) },
        { "FLOOR", new Color(0.5f, 0.5f, 0.5f, 0.15f) },
    };

    [MenuItem("Tools/MR Space/14 - Show rescan preview (11-23 scan)")]
    public static void Show() => Build(true);

    // focus: 메뉴로 켤 때만 미리보기를 선택하고 Scene 뷰를 맞춤 (자동으로 다시 띄울 때는 보던 화면 유지)
    static void Build(bool focus)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var text = AssetDatabase.LoadAssetAtPath<TextAsset>(JsonPath);
        if (text == null) { EditorUtility.DisplayDialog("Rescan preview", "스캔 파일이 없습니다: " + JsonPath, "OK"); return; }
        Clear();
        KeepShown = true;
        var data = JsonUtility.FromJson<SpaceFile>(text.text);
        var byId = data.spatialEntities.ToDictionary(e => e.uuid);

        var classroom = FindClassroom();
        var root = new GameObject(RootName) { hideFlags = HideFlags.DontSave };
        var origin = classroom != null ? classroom.transform : null;
        root.transform.SetPositionAndRotation(
            origin != null ? origin.TransformPoint(AlignPos) : AlignPos,
            origin != null ? origin.rotation * AlignRot : AlignRot);

        var materials = new Dictionary<string, Material>();
        var shader = Shader.Find("Sprites/Default");
        var anchors = new Dictionary<Guid, Transform>();
        var floors = new Dictionary<Transform, float>(); // 방 → 실제 바닥 높이(월드 y, FloorCorrection 보정 포함)
        var scannedFloors = new Dictionary<Transform, float>(); // 방 → 스캔 바닥 면 높이(월드 y)

        foreach (var room in data.spatialEntities.Where(e => e.roomLayoutMETA != null && !string.IsNullOrEmpty(e.roomLayoutMETA.floorUuid)))
        {
            var roomGo = new GameObject("Room - " + ToGuid(room.uuid)) { hideFlags = HideFlags.DontSave };
            roomGo.transform.SetParent(root.transform, false);
            float floorOffset = FloorOffset(room, byId);
            foreach (var id in room.spaceContainerMETA.uuids)
            {
                if (!byId.TryGetValue(id, out var e) || e.locatableMETA == null || e.locatableMETA.position == null) continue;
                var label = e.semanticLabelMETA ?? "";
                if (label == "GLOBAL_MESH" || label == "CEILING") continue;
                var guid = ToGuid(e.uuid);
                var p = e.locatableMETA.position; var o = e.locatableMETA.orientation;
                var anchor = new GameObject(DisplayName(label, guid)) { hideFlags = HideFlags.DontSave };
                anchor.transform.SetParent(roomGo.transform, false);
                // OpenXR(오른손 좌표) → Unity(왼손 좌표). MRUK가 만드는 앵커 방향과 같음 (기존 Baked Classroom으로 검증)
                anchor.transform.localPosition = new Vector3(p.x, p.y, -p.z);
                anchor.transform.localRotation = new Quaternion(-o.x, -o.y, o.z, o.w) * Quaternion.Euler(0f, 180f, 0f);
                anchors[guid] = anchor.transform;
                bool isFloor = id == room.roomLayoutMETA.floorUuid;
                if (isFloor)
                {
                    floors[roomGo.transform] = anchor.transform.position.y + floorOffset;
                    scannedFloors[roomGo.transform] = anchor.transform.position.y;
                }

                Vector3 center, size;
                var b3 = e.bounded3DMETA;
                var b2 = e.bounded2DMETA;
                if (b3 != null && b3.extent != null && b3.extent.depth > 0f)
                {
                    size = new Vector3(b3.extent.width, b3.extent.height, b3.extent.depth);
                    center = new Vector3(-(b3.offset.x + size.x / 2f), b3.offset.y + size.y / 2f, b3.offset.z + size.z / 2f);
                }
                else if (b2 != null && b2.extent != null && b2.extent.width > 0f)
                {
                    size = new Vector3(b2.extent.width, b2.extent.height, 0.01f);
                    center = new Vector3(-(b2.offset.x + size.x / 2f), b2.offset.y + size.y / 2f, 0f);
                }
                else continue;
                if (!Colors.TryGetValue(label, out var color)) color = new Color(1f, 1f, 1f, 0.25f);
                if (!materials.TryGetValue(label, out var mat))
                    materials[label] = mat = new Material(shader) { color = color, hideFlags = HideFlags.DontSave, name = "Rescan " + label };
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = "Geometry";
                UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
                box.transform.SetParent(anchor.transform, false);
                box.transform.localPosition = center;
                box.transform.localScale = size;
                var renderer = box.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = mat;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // 기기와 같게: 스캔 바닥 면이 실제 바닥보다 높으면 내려서 보여 줌 (FloorCorrection)
                if (isFloor && floorOffset != 0f) { box.transform.position += Vector3.up * floorOffset;  }
                SetDontSave(box);
                // 상자를 클릭하면 상자 대신 앵커가 선택되도록 (소품을 잘 집을 수 있게)
                SceneVisibilityManager.instance.DisablePicking(box, false);
            }
        }

        int placed = 0;
        foreach (var config in LoadPlacements())
        {
            if (config.Prefab == null || !Guid.TryParse(config.AnchorUuid, out var g) || !anchors.TryGetValue(g, out var anchor)) continue;
            var prop = (GameObject)PrefabUtility.InstantiatePrefab(config.Prefab);
            prop.name = "Prop - " + config.name;
            prop.transform.SetParent(anchor, false);
            prop.transform.localPosition = config.LocalPosition;
            prop.transform.localRotation = config.LocalRotation;
            prop.transform.localScale = config.LocalScale;
            if (config.name == ClassroomConfig) PlaceClassroomExtras(classroom, prop, anchor, config, FloorOf(anchor, floors));
            else if (floors.TryGetValue(anchor.parent, out var realFloor) && scannedFloors.TryGetValue(anchor.parent, out var scanFloor))
            {
                if (SnapToRealFloor(prop, scanFloor, realFloor)) SnapBackToWall(prop, anchor); // 기기와 같게: 벽 앞 소품 뒷면을 벽에
            }
            if (config.name == "Mesh22Placement") SnapToDesk(prop.transform, anchor.parent); // 모니터 받침을 책상 윗면에
            SetDontSave(prop);
            placed++;
        }

        PlaceDoor(root.transform, floors);

        if (classroom != null) SceneVisibilityManager.instance.Hide(classroom, true);
        if (focus)
        {
            Selection.activeGameObject = root;
            SceneView.lastActiveSceneView?.FrameSelected();
        }
        Debug.Log($"[RescanPreview] {anchors.Count} scanned anchors and {placed} props shown. Old Classroom preview hidden in Scene view (eye icon to show).");
    }

    // AnchoredClassroomProps(기기 실행)와 같은 방식: 화이트보드는 Classroom 미리보기의 책상 기준 위치 + 설정 보정,
    // 노트북은 Classroom 미리보기의 의자 기준 위치, 의자는 실제 바닥 높이에 맞춤
    static void PlaceClassroomExtras(GameObject classroom, GameObject props, Transform anchor, MonitorPlacement config, float? floorY)
    {
        if (classroom == null) return;
        var src = Sources(classroom);
        var items = props.GetComponentsInChildren<Transform>(true);
        foreach (var item in items) if (item.name == "Keyboard_Vintage") item.gameObject.SetActive(false);
        if (src.board != null && src.anchor != null)
        {
            foreach (var item in items) if (item.name == "WallWhiteboard") item.gameObject.SetActive(false);
            var board = UnityEngine.Object.Instantiate(src.board.gameObject, anchor, false);
            board.name = "Board - WallWhiteboard";
            var lp = src.anchor.InverseTransformPoint(src.board.position);
            var lr = Quaternion.Inverse(src.anchor.rotation) * src.board.rotation;
            board.transform.localPosition = config.LocalPosition + config.LocalRotation * lp;
            board.transform.localRotation = config.LocalRotation * lr;
            board.transform.localScale = Div(src.board.lossyScale, src.anchor.lossyScale);
            SetDontSave(board);
        }
        var savedTablet = classroom.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(t => t.name == "TabletPasswordKeypad" && t.gameObject.activeSelf);
        if (savedTablet != null && src.anchor != null)
        {
            var tablet = UnityEngine.Object.Instantiate(savedTablet.gameObject, anchor, false);
            tablet.name = "TabletPasswordKeypad";
            tablet.transform.localPosition = config.LocalPosition + config.LocalRotation * src.anchor.InverseTransformPoint(savedTablet.position);
            tablet.transform.localRotation = config.LocalRotation * Quaternion.Inverse(src.anchor.rotation) * savedTablet.rotation;
            tablet.transform.localScale = Div(savedTablet.lossyScale, src.anchor.lossyScale);
            SnapToDesk(tablet.transform, anchor.parent);
            SetDontSave(tablet);
        }
        var liveChair = items.FirstOrDefault(t => t.name == "Chair3");
        if (liveChair != null && src.chair != null && src.laptop != null)
        {
            foreach (var item in items) if (item.name == "AstronautLaptopVideo") item.gameObject.SetActive(false);
            var laptop = UnityEngine.Object.Instantiate(src.laptop.gameObject, liveChair, false);
            laptop.name = "AstronautLaptopVideo";
            laptop.transform.localPosition = src.chair.InverseTransformPoint(src.laptop.position);
            laptop.transform.localRotation = Quaternion.Inverse(src.chair.rotation) * src.laptop.rotation;
            laptop.transform.localScale = Div(src.laptop.lossyScale, src.chair.lossyScale);
        }
        if (liveChair != null && floorY.HasValue)
        {
            var occupant = liveChair.Find("SeatedAstronaut");
            var friend = liveChair.Find("BananaManLookingAtLaptop");
            float bottom = float.PositiveInfinity;
            foreach (var r in liveChair.GetComponentsInChildren<Renderer>(true))
            {
                if (occupant && r.transform.IsChildOf(occupant)) continue;
                if (friend && r.transform.IsChildOf(friend)) continue;
                bottom = Mathf.Min(bottom, r.bounds.min.y);
            }
            if (!float.IsInfinity(bottom)) liveChair.position += Vector3.up * (floorY.Value - bottom);
        }
        SnapLaptopToDesk(props, anchor.parent);
    }

    // 저장용: 이 소품이 실제 바닥 쪽으로 내려가 있는 양(음수). 바닥에 서 있지 않으면 0
    static float FloorShift(Transform prop, Transform room)
    {
        if (prop.name == "Prop - " + ClassroomConfig || room == null) return 0f;
        var floor = room.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("FLOOR"));
        var box = floor != null ? floor.Find("Geometry") : null;
        if (box == null) return 0f;
        float scanFloor = floor.position.y, realFloor = box.position.y;
        if (Mathf.Approximately(scanFloor, realFloor)) return 0f;
        var renderers = prop.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && r.bounds.size.sqrMagnitude > 0f).ToArray();
        if (renderers.Length == 0) return 0f;
        float bottom = renderers.Min(r => r.bounds.min.y);
        return Mathf.Abs(bottom - realFloor) <= AnchoredPropSpawner.FloorSnapRange ? realFloor - scanFloor : 0f;
    }

    // AnchoredPropSpawner.SnapToRealFloor와 같음: 바닥에 서 있는 소품(로커·서랍장 등) 밑면을 실제 바닥에 딱 붙임
    // 반환: 바닥에 서 있는 소품인지
    static bool SnapToRealFloor(GameObject prop, float scanFloor, float realFloor)
    {
        var renderers = prop.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && r.bounds.size.sqrMagnitude > 0f).ToArray();
        if (renderers.Length == 0) return false;
        float gap = renderers.Min(r => r.bounds.min.y) - realFloor;
        if (Mathf.Abs(gap) > AnchoredPropSpawner.FloorSnapRange) return false;
        prop.transform.position -= Vector3.up * gap;
        return true;
    }

    // AnchoredPropSpawner.SnapBackToWall과 같음 (미리보기는 스캔 벽 면 기준. 기기는 표면 메시로 찾은 실제 벽 표면 기준)
    static void SnapBackToWall(GameObject prop, Transform wall)
    {
        if (!wall.name.StartsWith("WALL_FACE") || Mathf.Abs(wall.forward.y) > 0.3f) return;
        float back = float.PositiveInfinity;
        foreach (var r in prop.GetComponentsInChildren<Renderer>(true))
        {
            var b = r.localBounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                back = Mathf.Min(back, wall.InverseTransformPoint(r.transform.TransformPoint(corner)).z);
            }
        }
        if (float.IsInfinity(back) || back < -0.03f || back > 0.08f || Mathf.Abs(back) < 0.002f) return;
        prop.transform.position -= wall.forward * back;
    }

    // AnchoredClassroomProps.SnapLaptopToDesk와 같은 계산을 미리보기 책상 상자로 수행
    static void SnapLaptopToDesk(GameObject props, Transform room)
    {
        var laptop = props.GetComponentsInChildren<Transform>(false).FirstOrDefault(t => t.name == "AstronautLaptopVideo");
        if (laptop != null) SnapToDesk(laptop, room);
        var keyboard = props.GetComponentsInChildren<Transform>(false).FirstOrDefault(t => t.name == "Keyboard_Vintage");
        if (keyboard != null) SnapToDesk(keyboard, room); // 기기와 같게: 키보드도 책상 윗면에
    }

    static void SnapToDesk(Transform laptop, Transform room)
    {
        var renderers = laptop.GetComponentsInChildren<Renderer>(false);
        if (renderers.Length == 0) return;
        var bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        float? top = null;
        foreach (Transform anchor in room)
        {
            if (!anchor.name.StartsWith("TABLE")) continue;
            var box = anchor.Find("Geometry");
            if (box == null) continue;
            Vector3 min = box.localPosition - box.localScale * 0.5f, max = box.localPosition + box.localScale * 0.5f;
            var local = anchor.InverseTransformPoint(bounds.center);
            if (local.x < min.x || local.x > max.x || local.y < min.y || local.y > max.y) continue;
            float y = anchor.TransformPoint(new Vector3(local.x, local.y, max.z)).y;
            if (y > bounds.min.y + 0.15f) continue;
            if (top == null || y > top.Value) top = y;
        }
        if (top != null) laptop.position += Vector3.up * (top.Value - bounds.min.y);
    }

    // SharedDoorSpawner(기기 실행)와 같은 방식으로 두 방 사이 문을 만듦. 높이·좌우 이동은 SharedDoorPlacement 설정을 따름
    static void PlaceDoor(Transform root, Dictionary<Transform, float> floors)
    {
        var config = Resources.Load<SharedDoorPlacement>("MRSpaceTools/SharedDoorPlacement");
        if (config == null || config.DoorPrefab == null) return;
        Transform roomA = root.Find("Room - " + config.RoomUuidA), roomB = root.Find("Room - " + config.RoomUuidB);
        if (roomA == null || roomB == null) { Debug.LogWarning("[RescanPreview] Door rooms in SharedDoorPlacement not found in the scan; door not shown."); return; }
        Transform[] Frames(Transform room) => room.Cast<Transform>().Where(t => t.name.StartsWith("DOOR_FRAME") && t.Find("Geometry") != null).ToArray();
        var pair = (from a in Frames(roomA)
                    from b in Frames(roomB)
                    where Vector3.Dot(a.forward, b.forward) < -0.9f
                    let d = Vector3.Distance(a.position, b.position)
                    where d < 1f
                    orderby d
                    select (a, b)).FirstOrDefault();
        if (pair.a == null) { Debug.LogWarning("[RescanPreview] No facing door frame pair; door not shown."); return; }
        var boxA = pair.a.Find("Geometry");
        var door = SharedDoorBuilder.Build("Door (SharedDoorPlacement 설정)", root, boxA.position, pair.a.forward,
            new Vector2(boxA.lossyScale.x, boxA.lossyScale.y), pair.b.Find("Geometry").position, config.DoorPrefab,
            (p, parent) => (GameObject)PrefabUtility.InstantiatePrefab(p, parent), config.ToOptions());
        // 기기와 같게: 문 아래쪽을 실제 바닥으로
        if (floors.TryGetValue(roomA, out var realFloor) && Mathf.Abs(door.transform.position.y - realFloor) < 0.06f)
            door.transform.position = new Vector3(door.transform.position.x, realFloor, door.transform.position.z);
        SetDontSave(door);
    }

    [MenuItem("Tools/MR Space/15 - Save prop positions from rescan preview")]
    public static void Save()
    {
        var root = FindRoot();
        if (root == null) { EditorUtility.DisplayDialog("Rescan preview", "먼저 Tools > MR Space > 14 - Show rescan preview 를 실행하세요.", "OK"); return; }
        var configs = LoadPlacements().ToDictionary(p => p.name);
        var changed = new List<string>();
        foreach (var prop in root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Prop - ")))
        {
            if (!configs.TryGetValue(prop.name.Substring("Prop - ".Length), out var config)) continue;
            var anchor = prop.parent;
            // 미리보기에서 실제 바닥으로 내려 보여 준 만큼은 빼고 저장 (기기에서 다시 내려가므로)
            var lp = anchor.InverseTransformPoint(prop.position - Vector3.up * FloorShift(prop, anchor.parent));
            var lr = Quaternion.Inverse(anchor.rotation) * prop.rotation;
            var ls = Div(prop.lossyScale, anchor.lossyScale);
            if (Vector3.Distance(lp, config.LocalPosition) < 0.0005f && Quaternion.Angle(lr, config.LocalRotation) < 0.05f &&
                Vector3.Distance(ls, config.LocalScale) < 0.0005f) continue;
            Undo.RecordObject(config, "Save rescan prop position");
            config.LocalPosition = lp; config.LocalRotation = lr; config.LocalScale = ls;
            EditorUtility.SetDirty(config);
            changed.Add(config.name);
        }
        // 화이트보드·노트북은 기기에서 Classroom 미리보기(씬) 위치를 읽으므로 거기에 되돌려 저장
        var classroom = FindClassroom();
        bool sceneChanged = false;
        if (classroom != null && configs.TryGetValue(ClassroomConfig, out var cfg))
        {
            var src = Sources(classroom);
            var all = root.GetComponentsInChildren<Transform>(true);
            var board = all.FirstOrDefault(t => t.name == "Board - WallWhiteboard");
            if (board != null && src.board != null && src.anchor != null)
            {
                var inv = Quaternion.Inverse(cfg.LocalRotation);
                var lp = inv * (board.parent.InverseTransformPoint(board.position) - cfg.LocalPosition);
                var lr = inv * (Quaternion.Inverse(board.parent.rotation) * board.rotation);
                var wp = src.anchor.TransformPoint(lp);
                var wr = src.anchor.rotation * lr;
                if (Vector3.Distance(wp, src.board.position) > 0.0005f || Quaternion.Angle(wr, src.board.rotation) > 0.05f)
                {
                    Undo.RecordObject(src.board, "Save rescan whiteboard position");
                    src.board.SetPositionAndRotation(wp, wr);
                    changed.Add("WallWhiteboard (Classroom 씬)"); sceneChanged = true;
                }
            }
            var laptop = all.FirstOrDefault(t => t.name == "AstronautLaptopVideo" && t.gameObject.activeSelf && t.parent != null && t.parent.name == "Chair3");
            if (laptop != null && src.chair != null && src.laptop != null)
            {
                var wp = src.chair.TransformPoint(laptop.parent.InverseTransformPoint(laptop.position));
                var wr = src.chair.rotation * (Quaternion.Inverse(laptop.parent.rotation) * laptop.rotation);
                if (Vector3.Distance(wp, src.laptop.position) > 0.0005f || Quaternion.Angle(wr, src.laptop.rotation) > 0.05f)
                {
                    Undo.RecordObject(src.laptop, "Save rescan laptop position");
                    src.laptop.SetPositionAndRotation(wp, wr);
                    changed.Add("AstronautLaptopVideo (Classroom 씬)"); sceneChanged = true;
                }
            }
        }
        AssetDatabase.SaveAssets();
        if (sceneChanged) EditorSceneManager.MarkSceneDirty(classroom.scene);
        var msg = changed.Count == 0 ? "바뀐 위치가 없습니다." : "저장함:\n- " + string.Join("\n- ", changed) +
            (sceneChanged ? "\n\n화이트보드/노트북은 SampleScene에 들어가므로 씬도 저장하세요 (Ctrl/Cmd+S)." : "");
        Debug.Log("[RescanPreview] " + msg.Replace("\n", " "));
        EditorUtility.DisplayDialog("Rescan preview", msg, "OK");
    }

    [MenuItem("Tools/MR Space/Remove rescan preview")]
    public static void Remove()
    {
        KeepShown = false;
        Clear();
    }

    static void Clear()
    {
        foreach (var root in FindRoots()) UnityEngine.Object.DestroyImmediate(root); // 겹쳐 생긴 미리보기까지 모두
        var classroom = FindClassroom();
        if (classroom != null) SceneVisibilityManager.instance.Show(classroom, true);
    }

    static IEnumerable<MonitorPlacement> LoadPlacements() =>
        Resources.LoadAll<MonitorPlacement>("MRSpaceTools/Props")
            .Concat(new[] { Resources.Load<MonitorPlacement>("MRSpaceTools/" + ClassroomConfig) })
            .Where(p => p != null);

    static (Transform board, Transform anchor, Transform chair, Transform laptop) Sources(GameObject classroom)
    {
        Transform board = null, anchor = null, chair = null, laptop = null;
        foreach (var item in classroom.GetComponentsInChildren<Transform>(true))
        {
            if (item.name == "WallWhiteboard") board = item;
            if (item.name == "Chair3") chair = item;
            if (item.name == "AstronautLaptopVideo") laptop = item;
            var mesh = item.GetComponent<MeshFilter>();
            if (mesh != null && mesh.sharedMesh != null && mesh.sharedMesh.name == "mesh-22") anchor = item.parent;
        }
        return (board, anchor, chair, laptop);
    }

    static float? FloorOf(Transform anchor, Dictionary<Transform, float> floors) =>
        floors.TryGetValue(anchor.parent, out var f) ? f : (float?)null;

    // 기기의 FloorCorrection과 같은 계산: 방 표면 메시(GLOBAL_MESH)의 바닥 점 높이로 실제 바닥 찾기
    static float FloorOffset(Entity room, Dictionary<string, Entity> byId)
    {
        if (!byId.TryGetValue(room.roomLayoutMETA.floorUuid, out var floor) || floor.locatableMETA == null) return 0f;
        var mesh = room.spaceContainerMETA.uuids.Select(id => byId.TryGetValue(id, out var e) ? e : null)
            .FirstOrDefault(e => e != null && e.semanticLabelMETA == "GLOBAL_MESH" && e.triangleMeshMETA != null && !string.IsNullOrEmpty(e.triangleMeshMETA.vertices));
        if (mesh == null) return 0f;
        var raw = Convert.FromBase64String(mesh.triangleMeshMETA.vertices);
        var p = mesh.locatableMETA.position; var o = mesh.locatableMETA.orientation;
        var pos = new Vector3(p.x, p.y, p.z); var rot = new Quaternion(o.x, o.y, o.z, o.w); // JSON 좌표 그대로 (높이 y만 사용)
        float fy = floor.locatableMETA.position.y;
        var heights = new List<float>(raw.Length / 12);
        for (int i = 0; i + 12 <= raw.Length; i += 12)
        {
            var v = new Vector3(BitConverter.ToSingle(raw, i), BitConverter.ToSingle(raw, i + 4), BitConverter.ToSingle(raw, i + 8));
            heights.Add((pos + rot * v).y - fy);
        }
        return FloorCorrection.Estimate(heights);
    }

    static Vector3 Div(Vector3 a, Vector3 b) =>
        new Vector3(a.x / Mathf.Max(0.0001f, b.x), a.y / Mathf.Max(0.0001f, b.y), a.z / Mathf.Max(0.0001f, b.z));

    static void SetDontSave(GameObject go)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.DontSave;
    }
}
