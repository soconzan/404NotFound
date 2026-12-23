using System;
using System.Collections.Generic;

namespace Classroom.Props
{
    // 잠금 장치(키패드 등)와 문을 이름(Id)으로 연결합니다. 둘이 서로 다른 시점에 생성돼도(앵커 로드 순서 등) 동작합니다.
    public static class DoorLockRegistry
    {
        private static readonly HashSet<string> unlocked = new HashSet<string>();
        public static event Action<string> Unlocked;

        public static bool IsUnlocked(string id) => string.IsNullOrEmpty(id) || unlocked.Contains(id);

        public static void Unlock(string id)
        {
            if (string.IsNullOrEmpty(id) || !unlocked.Add(id)) return;
            Unlocked?.Invoke(id);
        }

        public static void Lock(string id) => unlocked.Remove(id);

        // 모두 다시 잠금 (처음부터 다시 시작할 때)
        public static void LockAll() => unlocked.Clear();
    }
}
