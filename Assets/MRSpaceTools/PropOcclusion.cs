using UnityEngine;
namespace Classroom.SpaceTools
{
    // 가상 소품(서랍장, 문, 단서 종이·공책, 열쇠)에 실제 물체 가림(occlusion) 재질을 적용합니다.
    // MRRealityPresentation.ApplyMonitorOcclusion과 같지만, Meta의 OcclusionLit 셰이더는 주변광이 0이라
    // 빛을 직접 받지 않는 면이 검게 나오므로 주변광을 넣은 MRSpaceTools/PropOcclusionLit 셰이더로 바꿉니다.
    // 이 인터페이스를 가진 컴포넌트 아래의 렌더러는 가림(occlusion) 재질로 바꾸지 않습니다.
    // 발광(Emission)·글씨(TextMeshPro) 등 원래 재질 기능이 필요한 소품용 (예: 키패드 화면).
    public interface IKeepOriginalMaterials { }

    public static class PropOcclusion
    {
        private const string MetaShader = "EnvironmentDepth/OcclusionLit";
        private const string TemplatePath = "MRSpaceTools/PropOcclusion";

        // depthBias: 가상 물체를 실제 표면보다 이만큼(m) 앞에 있는 것으로 보고 가림 판정 (기본 1cm).
        //   바닥·책상에 납작하게 놓이는 작은 물건은 깊이 측정 오차로 실제 표면에 가려지기 쉬워 더 크게 줌
        // 이미 가림 재질로 바뀐 물체의 깊이 보정만 바꿈 (재질은 물체마다 복사본이라 다른 물체에 영향 없음)
        public static void SetDepthBias(GameObject root, float depthBias)
        {
            if (root == null) return;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && material.HasProperty("_EnvironmentDepthBias")) material.SetFloat("_EnvironmentDepthBias", depthBias);
        }

        public static void Apply(GameObject root, float depthBias = -1f)
        {
            MRRealityPresentation.ApplyMonitorOcclusion(root);
            var template = Resources.Load<Material>(TemplatePath);
            if (template == null) { Debug.LogWarning("[PropOcclusion] Template material missing: " + TemplatePath); return; }
            var ambient = template.GetColor("_AmbientColor");
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                {
                    if (material == null || material.shader == null || material.shader.name != MetaShader) continue;
                    var queue = material.renderQueue; // 셰이더를 바꾸면 렌더 순서가 초기화될 수 있어 먼저 기억
                    material.shader = template.shader;
                    material.SetColor("_AmbientColor", ambient);
                    // 투명 재질(덮개 PNG)이었으면 알파를 살려 투명하게 그림
                    if (queue >= 3000)
                    {
                        material.renderQueue = queue;
                        material.SetFloat("_AlphaPremultiply", 1f);
                        material.SetOverrideTag("RenderType", "Transparent");
                    }
                }
            if (depthBias < 0f) return;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && material.HasProperty("_EnvironmentDepthBias")) material.SetFloat("_EnvironmentDepthBias", depthBias);
        }
    }
}
