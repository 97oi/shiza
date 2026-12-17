using Oculus.Interaction;
using UnityEngine;

namespace Schizophasia
{
    public sealed class RoomResizeHandle : MonoBehaviour
    {
        [SerializeField] private Grabbable grab;
        private RoomSetupController owner;
        private int axis;
        private bool held;
        private Vector3 opposite;
        private Vector3 direction;

        internal bool IsHeld => grab != null && grab.SelectingPoints?.Count > 0;

        internal void Bind(RoomSetupController setup, int index)
        {
            owner = setup;
            axis = index;
        }

        internal void Refresh(RoomLocalShape shape)
        {
            if (held || IsHeld)
                return;
            Vector3 localAxis = Vector3.zero;
            localAxis[axis] = 1f;
            Vector3 outward = shape.Rotation * localAxis;
            transform.SetPositionAndRotation(shape.Center + outward * shape.Size[axis] * .5f, shape.Rotation);
        }

        private void LateUpdate()
        {
            if (owner == null || !owner.TryGetResizeAxis(axis, out var end, out var outward))
                return;
            bool selecting = IsHeld;
            if (selecting && !held)
            {
                opposite = end;
                direction = outward;
            }
            if (selecting || held)
                owner.ResizeByEdge(axis, opposite, direction, transform.position);
            bool released = held && !selecting;
            held = selecting;
            if (released)
                owner.FinishResize();
        }
    }
}
