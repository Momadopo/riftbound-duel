using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Riftbound
{
    [RequireComponent(typeof(Outline))]
    internal sealed class FocusOutline : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        private Outline outline;

        private void Awake()
        {
            outline = GetComponent<Outline>();
            outline.effectColor = DuelUiStyle.Gold;
            outline.effectDistance = new Vector2(2.5f, -2.5f);
            outline.enabled = false;
        }

        public void OnSelect(BaseEventData eventData) => outline.enabled = true;
        public void OnDeselect(BaseEventData eventData) => outline.enabled = false;
    }
}
