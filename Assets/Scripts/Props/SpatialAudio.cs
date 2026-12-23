using UnityEngine;

namespace Classroom.Props
{
    // 소품 효과음용 3D 공간 음향 AudioSource를 만듭니다.
    // 가까울수록 크게, 머리 방향에 따라 앞뒤·좌우·위아래가 구분되도록 Meta XR Audio(HRTF) 공간화를 사용합니다.
    public static class SpatialAudio
    {
        public static AudioSource Create(GameObject go, float volume, float minDistance, float maxDistance, float gainBoostDb)
        {
            // Meta XR Audio 설정(MetaXRAudioSource)은 같은 오브젝트의 '첫 번째' AudioSource에만 연결됨.
            // 이미 AudioSource가 있는 오브젝트(예: 키패드 에셋)에 하나 더 붙이면 새 소리에 공간화 설정이 안 들어가므로
            // 그런 경우에는 자식 오브젝트를 만들어 거기에 붙임.
            if (go.GetComponent<AudioSource>() != null || go.GetComponent<MetaXRAudioSource>() != null)
            {
                var child = new GameObject("SpatialAudio");
                child.transform.SetParent(go.transform, false);
                go = child;
            }
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.volume = volume;
            src.spatialBlend = 1f;          // 완전 3D
            src.spatialize = true;          // Meta XR Audio(HRTF)
            ApplyRolloff(src, minDistance, maxDistance);
            src.dopplerLevel = 0f;
            src.spread = 0f;
            var meta = go.AddComponent<MetaXRAudioSource>();
            meta.EnableSpatialization = true;
            meta.GainBoostDb = gainBoostDb; // HRTF로 작아지는 만큼 보정
            return src;
        }

        // 거리 감쇠: minDistance까지는 최대 크기, 그 뒤로는 Unity 기본과 같은 로그형(min/거리)으로 줄고,
        // maxDistance의 마지막 30% 구간에서 부드럽게 0이 됨 → maxDistance를 넘으면 들리지 않음.
        // (Unity 기본 Logarithmic은 maxDistance를 넘어도 소리가 0이 되지 않고 그 크기로 계속 들림)
        public static void ApplyRolloff(AudioSource src, float minDistance, float maxDistance)
        {
            maxDistance = Mathf.Max(maxDistance, minDistance + 0.01f);
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Custom;
            var fadeStart = Mathf.Lerp(minDistance, maxDistance, 0.7f);
            var keys = new System.Collections.Generic.List<Keyframe> { new Keyframe(0f, 1f) };
            const int steps = 24;
            for (int i = 0; i <= steps; i++)
            {
                var d = Mathf.Lerp(minDistance, maxDistance, i / (float)steps);
                var fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fadeStart, maxDistance, d));
                keys.Add(new Keyframe(d / maxDistance, Mathf.Clamp01(minDistance / d * fade)));
            }
            var curve = new AnimationCurve(keys.ToArray());
            for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, curve);
        }
    }
}
