using UnityEngine;
using UnityEngine.UI;

namespace Canasta.UnityLayer
{
    /// <summary>Draw pile, left of center: card back + remaining count.</summary>
    public class DrawPileView : MonoBehaviour
    {
        [SerializeField] private Text countLabel;

        public void Render(int remaining)
        {
            if (countLabel != null) countLabel.text = remaining.ToString();
        }
    }
}
