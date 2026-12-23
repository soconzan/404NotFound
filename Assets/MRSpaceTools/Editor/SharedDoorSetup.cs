using System;
using System.IO;
using System.Linq;
using Classroom.SpaceTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 두 방(Room)이 공유하는 DOOR_FRAME 위치에 DoorPackFree/DoorV6 문을 배치합니다.
// 1) Classroom 프리팹(에디터 미리보기)에 문을 넣고
// 2) 실제 기기용 설정(Resources/MRSpaceTools/SharedDoorPlacement.asset)을 만들어
//    SharedDoorSpawner가 MRUK 공간 로드 시 실제 문틀 앵커 위치에 문을 생성하게 합니다.
public static class SharedDoorSetup
{
    const string ClassroomPath = "Assets/MRSpaceTools/Baked/Space-20261030-075307-006/Classroom.prefab";
    const string DoorPrefabPath = "Assets/01_AssetStore/DoorPackFree/Prefab/DoorV6.prefab";
    const string ConfigPath = "Assets/Resources/MRSpaceTools/SharedDoorPlacement.asset";
    const string RoomA = "Room - fab05b87-a5c5-f4b8-ee15-254122b52884";
    const string RoomB = "Room - 2c4ad42a-9439-fe26-6b86-aaab5ade06e7";
    const string DoorName = "DoorV6 - fab05b87 <-> 2c4ad42a";

    [MenuItem("Tools/MR Space/6 - Place DoorV6 between rooms")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play first.");
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null && stage.assetPath == ClassroomPath && stage.scene.isDirty) EditorSceneManager.SaveScene(stage.scene);

        var doorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DoorPrefabPath);
        if (doorPrefab == null) throw new InvalidOperationException("DoorV6 prefab not found: " + DoorPrefabPath);

        var root = PrefabUtility.LoadPrefabContents(ClassroomPath);
        try
        {
            Transform[] Frames(string room)
            {
                var r = root.transform.Find(room) ?? throw new InvalidOperationException("Room not found: " + room);
                return r.Cast<Transform>().Where(t => t.name.StartsWith("DOOR_FRAME")).ToArray();
            }
            // 두 방의 문틀 중 서로 마주보고(법선 반대) 가장 가까운 쌍 = 공유 문
            var pair = (from a in Frames(RoomA)
                        from b in Frames(RoomB)
                        where Vector3.Dot(a.forward, b.forward) < -0.9f
                        orderby Vector3.Distance(a.position, b.position)
                        select (a, b)).FirstOrDefault();
            if (pair.a == null) throw new InvalidOperationException("No facing DOOR_FRAME pair between the two rooms.");
            var gap = Vector3.Distance(pair.a.position, pair.b.position);
            if (gap > 1f) throw new InvalidOperationException($"Closest door frames are {gap:F2} m apart; not a shared door.");

            var filter = pair.a.GetComponentInChildren<MeshFilter>();
            var size = Vector2.Scale(filter.sharedMesh.bounds.size, filter.transform.lossyScale);

            File.Copy(ClassroomPath, "Assets/MRSpaceTools/Backups/Classroom-before-door-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + ".prefab");
            var existing = root.transform.Find(DoorName);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            // 기기용 설정(위치/크기 값 포함)을 먼저 준비하고, 미리보기도 같은 값으로 생성
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            var config = AssetDatabase.LoadAssetAtPath<SharedDoorPlacement>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<SharedDoorPlacement>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            config.DoorPrefab = doorPrefab;
            config.RoomUuidA = RoomA.Substring("Room - ".Length);
            config.RoomUuidB = RoomB.Substring("Room - ".Length);
            EditorUtility.SetDirty(config);

            // 두께를 맞춘 문짝 메시는 프리팹이 참조할 수 있도록 에셋으로 저장 (실기기에서는 런타임에 생성)
            var meshPath = Path.GetDirectoryName(ClassroomPath) + "/DoorV6-leaf-fitted.asset";
            var options = config.ToOptions();
            options.PersistMesh = m =>
            {
                if (AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) != null) AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(m, meshPath);
            };
            var door = SharedDoorBuilder.Build(DoorName, root.transform, pair.a.position, pair.a.forward, size, pair.b.position,
                doorPrefab, (p, parent) => (GameObject)PrefabUtility.InstantiatePrefab(p, parent), options);

            PrefabUtility.SaveAsPrefabAsset(root, ClassroomPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SharedDoor] Preview door at {door.transform.position}, size {size.x:F2} x {size.y:F2} m. Device config saved: {ConfigPath}.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        PrefabStageUtility.OpenPrefab(ClassroomPath);
    }
}
