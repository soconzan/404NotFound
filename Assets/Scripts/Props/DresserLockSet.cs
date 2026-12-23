using System.Collections.Generic;
using UnityEngine;

namespace Classroom.Props
{
    // 서랍장 루트에 붙어, 실행 시 각 서랍에 맞는 열쇠를 서랍장 윗면(또는 서랍 안)에 놓고, 단서 종이를 서랍 안에 넣어 둡니다.
    // 열쇠는 서랍장 크기와 상관없이 원래 크기(프리팹 크기)로 생성됩니다.
    // 열쇠·종이는 서랍장의 자식이 아니므로, 서랍장이 꺼지거나(예: 편집용 Classroom 미리보기가 숨겨질 때)
    // 삭제되면 이 서랍장이 만든 열쇠·종이도 함께 꺼지거나 삭제됩니다.
    public sealed class DresserLockSet : MonoBehaviour
    {
        [System.Serializable]
        public sealed class Slot
        {
            public DrawerLock Lock;
            public DrawerKey KeyPrefab;
            [Tooltip("비워 두면 서랍장 윗면에, 지정하면 그 서랍 안에 보관 (서랍을 따라 움직임)")]
            public DrawerSlide StoreInDrawer;
            [Tooltip("열쇠 끝(원점)을 놓을 위치. StoreInDrawer가 있으면 그 서랍 로컬 좌표, 없으면 서랍장 로컬 좌표")]
            public Vector3 KeyRestPoint;
        }

        // 서랍 안에 넣어 두는 단서 종이
        [System.Serializable]
        public sealed class PaperSlot
        {
            public CluePaper Prefab;
            public DrawerSlide Drawer;
            [Tooltip("종이 중심 위치 (서랍 로컬 좌표, 서랍 바닥 높이)")]
            public Vector3 RestPoint;
            [Tooltip("서랍 기준 회전(도). 종이 이미지의 위쪽이 향하는 방향")]
            public float RestYaw;
            [Tooltip("종이 크기 배율 (서랍 안에 꼭 맞게 줄일 때)")]
            public float Scale = 1f;
            [Tooltip("앞면 이미지. 비워 두면 ImageResource 경로(Resources 폴더 기준)에서 불러옴")]
            public Texture2D Image;
            public string ImageResource;
        }

        // 서랍 안에 넣어 두는 단서 물건 (공책 등)
        [System.Serializable]
        public sealed class PropSlot
        {
            public ClueProp Prefab;
            public DrawerSlide Drawer;
            [Tooltip("물건 원점 위치 (서랍 로컬 좌표, 서랍 바닥 높이)")]
            public Vector3 RestPoint;
            [Tooltip("서랍 기준 회전(도)")]
            public float RestYaw;
            [Tooltip("서랍 바닥에서 물건 원점까지 띄울 높이 (월드 m) — 물건 두께의 절반 정도")]
            public float Lift;
        }

        public Slot[] Slots;
        public PaperSlot[] Papers;
        public PropSlot[] Props;
        [Tooltip("열쇠 두께의 절반 (월드 m) — 윗면에 눕혀 놓을 때 띄우는 높이")]
        public float KeyRestLift = 0.0037f;

        private readonly List<GameObject> spawned = new List<GameObject>();

        private void Start()
        {
            SpawnKeys();
            SpawnPapers();
            SpawnProps();
        }

        private void SpawnProps()
        {
            if (Props == null) return;
            foreach (var p in Props)
            {
                if (p == null || p.Prefab == null || p.Drawer == null) continue;
                var basis = p.Drawer.transform;
                var pos = basis.TransformPoint(p.RestPoint) + basis.up * p.Lift;
                var rot = basis.rotation * Quaternion.Euler(0f, p.RestYaw, 0f);
                var prop = Instantiate(p.Prefab, pos, rot);
                prop.name = p.Prefab.name + " (" + basis.name + ")";
                prop.StoreIn(p.Drawer);
                spawned.Add(prop.gameObject);
            }
        }

        private void SpawnPapers()
        {
            if (Papers == null) return;
            foreach (var p in Papers)
            {
                if (p == null || p.Prefab == null || p.Drawer == null) continue;
                var basis = p.Drawer.transform;
                var pos = basis.TransformPoint(p.RestPoint) + basis.up * (p.Prefab.Thickness * 0.5f + 0.0005f);
                var rot = basis.rotation * Quaternion.Euler(0f, p.RestYaw, 0f);
                var paper = Instantiate(p.Prefab, pos, rot);
                if (p.Scale > 0f && !Mathf.Approximately(p.Scale, 1f)) paper.transform.localScale = Vector3.one * p.Scale;
                paper.name = p.Prefab.name + " (" + basis.name + ")";
                if (p.Image != null) paper.FrontImage = p.Image;
                if (!string.IsNullOrEmpty(p.ImageResource)) paper.FrontImageResource = p.ImageResource;
                paper.StoreIn(p.Drawer);
                spawned.Add(paper.gameObject);
            }
        }

        private void SpawnKeys()
        {
            if (Slots == null) return;
            foreach (var s in Slots)
            {
                if (s == null || s.KeyPrefab == null) continue;
                var basis = s.StoreInDrawer != null ? s.StoreInDrawer.transform : transform;
                var pos = basis.TransformPoint(s.KeyRestPoint) + basis.up * KeyRestLift;
                // 눕혀 놓기: 날의 넓은 면이 위를 보도록 앞뒤 축으로 90도, 열쇠 끝은 안쪽(+Z)을 향함
                var rot = basis.rotation * Quaternion.Euler(0f, 0f, 90f);
                var key = Instantiate(s.KeyPrefab, pos, rot);
                key.name = s.KeyPrefab.name;
                if (s.Lock != null) key.KeyId = s.Lock.KeyId;
                if (s.StoreInDrawer != null) key.StoreIn(s.StoreInDrawer);
                spawned.Add(key.gameObject);
            }
        }

        private void OnEnable() => SetKeysActive(true);
        private void OnDisable() => SetKeysActive(false);

        private void OnDestroy()
        {
            foreach (var go in spawned)
                if (go != null) Destroy(go);
            spawned.Clear();
        }

        private void SetKeysActive(bool active)
        {
            foreach (var go in spawned)
                if (go != null) go.SetActive(active);
        }
    }
}
