using UnityEngine;

namespace ARML.Interaction
{
    /// <summary>Colors a <see cref="HandGrabbable"/> by what the hand is doing with it (debug / test feedback)</summary>
    [RequireComponent(typeof(HandGrabbable))]
    public class HandGrabStateColor : MonoBehaviour
    {
        public Color idle = Color.white;
        public Color hovered = Color.yellow;
        public Color grabbed = Color.green;
        public Color waitingForHand = new Color(1f, 0.5f, 0f);

        [Tooltip("Defaults to the Renderer on this object")]
        public Renderer targetRenderer;

        private HandGrabbable _grabbable;

        private void OnEnable()
        {
            _grabbable = GetComponent<HandGrabbable>();
            if (targetRenderer == null) targetRenderer = GetComponent<Renderer>();
            _grabbable.HandVisualChanged += Apply;
            Apply(_grabbable.HandVisual);
        }

        private void OnDisable()
        {
            if (_grabbable != null) _grabbable.HandVisualChanged -= Apply;
        }

        private void Apply(HandGrabVisual visual)
        {
            if (targetRenderer == null) return;
            switch (visual)
            {
                case HandGrabVisual.Hovered: targetRenderer.material.color = hovered; break;
                case HandGrabVisual.Grabbed: targetRenderer.material.color = grabbed; break;
                case HandGrabVisual.WaitingForHand: targetRenderer.material.color = waitingForHand; break;
                default: targetRenderer.material.color = idle; break;
            }
        }
    }
}
