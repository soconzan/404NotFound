using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Classroom.SpaceTools
{
    // 처음부터 다시 시작 (종료 화면 Replay 버튼).
    //   씬(SampleScene)을 다시 불러오고, 처음 실행 때 한 번만 도는 설치 코드
    //   ([RuntimeInitializeOnLoadMethod(AfterSceneLoad)] — 소품·문·시작 흐름·타이머 등)를 다시 실행해 새 게임 상태로 만듦.
    //   씬을 넘어 살아남는(DontDestroyOnLoad) 우리 쪽 설치 오브젝트는 지우고 새로 만듦.
    //   잰 QR 교정 값은 넘겨서 다시 찍지 않아도 됨.
    public static class GameRestart
    {
        public static bool IsRestarting { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            IsRestarting = false;
            EndScreen.ReplayPressed -= Restart;
            EndScreen.ReplayPressed += Restart;
        }

        public static void Restart()
        {
            if (IsRestarting) return;
            IsRestarting = true;
            Debug.Log("[GameRestart] Restarting the game from the beginning.");
            QrCalibration.SaveForReplay();
            Classroom.Props.DoorLockRegistry.LockAll(); // 풀었던 문 잠금도 처음 상태로
            // 씬을 넘어 살아남는 우리 설치 오브젝트(소품·문 배치 등)는 지움 → 다시 설치될 때 새로 생김
            var asm = typeof(GameRestart).Assembly;
            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb == null || mb.GetType().Assembly != asm) continue;
                if (mb.gameObject.scene.name != "DontDestroyOnLoad") continue;
                UnityEngine.Object.Destroy(mb.gameObject);
            }
            SceneManager.sceneLoaded += OnLoaded;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= OnLoaded;
            var asm = typeof(GameRestart).Assembly;
            int n = 0;
            foreach (var type in SafeTypes(asm))
                foreach (var m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var attr = m.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
                    if (attr == null || attr.loadType != RuntimeInitializeLoadType.AfterSceneLoad || m.GetParameters().Length != 0) continue;
                    try { m.Invoke(null, null); n++; }
                    catch (Exception e) { Debug.LogError($"[GameRestart] {type.Name}.{m.Name} failed: {e.InnerException ?? e}"); }
                }
            Debug.Log($"[GameRestart] Scene reloaded; {n} installer(s) run again.");
        }

        private static IEnumerable<Type> SafeTypes(Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { var l = new List<Type>(); foreach (var t in e.Types) if (t != null) l.Add(t); return l; }
        }
    }
}
