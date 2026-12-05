using UnityEngine;
using UnityEngine.EventSystems;

namespace BCRoot
{
    // A button that opens a web page. It acts on the press, not the click, so the web build can open the page on the
    // release of the same tap, which browsers allow (WebScreen.OpenLink).
    public sealed class LinkButton : MonoBehaviour, IPointerDownHandler
    {
        internal string Url;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!string.IsNullOrEmpty(Url)) WebScreen.OpenLink(Url);
        }
    }
}
