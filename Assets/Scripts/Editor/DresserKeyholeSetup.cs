using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Classroom.Props;
using Oculus.Interaction;
using Oculus.Interaction.Grab;
using Oculus.Interaction.HandGrab;
using UnityEditor;
using UnityEngine;

// JustPlay Dresser의 모든 서랍(shelf_1~3) 앞판에 key_lock 에셋의 실린더 자물쇠(prf_lock_01)를 박아 넣은
// 프리팹 Variant(Assets/Prefabs/Dresser_Keyhole.prefab)를 만듭니다. 원본 에셋(FBX/프리팹)은 수정하지 않습니다.
// 자물쇠 안쪽 실린더의 홈은 같은 에셋의 열쇠(DrawerKey, 0.1배)와 크기가 맞습니다.
// 함께 설정하는 것: 서랍 손잡이 잡고 당기기(Interaction SDK Grabbable + DrawerSlide),
// 자물쇠 잠금(DrawerLock, 위→아래 빨강/초록/파랑), 색깔별 열쇠 프리팹(DrawerKey_Red/Green/Blue),
// 실행 시 열쇠 3개를 서랍장 윗면에 올려 두는 DresserLockSet.
public static class DresserKeyholeSetup
{
    const string SourcePrefab = "Assets/JustPlay/Сomputer corner tables/Prefabs/Dresser.prefab";
    const string LockPrefab = "Assets/asset_store/key_lock/prefab/prf_lock_01.prefab";
    const string OutPrefab = "Assets/Prefabs/Dresser_Keyhole.prefab";
    const string KeyPrefab = "Assets/Prefabs/DrawerKey.prefab";
    const string KeyFolder = "Assets/Prefabs/DrawerKeys";
    const string KeyMaterialFolder = "Assets/asset_store/key_lock/material/";
    static readonly KeyColor[] DrawerKeys = { KeyColor.Red, KeyColor.Green, KeyColor.Blue }; // 위 → 아래
    const string PlugName = "sm_lock_03";

    // 서랍 로컬 좌표(m) — Dresser.fbx 측정값
    static readonly Vector3 HandleCenter = new Vector3(0f, 0.0435f, -0.287f);
    static readonly Vector3 HandleSize = new Vector3(0.32f, 0.08f, 0.07f);
    const string HandleName = "Handle";
    const string KeyInsertSound = "Assets/Audio/Key/506912__schoman3__key_insert_trimmed.wav";
    const string KeyUnlockSound = "Assets/Audio/Key/118230__joedeshon__hotel_card_key.wav";
    const string KeyGrabSound = "Assets/Audio/Key/788310__realsquink__key-pickup_trimmed.wav";
    const string KeyDropSound = "Assets/Audio/Key/757950__bardenschule__keys-falling_trimmed.wav";
    const string DrawerOpenSound = "Assets/Audio/Drawer/740910__randomrecord19__drawer_open.wav";
    const string DrawerCloseSound = "Assets/Audio/Drawer/740910__randomrecord19__drawer_close.wav";
    const float DrawerMaxOpen = 0.5f;           // 서랍 깊이 약 74cm 중 50cm
    // 서랍장 로컬 좌표(m) — 윗면(y 1.311), 폭 중앙 x -0.4435, 깊이 중앙 z -0.44
    static readonly Vector3[] KeyRestPoints = { new Vector3(-0.66f, 1.311f, -0.44f), new Vector3(-0.4435f, 1.311f, -0.44f), new Vector3(-0.227f, 1.311f, -0.44f) };
    // 열쇠 보관 위치: -1 = 서랍장 윗면(KeyRestPoints), 0 이상 = 그 번호 서랍 안(InDrawerPoint)
    //   빨강 → 윗면, 초록 → 맨 위 서랍(shelf_1) 안, 파랑 → 가운데 서랍(shelf_2) 안
    static readonly int[] KeyStoreDrawer = { -1, 0, 1 };
    // 서랍 로컬 좌표(m): 안쪽 벽 x ±0.335, 바닥 y -0.092, 앞뒤 z -0.19~0.39 → 정면에서 볼 때 오른쪽(+X), 깊이 가운데.
    // 열쇠 원점은 날 끝이고 끝이 안쪽(+Z)을 향하므로, 열쇠 길이(서랍 로컬 약 0.11)의 절반만큼 안쪽에 둠
    static readonly Vector3 InDrawerPoint = new Vector3(0.275f, -0.092f, 0.155f);
    // 단서 종이(A4, CluePaper): 맨 위·가운데 서랍 안 왼쪽 벽에 붙여 세로로 눕힘(이미지 위쪽 = 서랍 안쪽).
    // 서랍 안쪽 앞뒤 길이(서랍 로컬 -0.191~0.392, 월드 약 29.15cm)가 A4 세로(29.7cm)보다 짧아 97%로 줄임.
    // 왼쪽 벽(x -0.335)에서 서랍 로컬 0.005 띄움: 중심 x = -0.335 + 0.005 + (0.21 * 0.97 / 0.5) / 2
    const string PaperPrefab = "Assets/Prefabs/CluePaper/CluePaper.prefab";
    static readonly int[] PaperDrawers = { 0, 1 };
    static readonly string[] PaperImages = { "Clues/Drawer1_Top", "Clues/Drawer2_Middle" }; // Assets/Resources/ 기준
    static readonly Vector3 InDrawerPaperPoint = new Vector3(-0.126f, -0.092f, 0.1f);
    const float PaperYaw = 0f;
    const float PaperScale = 0.97f;
    // 단서 공책(B5, ClueProp): 맨 아래 서랍 안 가운데, 세로(표지 위쪽 = 서랍 안쪽). Lift = 공책 두께의 절반 + 여유
    const string NotepadPrefab = "Assets/Prefabs/ClueNotepad/ClueNotepad_B5.prefab";
    const int NotepadDrawer = 2;
    static readonly Vector3 InDrawerNotepadPoint = new Vector3(0f, -0.092f, 0.1f);
    const float NotepadLift = 0.0073f;
    static readonly string[] DrawerNames = { "shelf_1", "shelf_2", "shelf_3" }; // 위 → 아래
    static readonly string[] OldChildNames = { "Keyhole", "Lock" };
    const string LockName = "Lock";

    const float LockScale = 0.1f;        // 열쇠(DrawerKey)와 같은 배율
    // prf_lock_01 로컬 기준: 실린더 축 = +Y(바깥쪽), 장식판 뒷면(앞판에 닿는 면) = y -0.075
    const float LockMountY = -0.075f;

    [MenuItem("Tools/Props/Create Dresser with locks (all drawers)")]
    public static void Create()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefab) ?? throw new InvalidOperationException("Dresser prefab not found: " + SourcePrefab);
        var lockPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LockPrefab) ?? throw new InvalidOperationException("Lock prefab not found: " + LockPrefab);

        var keyPrefabs = DrawerKeys.Select(CreateKeyPrefab).ToArray();
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        try
        {
            var slots = new List<DresserLockSet.Slot>();
            var slides = new List<DrawerSlide>();
            for (int i = 0; i < DrawerNames.Length; i++)
            {
                var drawerName = DrawerNames[i];
                var drawer = instance.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == drawerName)
                             ?? throw new InvalidOperationException(drawerName + " not found.");
                foreach (var old in drawer.Cast<Transform>().Where(t => OldChildNames.Contains(t.name)).ToArray())
                    UnityEngine.Object.DestroyImmediate(old.gameObject);

                var (position, outward) = FindKeyholeSpot(drawer.GetComponent<MeshFilter>().sharedMesh);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(lockPrefab, drawer);
                go.name = LockName;
                // 실린더 축(+Y) → 앞판 바깥 법선, 열쇠 홈의 넓은 쪽(+X) → 위 (열쇠 날이 세로로 꽂힘)
                var up = Vector3.ProjectOnPlane(Vector3.up, outward).normalized;
                go.transform.localRotation = Quaternion.LookRotation(Vector3.Cross(up, outward), outward);
                go.transform.localScale = Vector3.one * LockScale;
                // 장식판 뒷면이 앞판 표면에 닿도록 바깥쪽으로 밀어냄
                go.transform.localPosition = position - outward * (LockMountY * LockScale);

                var slide = SetupDrawer(drawer.gameObject);
                slides.Add(slide);
                var lockComp = go.AddComponent<DrawerLock>();
                lockComp.KeyId = DrawerKeys[i];
                lockComp.Drawer = slide;
                lockComp.MountPoint = position;
                lockComp.WorldScale = LockScale;
                lockComp.Plug = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == PlugName);
                if (lockComp.Plug == null) Debug.LogWarning("[DresserLock] Plug '" + PlugName + "' not found; cylinder will not turn.");
                slide.Lock = lockComp;
                slots.Add(new DresserLockSet.Slot { Lock = lockComp, KeyPrefab = keyPrefabs[i], KeyRestPoint = KeyRestPoints[i] });
                Debug.Log($"[DresserLock] Lock ({DrawerKeys[i]}) on {drawerName} at local {position * 100f} cm, outward {outward}.");
            }
            var set = GetOrAdd<DresserLockSet>(instance);
            for (int i = 0; i < slots.Count; i++)
                if (KeyStoreDrawer[i] >= 0)
                {
                    slots[i].StoreInDrawer = slides[KeyStoreDrawer[i]];
                    slots[i].KeyRestPoint = InDrawerPoint;
                }
            set.Slots = slots.ToArray();
            var paper = AssetDatabase.LoadAssetAtPath<CluePaper>(PaperPrefab);
            if (paper == null) Debug.LogWarning("[DresserLock] Clue paper prefab not found: " + PaperPrefab);
            set.Papers = paper == null ? new DresserLockSet.PaperSlot[0] : PaperDrawers.Select((d, i) => new DresserLockSet.PaperSlot
            {
                Prefab = paper, Drawer = slides[d], RestPoint = InDrawerPaperPoint, RestYaw = PaperYaw, Scale = PaperScale, ImageResource = PaperImages[i]
            }).ToArray();
            var notepad = AssetDatabase.LoadAssetAtPath<ClueProp>(NotepadPrefab);
            if (notepad == null) Debug.LogWarning("[DresserLock] Clue notepad prefab not found: " + NotepadPrefab);
            set.Props = notepad == null ? new DresserLockSet.PropSlot[0] : new[]
            {
                new DresserLockSet.PropSlot { Prefab = notepad, Drawer = slides[NotepadDrawer], RestPoint = InDrawerNotepadPoint, RestYaw = 0f, Lift = NotepadLift }
            };

            PrefabUtility.SaveAsPrefabAsset(instance, OutPrefab); // 원본의 Prefab Variant로 저장 (GUID 유지)
            AssetDatabase.SaveAssets();
            Debug.Log($"[DresserLock] Saved {OutPrefab} with {DrawerNames.Length} locks (scale x{LockScale}), drawer grab and keys {string.Join(", ", DrawerKeys)}.");
            var saved = AssetDatabase.LoadAssetAtPath<GameObject>(OutPrefab);
            Selection.activeObject = saved;
            EditorGUIUtility.PingObject(saved); // Project 창에서 해당 폴더를 열고 강조 표시
        }
        finally { UnityEngine.Object.DestroyImmediate(instance); }
    }

    // Unity 오브젝트는 '없음'이 진짜 null이 아니어서 ?? 연산자가 동작하지 않음 → TryGetComponent로 확인
    static T GetOrAdd<T>(GameObject go) where T : Component => go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();

    // 서랍: 손잡이 콜라이더 + 키네마틱 Rigidbody + 손으로 잡기(Grabbable/HandGrabInteractable) + 당기기(DrawerSlide)
    static DrawerSlide SetupDrawer(GameObject drawer)
    {
        // 서랍 몸체: 키네마틱 Rigidbody + 오목 메시 콜라이더 → 떨어진 열쇠가 서랍 안/위에 걸림 (물리 전용, 잡기에는 안 씀)
        var rb = GetOrAdd<Rigidbody>(drawer);
        rb.isKinematic = true;
        rb.useGravity = false;
        var meshCol = GetOrAdd<MeshCollider>(drawer);
        meshCol.sharedMesh = drawer.GetComponent<MeshFilter>().sharedMesh;
        meshCol.convex = false;
        var slide = GetOrAdd<DrawerSlide>(drawer);
        slide.MaxOpen = DrawerMaxOpen;
        slide.OpenSound = AssetDatabase.LoadAssetAtPath<AudioClip>(DrawerOpenSound);
        slide.CloseSound = AssetDatabase.LoadAssetAtPath<AudioClip>(DrawerCloseSound);

        // 손잡이: 잡기 판정은 여기에만 (서랍 앞면 전체가 잡히면 자물쇠에 꽂힌 열쇠 대신 서랍이 잡힘)
        var handleTf = drawer.transform.Find(HandleName);
        var handle = handleTf != null ? handleTf.gameObject : new GameObject(HandleName);
        handle.transform.SetParent(drawer.transform, false);
        handle.transform.localPosition = HandleCenter;
        handle.transform.localRotation = Quaternion.identity;
        handle.transform.localScale = Vector3.one;
        var handleRb = GetOrAdd<Rigidbody>(handle);
        handleRb.isKinematic = true;
        handleRb.useGravity = false;
        var box = GetOrAdd<BoxCollider>(handle);
        box.center = Vector3.zero;
        box.size = HandleSize;
        SetupGrab(handle, handleRb, slide, drawer.transform, new[] { drawer.GetComponent<Renderer>() });
        return slide;
    }

    static void SetupGrab(GameObject go, Rigidbody rb, ITransformer transformer, Transform target, Renderer[] highlight)
    {
        var grabbable = GetOrAdd<Grabbable>(go);
        grabbable.InjectOptionalTargetTransform(target);
        grabbable.InjectOptionalOneGrabTransformer(transformer);
        grabbable.InjectOptionalTwoGrabTransformer(transformer);
        grabbable.InjectOptionalThrowWhenUnselected(false);
        var hand = GetOrAdd<HandGrabInteractable>(go);
        hand.InjectRigidbody(rb);
        hand.InjectOptionalPointableElement(grabbable);
        hand.InjectSupportedGrabTypes(GrabTypeFlags.All);
        var glow = GetOrAdd<GrabHighlight>(go);
        glow.Interactable = hand;
        glow.Targets = highlight;
        EditorUtility.SetDirty(grabbable);
        EditorUtility.SetDirty(hand);
    }

    // DrawerKey.prefab을 바탕으로 색깔별 열쇠 Variant를 만들고 손으로 잡기/꽂기 기능을 붙임
    static DrawerKey CreateKeyPrefab(KeyColor color)
    {
        var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KeyPrefab) ?? throw new InvalidOperationException("Key prefab not found: " + KeyPrefab);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(KeyMaterialFolder + "m_key_" + color.ToString().ToLowerInvariant() + "_01.mat")
                  ?? throw new InvalidOperationException("Key material not found for " + color);
        if (!AssetDatabase.IsValidFolder(KeyFolder)) { Directory.CreateDirectory(KeyFolder); AssetDatabase.Refresh(); }
        var key = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
        try
        {
            key.name = "DrawerKey_" + color;
            foreach (var r in key.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = mat;
            var comp = GetOrAdd<DrawerKey>(key);
            comp.KeyId = color;
            comp.InsertSound = AssetDatabase.LoadAssetAtPath<AudioClip>(KeyInsertSound);
            comp.UnlockSound = AssetDatabase.LoadAssetAtPath<AudioClip>(KeyUnlockSound);
            comp.GrabSound = AssetDatabase.LoadAssetAtPath<AudioClip>(KeyGrabSound);
            comp.DropSound = AssetDatabase.LoadAssetAtPath<AudioClip>(KeyDropSound);
            if (comp.InsertSound == null || comp.UnlockSound == null) Debug.LogWarning("[DresserLock] Key sound missing: " + KeyInsertSound + " / " + KeyUnlockSound);
            // 놓으면 중력으로 떨어지고 바닥/책상/서랍장에 부딪혀 멈춤 (잡는 동안·꽂혀 있는 동안은 스크립트가 Kinematic으로 고정)
            var rb = key.GetComponent<Rigidbody>();
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.mass = 0.02f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            SetupGrab(key, rb, comp, key.transform, key.GetComponentsInChildren<Renderer>(true));
            var saved = PrefabUtility.SaveAsPrefabAsset(key, $"{KeyFolder}/DrawerKey_{color}.prefab");
            return saved.GetComponent<DrawerKey>();
        }
        finally { UnityEngine.Object.DestroyImmediate(key); }
    }

    // 서랍 메시(로컬)에서 앞판 앞면과 손잡이를 찾아, 손잡이와 앞판 윗변 사이 가운데 지점과 바깥 법선을 반환
    static (Vector3 position, Vector3 normal) FindKeyholeSpot(Mesh mesh)
    {
        var v = mesh.vertices;
        var b = mesh.bounds;
        // 손잡이 쪽(앞)은 z 끝의 정점들이 좁게 모여 있는 쪽
        float Spread(float z) { var s = v.Where(p => Mathf.Abs(p.z - z) < 0.01f).ToArray(); return s.Max(p => p.x) - s.Min(p => p.x); }
        float front = Spread(b.min.z) < Spread(b.max.z) ? -1f : 1f;  // 앞쪽 = z 부호
        // 앞판: 서랍 폭 전체에 걸친 정점 중 가장 앞쪽 면
        var wide = v.Where(p => Mathf.Abs(p.x - b.center.x) > b.extents.x * 0.95f).ToArray();
        var faceZ = front < 0 ? wide.Min(p => p.z) : wide.Max(p => p.z);
        var face = wide.Where(p => Mathf.Abs(p.z - faceZ) < 0.006f).ToArray();
        // 앞판보다 앞으로 튀어나온 정점 = 손잡이
        var handle = v.Where(p => (p.z - faceZ) * front > 0.006f).ToArray();
        float topY = face.Max(p => p.y), bottomY = face.Min(p => p.y);
        float centerX = (face.Max(p => p.x) + face.Min(p => p.x)) * 0.5f;
        float y = handle.Length > 0 ? (handle.Max(p => p.y) + topY) * 0.5f : (topY + bottomY) * 0.5f;

        // 앞판이 살짝 기울어 있을 수 있어 평면(z = a x + b y + c)을 맞춰 표면 위치와 법선을 계산
        var (a, bb, c) = FitPlane(face);
        var z = a * centerX + bb * y + c;
        var normal = new Vector3(-a, -bb, 1f).normalized * Mathf.Sign(front);
        return (new Vector3(centerX, y, z), normal);
    }

    static (float a, float b, float c) FitPlane(IList<Vector3> pts)
    {
        double sxx = 0, sxy = 0, sx = 0, syy = 0, sy = 0, sxz = 0, syz = 0, sz = 0; int n = pts.Count;
        foreach (var p in pts) { sxx += p.x * p.x; sxy += p.x * p.y; sx += p.x; syy += p.y * p.y; sy += p.y; sxz += p.x * p.z; syz += p.y * p.z; sz += p.z; }
        var m = new double[3, 4] { { sxx, sxy, sx, sxz }, { sxy, syy, sy, syz }, { sx, sy, n, sz } };
        for (int i = 0; i < 3; i++)
        {
            int piv = i; for (int r = i + 1; r < 3; r++) if (Math.Abs(m[r, i]) > Math.Abs(m[piv, i])) piv = r;
            for (int k = 0; k < 4; k++) (m[i, k], m[piv, k]) = (m[piv, k], m[i, k]);
            if (Math.Abs(m[i, i]) < 1e-12) return (0, 0, (float)(sz / n)); // 퇴화 시 평평한 면으로
            for (int r = 0; r < 3; r++) if (r != i) { var f = m[r, i] / m[i, i]; for (int k = 0; k < 4; k++) m[r, k] -= f * m[i, k]; }
        }
        return ((float)(m[0, 3] / m[0, 0]), (float)(m[1, 3] / m[1, 1]), (float)(m[2, 3] / m[2, 2]));
    }
}
