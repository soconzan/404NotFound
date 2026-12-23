using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace Classroom.Props
{
    // 손으로 잡을 수 있는 물체의 상태를 색으로 보여 줍니다.
    //   손이 가까이 옴(Hover) → 살짝 밝게(1.1배), 잡음(Select) → 조금 더 밝게(1.15배), 놓음 → 원래 색
    // 실행 중에 바뀐 재질(예: 가림 셰이더)에도 동작하도록, 처음 표시할 때 현재 재질 색을 기억합니다.
    public sealed class GrabHighlight : MonoBehaviour
    {
        public HandGrabInteractable Interactable;
        public Renderer[] Targets;
        // 너무 크면 MR에서 물체가 하얗게 보임 → 잡혔는지 알 수 있을 정도로만
        public float HoverBoost = 1.1f;
        public float SelectBoost = 1.15f;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Color = Shader.PropertyToID("_Color");
        private readonly Dictionary<Material, (int id, Color color)> originals = new Dictionary<Material, (int, Color)>();

        private void OnEnable()
        {
            if (Interactable != null) Interactable.WhenStateChanged += OnStateChanged;
        }

        private void OnDisable()
        {
            if (Interactable != null) Interactable.WhenStateChanged -= OnStateChanged;
            Apply(1f);
        }

        private void OnStateChanged(InteractableStateChangeArgs args)
        {
            switch (args.NewState)
            {
                case InteractableState.Select: Apply(SelectBoost); break;
                case InteractableState.Hover: Apply(HoverBoost); break;
                default: Apply(1f); break;
            }
        }

        private void Apply(float boost)
        {
            if (Targets == null) return;
            foreach (var r in Targets)
            {
                if (r == null) continue;
                foreach (var m in r.materials) // 이 물체 전용 재질 복사본
                {
                    if (!originals.TryGetValue(m, out var o))
                    {
                        var id = m.HasProperty(BaseColor) ? BaseColor : m.HasProperty(Color) ? Color : 0;
                        if (id == 0) continue;
                        o = (id, m.GetColor(id));
                        originals[m] = o;
                    }
                    var c = o.color * boost;
                    c.a = o.color.a;
                    m.SetColor(o.id, c);
                }
            }
        }
    }
}
