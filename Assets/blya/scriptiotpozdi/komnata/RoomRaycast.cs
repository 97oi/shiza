using System.Linq;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using Label = Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels;

namespace Schizophasia
{
    public readonly struct RoomRayHit
    {
        public readonly float Distance;
        public readonly MRUKAnchor Anchor;
        public readonly RoomLocalShape Local;
        public bool Selectable => Anchor != null || Local != null;
        public string TargetName => Local?.Name ?? Anchor?.name;

        public RoomRayHit(float distance, MRUKAnchor anchor = null, RoomLocalShape local = null)
        {
            Distance = distance;
            Anchor = anchor;
            Local = local;
        }

        public bool SameTarget(RoomRayHit other) => Selectable && Anchor == other.Anchor && Local == other.Local;
    }

    public sealed partial class RoomSetupController
    {
        internal const float RayTie = 0.003f;
        private readonly RaycastHit[] rayHits = new RaycastHit[128];

        internal RoomRayHit FirstRoomSurface(Ray ray, float reach, Transform ui = null)
        {
            var best = new RoomRayHit(float.PositiveInfinity);
            if (!CanUseRoomRay) return best;

            // Коллайдер без якоря тоже блокирует луч.
            int count = Physics.RaycastNonAlloc(ray, rayHits, reach, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            if (count == rayHits.Length) return new RoomRayHit(0f);
            for (int i = 0; i < count; i++)
            {
                var hit = rayHits[i];
                var collider = hit.collider;
                if (collider.transform.IsChildOf(head.root) || ui != null && collider.transform.IsChildOf(ui)
                    || collider.GetComponent<RoomManualCollider>() != null)
                    continue;

                var owner = collider.GetComponentInParent<MRUKAnchor>();
                bool selectable = owner != null && objects.Contains(owner) && !localObjects.Any(s => s.Source == owner);
                Consider(ref best, new RoomRayHit(hit.distance, selectable ? owner : null));
            }

            foreach (var anchor in objects)
            {
                bool represented = localObjects.Any(s => s.Source == anchor);
                if (anchor.Raycast(ray, reach, out var hit))
                    Consider(ref best, new RoomRayHit(hit.distance, represented ? null : anchor));
                if (anchor.HasAnyLabel(Label.WALL_FACE | Label.INNER_WALL_FACE) &&
                    WallIntersection(anchor, ray, reach, out float wallDistance))
                    Consider(ref best, new RoomRayHit(wallDistance, represented ? null : anchor));
            }

            foreach (var shape in localObjects)
                if (shape.Raycast(ray, reach, out float distance))
                    Consider(ref best, new RoomRayHit(distance, local: shape));
            return best;
        }

        private static void Consider(ref RoomRayHit best, RoomRayHit hit)
        {
            if (hit.Distance < best.Distance)
                best = hit;
        }

        private static bool WallIntersection(MRUKAnchor anchor, Ray ray, float reach, out float distance)
        {
            var plane = new Plane(anchor.transform.forward, anchor.transform.position);
            if (!plane.Raycast(ray, out distance) || distance > reach) return false;
            var point = anchor.transform.InverseTransformPoint(ray.GetPoint(distance));
            var p = new Vector2(point.x, point.y);
            return anchor.PlaneBoundary2D.Count >= 3
                ? RoomPlacement.InPolygon(p, anchor.PlaneBoundary2D)
                : anchor.PlaneRect is Rect rect && rect.Contains(p);
        }
    }
}
