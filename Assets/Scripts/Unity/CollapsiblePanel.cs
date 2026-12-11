using UnityEngine;
using UnityEngine.UI;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// A clickable header that shows/hides a content GameObject beneath it. Used for
    /// the "Opponent's melds" / "Your melds" sections, which can otherwise take up a
    /// lot of the meld column once a player has several melds - collapsed by default,
    /// click the header to expand and see the actual melded cards.
    /// </summary>
    public class CollapsiblePanel : MonoBehaviour
    {
        [SerializeField] private GameObject content;
        [SerializeField] private Text headerLabel;
        [SerializeField] private string headerText;
        [SerializeField] private bool startExpanded;

        private bool _expanded;

        private void Awake()
        {
            SetExpanded(startExpanded);
        }

        public void ToggleClicked()
        {
            SetExpanded(!_expanded);
        }

        private void SetExpanded(bool expanded)
        {
            _expanded = expanded;
            if (content != null) content.SetActive(expanded);
            if (headerLabel != null) headerLabel.text = (expanded ? "▼ " : "▶ ") + headerText;
        }
    }
}
