using UnityEngine;
using UnityEngine.UI;

namespace EbiHakoniwa.Presentation
{
    public sealed class VillageButton : Button
    {
        protected override void Awake()
        {
            base.Awake();
            onClick.AddListener(VillageAudio.Click);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            transform.localScale = state == SelectionState.Pressed
                ? new Vector3(.97f, .92f, 1f) : Vector3.one;
        }

        protected override void OnDisable()
        {
            transform.localScale = Vector3.one;
            base.OnDisable();
        }
    }
}
