using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Schizophasia
{
    public sealed class TabletHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] private GameObject underline;
        private readonly HashSet<int> pointers = new();

        public void OnPointerEnter(PointerEventData pointer)
        {
            pointers.Add(pointer.pointerId);
            underline.SetActive(true);
        }

        public void OnPointerExit(PointerEventData pointer)
        {
            pointers.Remove(pointer.pointerId);
            underline.SetActive(pointers.Count > 0);
        }

        private void OnDisable()
        {
            pointers.Clear();
            if (underline != null)
                underline.SetActive(false);
        }
    }
}
