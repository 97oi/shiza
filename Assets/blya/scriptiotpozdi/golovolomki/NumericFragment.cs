using System.Globalization;
using Oculus.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Schizophasia
{
    public sealed class NumericFragment : MonoBehaviour
    {
        [SerializeField] private Grabbable grab;
        [SerializeField] private Behaviour controllerGrab;
        [SerializeField] private Behaviour handGrab;
        [SerializeField] private Button rayButton;
        [SerializeField] private TMP_Text number;
        [SerializeField] private Transform trayPoint;
        [SerializeField, Min(0.1f)] private float travelSpeed = 1.6f;
        private NumericPuzzleView owner;
        private Transform destination;
        private bool wasHeld;

        public int Value { get; private set; }
        public bool IsHeld => grab.SelectingPoints?.Count > 0;

        internal void Bind(NumericPuzzleView puzzle, int value)
        {
            owner = puzzle;
            Value = value;
            number.SetText(value.ToString(CultureInfo.InvariantCulture));
            ReturnToTray();
            transform.SetPositionAndRotation(trayPoint.position, trayPoint.rotation);
        }

        internal void SetInteractive(bool value)
        {
            controllerGrab.enabled = value;
            handGrab.enabled = value;
            rayButton.interactable = value;
        }

        public void SelectWithRay() => owner.SelectFragment(this);

        internal void MoveTo(Transform point) => destination = point;
        internal void ReturnToTray() => MoveTo(trayPoint);

        private void LateUpdate()
        {
            if (owner == null)
                return;
            bool held = IsHeld;
            if (held && !wasHeld)
            {
                destination = null;
                owner.Focus();
                owner.DetachFragment(this);
            }
            if (!held && wasHeld)
                owner.ReleaseFragment(this);
            wasHeld = held;
            if (held)
                return;

            if (destination == null && owner.IsLost(transform.position))
                ReturnToTray();
            if (destination == null)
                return;
            // Сглаживание работает только после отпускания. Пока фрагмент в руке,
            // его позой управляет штатный Grabbable.
            float delta = Time.unscaledDeltaTime;
            transform.SetPositionAndRotation(
                Vector3.MoveTowards(transform.position, destination.position, travelSpeed * delta),
                Quaternion.RotateTowards(transform.rotation, destination.rotation, 900f * delta));
        }

        private void OnDisable()
        {
            if (owner != null && wasHeld)
                ReturnToTray();
            wasHeld = false;
        }
    }
}
