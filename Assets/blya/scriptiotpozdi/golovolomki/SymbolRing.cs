using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class SymbolRing : MonoBehaviour
    {
        [SerializeField] private Grabbable grab;
        [SerializeField] private Behaviour controllerGrab;
        [SerializeField] private Behaviour handGrab;
        [SerializeField] private Transform[] marks;
        private readonly RingPosition position = new();
        private SymbolPuzzleView owner;
        private Vector3 center;
        private Quaternion basis;
        private float angle;
        private float holdAngle;
        private float initialAngle;
        private int? pointer;

        public int Selection => position.Index;
        public bool Held => pointer.HasValue || grab.SelectingPoints?.Count > 0;

        private void Awake() => grab.WhenPointerEventRaised += OnPointer;
        private void OnDestroy() => grab.WhenPointerEventRaised -= OnPointer;

        internal void Initialize(SymbolPuzzleView puzzle, IReadOnlyList<int> glyphs, Transform[] symbols)
        {
            owner = puzzle;
            center = transform.localPosition;
            basis = transform.localRotation;
            for (int i = 0; i < marks.Length; i++)
                Instantiate(symbols[glyphs[i]], marks[i], false);
            ApplyPose();
        }

        internal void SetInteractable(bool value)
        {
            controllerGrab.enabled = value;
            handGrab.enabled = value;
        }

        internal void Step()
        {
            position.Step(1);
            angle = position.Index * 90;
            ApplyPose();
        }

        private void OnPointer(PointerEvent e)
        {
            if (owner == null)
                return;
            if (e.Type == PointerEventType.Select && !pointer.HasValue && owner.CanTurn)
            {
                holdAngle = PointerAngle(e.Pose.position);
                initialAngle = angle;
                pointer = e.Identifier;
            }
            else if (pointer == e.Identifier && e.Type == PointerEventType.Move && owner.CanTurn)
            {
                angle = initialAngle + Mathf.DeltaAngle(holdAngle, PointerAngle(e.Pose.position));
            }
            else if (pointer == e.Identifier && (e.Type == PointerEventType.Unselect || e.Type == PointerEventType.Cancel))
            {
                if (e.Type == PointerEventType.Unselect && owner.CanTurn)
                    position.Snap(angle);
                EndHold();
                owner.RingChanged();
            }
        }

        private float PointerAngle(Vector3 world)
        {
            Vector3 local = Quaternion.Inverse(basis) * (transform.parent.InverseTransformPoint(world) - center);
            return Mathf.Atan2(-local.x, local.y) * Mathf.Rad2Deg;
        }

        private void LateUpdate()
        {
            if (owner != null)
                ApplyPose();
        }

        private void ApplyPose()
        {
            // Захват задаёт угол. Ось, положение и наклон механизма остаются закреплены.
            transform.SetLocalPositionAndRotation(center, basis * Quaternion.AngleAxis(angle, Vector3.forward));
        }

        private void EndHold()
        {
            pointer = null;
            angle = position.Index * 90;
            ApplyPose();
        }

        private void OnDisable()
        {
            if (owner != null)
                EndHold();
        }
    }
}
