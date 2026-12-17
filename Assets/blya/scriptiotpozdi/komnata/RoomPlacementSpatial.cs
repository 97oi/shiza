using System.Collections.Generic;
using System.Linq;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using Label = Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels;

namespace Schizophasia
{
    public sealed partial class RoomPlacement
    {
        private static readonly float[] wallOffsets = { 0f, -0.38f, 0.38f, -0.75f, 0.75f };
        private static readonly float[] wallHeights = { 0f, .09f, -.09f };
        private static readonly float[] forwardAngles = { 0f, -22f, 22f, -44f, 44f };
        private static readonly float[] forwardDistances = { 0.8f, 1f, 1.24f };

        private readonly List<Vector2> boundary = new();
        private Transform movingRoot;
        private Vector3 player;
        private bool nearPlayer;

        private void ReadBoundary(Transform head)
        {
            player = head.position;
            boundary.Clear();
#if UNITY_ANDROID && !UNITY_EDITOR
            var inputs = new List<UnityEngine.XR.XRInputSubsystem>();
            var points = new List<Vector3>();
            SubsystemManager.GetSubsystems(inputs);
            foreach (var input in inputs)
            {
                if (!input.running || !input.TryGetBoundaryPoints(points) || points.Count < 3) continue;
                foreach (var local in points)
                {
                    Vector3 world = head.parent ? head.parent.TransformPoint(local) : local;
                    boundary.Add(new Vector2(world.x, world.z));
                }
                break;
            }
#endif
        }

        public static bool WithinBoundary(Vector3 point, IReadOnlyList<Vector2> polygon)
        {
            return polygon.Count < 3 || InPolygon(new Vector2(point.x, point.z), polygon);
        }

        internal const float Slide = .09f;
        private static readonly float[] pullAngles = { 0, -25, 25, -50, 50, -75, 75 };
        private static readonly float[] pullDistances = { .51f, .55f, .59f };

        internal bool TryBringCloser(RoomPlan plan, Transform head, PuzzleRound round, int slot, Transform subject, out RoomZone target)
        {
            target = default;
            if (plan == null || !plan.ContainsHead(head.position) || !standingEyeHeight.HasValue) return false;
            ReadBoundary(head);
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward == Vector3.zero || !WithinBoundary(player, boundary)) return false;
            var type = plan.Puzzles[slot].Placement;
            var reserved = new List<RoomZone>();
            for (int i = 0; i < plan.Puzzles.Count; i++)
                if (i != slot && round.ReservesSlot(i))
                    reserved.Add(plan.Puzzles[i]);
            Vector3 size = SizeFor(type);
            movingRoot = subject;
            try
            {
                foreach (float distance in pullDistances)
                foreach (float angle in pullAngles)
                {
                    var direction = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                    var rotation = Quaternion.LookRotation(-direction);
                    var point = player + direction * distance;
                    point.y = OpenZoneHeight(plan.Room, point, type);
                    if (!TrySpatialZone(plan.Room, point, rotation, type, null, type == PuzzlePlacement.Surface,
                        reserved, -1, out var zone)) continue;

                    var shoulder = player + direction * settings.ShoulderForward - Vector3.up * settings.ShoulderBelowEyes;
                    float depth = type == PuzzlePlacement.Wall ? size.z * .5f - settings.WallBackDepth : 0f;
                    if (!CanReachWorkArea(plan.Room, point, rotation, size, depth, shoulder, null, null)) continue;
                    Vector3 middle = point + direction * (Slide * .5f - depth) + Vector3.up * (size.y * .5f);
                    Vector3 half = size * .5f + Vector3.forward * (Slide * .5f);
                    if (type == PuzzlePlacement.Surface)
                    {
                        float column = point.y - FloorAt(plan.Room, point) - .025f;
                        middle.y -= column * .5f;
                        half.y += column * .5f;
                    }
                    if (!Clear(plan.Room, middle, half, rotation, null)) continue;
                    bool blocked = false;
                    foreach (var other in reserved)
                    {
                        if (Vector3.ProjectOnPlane(other.Approach - point, Vector3.up).magnitude < .40f ||
                            Vector3.ProjectOnPlane(other.Center - player, Vector3.up).magnitude < .33f)
                            blocked = true;
                    }
                    if (blocked) continue;
                    target = zone;
                    return true;
                }
                return false;
            }
            finally
            {
                movingRoot = null;
            }
        }

        private Vector3 SizeFor(PuzzlePlacement placement)
        {
            switch (placement)
            {
                case PuzzlePlacement.Wall: return settings.WallSize;
                case PuzzlePlacement.FreeSpace: return settings.FreeSpaceSize;
                default: return settings.SurfaceSize;
            }
        }

        private bool TryFindWall(MRUKRoom room, Vector3 head, HashSet<MRUKAnchor> excluded,
            IReadOnlyList<RoomZone> existing, out RoomZone zone)
        {
            var walls = room.WallAnchors.Where(wall => wall != null && !excluded.Contains(wall) &&
                wall.PlaneRect.HasValue && !wall.HasAnyLabel(Label.INVISIBLE_WALL_FACE))
                .OrderBy(wall => Mathf.Abs(wall.transform.InverseTransformPoint(head).z));
            foreach (var wall in walls)
            {
                Rect rect = wall.PlaneRect.Value;
                foreach (float height in wallHeights)
                foreach (float offset in wallOffsets)
                {
                    Vector3 point = wall.transform.TransformPoint(new Vector3(
                        rect.center.x + offset * rect.width * 0.4f, rect.center.y, 0));
                    point.y = settings.PreferredRootHeight(PuzzlePlacement.Wall, EyeAt(room, point),
                        settings.WallSize.y) + height;
                    Vector3 outward = Vector3.ProjectOnPlane(wall.transform.forward, Vector3.up).normalized;
                    if (outward == Vector3.zero)
                        continue;

                    Vector3 probe = point + outward * 0.20f;
                    if (!room.IsPositionInRoom(probe))
                        outward = -outward;
                    var rotation = Quaternion.LookRotation(outward);
                    if (TryWallAt(room, wall, point, rotation, existing, -1, out zone))
                        return true;
                }
            }

            zone = default;
            return false;
        }

        private bool TryWallAt(MRUKRoom room, MRUKAnchor wall, Vector3 point, Quaternion rotation,
            IReadOnlyList<RoomZone> existing, int ignore, out RoomZone zone)
        {
            zone = default;
            Vector3 size = settings.WallSize;
            Vector3 front = rotation * Vector3.forward;
            Vector3 right = rotation * Vector3.right;
            Vector3 center = point + Vector3.up * (size.y * 0.5f);
            Vector3 planeCenter = wall.transform.InverseTransformPoint(center);
            Vector3 localRight = wall.transform.InverseTransformVector(right * (size.x * 0.5f + settings.SurfaceMargin));
            Vector3 localUp = wall.transform.InverseTransformVector(Vector3.up * (size.y * 0.5f + settings.SurfaceMargin));
            Vector2 half = new Vector2(Mathf.Abs(localRight.x) + Mathf.Abs(localUp.x),
                Mathf.Abs(localRight.y) + Mathf.Abs(localUp.y));
            if (!FitsWallRectangle(wall.PlaneRect.Value, wall.PlaneBoundary2D, (Vector2)planeCenter, half) ||
                IntersectsOpening(room, wall, center, size))
                return false;

            Vector3 root = point + front * (settings.WallBackDepth + settings.WallGap);
            return TrySpatialZone(room, root, rotation, PuzzlePlacement.Wall, wall, false, existing, ignore, out zone);
        }

        public static bool FitsWallRectangle(Rect bounds, IReadOnlyList<Vector2> outline, Vector2 center, Vector2 half)
        {
            Vector2 min = center - half;
            Vector2 max = center + half;
            if (min.x < bounds.xMin || min.y < bounds.yMin || max.x > bounds.xMax || max.y > bounds.yMax)
                return false;
            if (outline == null || outline.Count < 3)
                return true;

            var corners = new[] { min, new Vector2(min.x, max.y), max, new Vector2(max.x, min.y) };
            foreach (var corner in corners)
                if (!InPolygon(corner, outline))
                    return false;

            // Выемка контура может пересечь прямоугольник между его углами.
            var footprint = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 a = outline[i];
                Vector2 b = outline[(i + 1) % outline.Count];
                if (SegmentEntersRectangle(a, b, footprint))
                    return false;
            }
            return true;
        }

        private static bool SegmentEntersRectangle(Vector2 a, Vector2 b, Rect rect)
        {
            const float edgeTolerance = 0.0001f;
            float enter = 0f;
            float exit = 1f;
            for (int axis = 0; axis < 2; axis++)
            {
                float min = rect.min[axis] + edgeTolerance;
                float max = rect.max[axis] - edgeTolerance;
                float delta = b[axis] - a[axis];
                if (Mathf.Abs(delta) < edgeTolerance)
                {
                    if (a[axis] <= min || a[axis] >= max)
                        return false;
                    continue;
                }

                float first = (min - a[axis]) / delta;
                float second = (max - a[axis]) / delta;
                enter = Mathf.Max(enter, Mathf.Min(first, second));
                exit = Mathf.Min(exit, Mathf.Max(first, second));
                if (enter >= exit)
                    return false;
            }
            return true;
        }

        private bool IntersectsOpening(MRUKRoom room, MRUKAnchor wall, Vector3 center, Vector3 size)
        {
            Vector3 wallNormal = wall.transform.forward;
            foreach (var anchor in room.Anchors)
            {
                if (anchor == null || !anchor.HasAnyLabel(Label.DOOR_FRAME | Label.WINDOW_FRAME) ||
                    !anchor.PlaneRect.HasValue || Mathf.Abs(Vector3.Dot(anchor.transform.forward, wallNormal)) < 0.8f)
                    continue;

                Rect opening = anchor.PlaneRect.Value;
                Vector3 localCenter = anchor.transform.InverseTransformPoint(center);
                if (Mathf.Abs(localCenter.z) > 0.20f)
                    continue;

                float halfWidth = anchor.transform.InverseTransformVector(wall.transform.right * (size.x * 0.5f)).magnitude;
                float halfHeight = anchor.transform.InverseTransformVector(Vector3.up * (size.y * 0.5f)).magnitude;
                float margin = settings.SurfaceMargin;
                var footprint = Rect.MinMaxRect(localCenter.x - halfWidth - margin,
                    localCenter.y - halfHeight - margin,
                    localCenter.x + halfWidth + margin,
                    localCenter.y + halfHeight + margin);
                if (opening.Overlaps(footprint))
                    return true;
            }
            return false;
        }

        private bool IsNearDoor(MRUKRoom room, Vector3 point, float radius)
        {
            foreach (var anchor in room.Anchors)
            {
                if (anchor == null || !anchor.HasAnyLabel(Label.DOOR_FRAME) || !anchor.PlaneRect.HasValue)
                    continue;

                Vector3 local = anchor.transform.InverseTransformPoint(point);
                Rect door = anchor.PlaneRect.Value;
                float width = radius / Mathf.Max(0.001f, anchor.transform.TransformVector(Vector3.right).magnitude);
                float depth = (radius + settings.DoorClearance) /
                    Mathf.Max(0.001f, anchor.transform.TransformVector(Vector3.forward).magnitude);
                if (Mathf.Abs(local.z) < depth && local.x > door.xMin - width && local.x < door.xMax + width)
                    return true;
            }
            return false;
        }

        private static readonly float[] roomOffsets = { 0f, 0.35f, -0.35f, 0.65f, -0.65f, 0.83f, -0.83f };

        private bool TryFindOpenZone(MRUKRoom room, Transform head, PuzzlePlacement placement,
            IReadOnlyList<RoomZone> existing, out RoomZone zone)
        {
            Bounds bounds = room.GetRoomBounds();
            Vector3 center = bounds.center;
            Vector3 eyeForward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (eyeForward != Vector3.zero)
            {
                foreach (float angle in forwardAngles)
                foreach (float reach in forwardDistances)
                {
                    Vector3 forward = Quaternion.AngleAxis(angle, Vector3.up) * eyeForward;
                    Vector3 point = head.position + forward * (settings.FallbackDistance * reach);
                    point.y = OpenZoneHeight(room, point, placement);
                    if (TrySpatialZone(room, point, Quaternion.LookRotation(-forward), placement, null, placement == PuzzlePlacement.Surface,
                        existing, -1, out zone))
                        return true;
                }
            }

            foreach (float x in roomOffsets)
            foreach (float z in roomOffsets)
            {
                Vector3 point = new Vector3(center.x + x * bounds.extents.x, 0f, center.z + z * bounds.extents.z);
                point.y = OpenZoneHeight(room, point, placement);
                Vector3 preferred = Vector3.ProjectOnPlane(head.position - point, Vector3.up).normalized;
                Quaternion basis = preferred == Vector3.zero ? Quaternion.identity : Quaternion.LookRotation(preferred);
                foreach (var direction in directions)
                {
                    Quaternion rotation = Quaternion.LookRotation(basis * direction);
                    if (TrySpatialZone(room, point, rotation, placement, null, placement != PuzzlePlacement.FreeSpace,
                        existing, -1, out zone))
                        return true;
                }
            }

            zone = default;
            return false;
        }

        private float OpenZoneHeight(MRUKRoom room, Vector3 point, PuzzlePlacement placement)
        {
            float preferred = settings.PreferredRootHeight(placement, EyeAt(room, point), SizeFor(placement).y);
            if (placement != PuzzlePlacement.Surface)
                return preferred;
            float floor = FloorAt(room, point);
            return Mathf.Clamp(preferred, floor + settings.MinHeight, floor + settings.MaxHeight);
        }

        private bool TryAdjustSpatial(MRUKRoom room, List<RoomZone> zones, int index, RoomZone old, Vector3 point)
        {
            RoomZone updated;
            if (old.Placement == PuzzlePlacement.Wall && old.Support != null)
            {
                point -= old.Rotation * Vector3.forward * (settings.WallBackDepth + settings.WallGap);
                if (!TryWallAt(room, old.Support, point, old.Rotation, zones, index, out updated))
                    return false;
            }
            else if (!TrySpatialZone(room, point, old.Rotation, old.Placement, null, old.IsFallback, zones, index, out updated))
                return false;

            zones[index] = updated;
            return true;
        }

        private bool TrySpatialZone(MRUKRoom room, Vector3 root, Quaternion rotation, PuzzlePlacement placement,
            MRUKAnchor wall, bool fallback, IReadOnlyList<RoomZone> existing, int ignore, out RoomZone zone)
        {
            zone = default;
            Vector3 size = SizeFor(placement);
            float width = Mathf.Max(size.x, size.z);
            Vector3 front = rotation * Vector3.forward;
            float depthCenter = placement == PuzzlePlacement.Wall ? size.z * 0.5f - settings.WallBackDepth : 0f;
            Vector3 center = root + Vector3.up * (size.y * 0.5f - 0.01f) + front * depthCenter;
            Vector3 half = new Vector3(size.x * 0.5f, size.y * 0.5f + 0.01f, size.z * 0.5f);
            bool obstructed = fallback ? !FitsStand(room, root, size, rotation) :
                wall == null && OverFurniture(room, root, size, rotation);
            if (!settings.FitsWorkingHeight(EyeAt(room, root), root.y + settings.WorkingEdgeHeight, root.y + size.y) ||
                !IsSpaced(root, existing, ignore, width) || IsNearDoor(room, root, width * 0.5f) ||
                obstructed ||
                !Clear(room, center, half, rotation, wall) ||
                !TryStandingApproach(room, root, rotation, size, depthCenter, wall, null, out Vector3 feet))
                return false;

            zone = new RoomZone(wall, root, rotation, fallback, placement: placement, approach: feet,
                wallBackDepth: placement == PuzzlePlacement.Wall ? settings.WallBackDepth : 0f);
            return true;
        }

        private bool FitsStand(MRUKRoom room, Vector3 root, Vector3 size, Quaternion rotation)
        {
            float floorY = FloorAt(room, root);
            float height = root.y - floorY;
            if (height < settings.MinHeight || height > settings.MaxHeight ||
                OverFurniture(room, root, size, rotation))
                return false;

            var floor = PrimaryFloor(room);
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var point = root + rotation * new Vector3(x * size.x * .5f, 0f, z * size.z * .5f);
                point.y = FloorAt(room, point);
                if (Mathf.Abs(point.y - floorY) > .012f)
                    return false;
                Vector2 local = floor.transform.InverseTransformPoint(point);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }

            var outline = GetFloorOutline(floor);
            if (outline.Length < 3 || !FitsWallRectangle(floor.PlaneRect ?? Rect.MinMaxRect(min.x, min.y, max.x, max.y),
                    outline, (min + max) * .5f, (max - min) * .5f))
                return false;

            // Оставляем допуск для контакта ножки с коллайдером пола.
            const float floorContact = .025f;
            float clearHeight = height + size.y - floorContact;
            var center = new Vector3(root.x, floorY + floorContact + clearHeight * .5f, root.z);
            return Clear(room, center, new Vector3(size.x, clearHeight, size.z) * .5f, rotation, floor);
        }

        private bool OverFurniture(MRUKRoom room, Vector3 root, Vector3 size, Quaternion rotation)
        {
            var half = size * .5f + Vector3.one * settings.SurfaceMargin;
            foreach (var shape in localObjects)
            {
                var plane = new Vector3(root.x, shape.Center.y, root.z);
                if (shape.Intersects(plane, new Vector3(half.x, .04f, half.z), rotation))
                    return true;
            }
            foreach (var anchor in room.Anchors)
            {
                if (anchor == null || !anchor.VolumeBounds.HasValue ||
                    anchor.HasAnyLabel(Label.FLOOR | Label.CEILING | Label.WALL_FACE | Label.INNER_WALL_FACE | Label.GLOBAL_MESH))
                    continue;
                if (OverlapsFootprint(anchor.VolumeBounds.Value, anchor.transform.localToWorldMatrix, root, half, rotation))
                    return true;
            }
            return false;
        }

        public static bool OverlapsFootprint(Bounds furniture, Matrix4x4 furniturePose,
            Vector3 center, Vector3 half, Quaternion rotation)
        {
            Matrix4x4 worldToLocal = furniturePose.inverse;
            Vector3 up = furniturePose.transpose.MultiplyVector(Vector3.up);
            int vertical = Mathf.Abs(up.x) >= Mathf.Abs(up.y) ? 0 : 1;
            if (Mathf.Abs(up.z) > Mathf.Abs(up[vertical])) vertical = 2;
            var footprint = new Bounds(worldToLocal.MultiplyPoint3x4(center), Vector3.zero);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                footprint.Encapsulate(worldToLocal.MultiplyPoint3x4(center + rotation * new Vector3(x * half.x, 0, z * half.z)));
            Vector3 minimum = footprint.min;
            Vector3 maximum = footprint.max;
            minimum[vertical] = furniture.min[vertical];
            maximum[vertical] = furniture.max[vertical];
            footprint.SetMinMax(minimum, maximum);
            return furniture.Intersects(footprint);
        }

        private bool TryStandingApproach(MRUKRoom room, Vector3 root, Quaternion rotation, Vector3 size,
            float depthCenter, MRUKAnchor support, RoomLocalShape localSupport, out Vector3 feet, bool allowSideSteps = false)
        {
            feet = default;
            Vector3 front = rotation * Vector3.forward;
            float distance = size.z * 0.5f + depthCenter + settings.ApproachDepth * 0.5f + 0.045f;
            float edgeDistance = (size.z + settings.ApproachDepth) * .5f + settings.SurfaceMargin + .015f;
            bool checkEdge = allowSideSteps && edgeDistance > distance && edgeDistance < distance + .1f;
            float bodyHeight = Mathf.Max(settings.ApproachHeight, standingEyeHeight.Value + 0.08f);
            var standHalf = new Vector3(settings.ApproachWidth * 0.5f, bodyHeight * 0.5f, settings.ApproachDepth * 0.5f);
            int first = checkEdge && edgeDistance <= settings.MaximumReach ? -1 : 0;
            for (int i = first; distance + i * .10f <= settings.MaximumReach; i++)
            {
                float current = i < 0 ? edgeDistance : distance + i * .10f;
                Vector3 ground = root + front * current;
                ground.y = FloorAt(room, ground);
                if (!WithinBoundary(ground, boundary)) continue;
                if (nearPlayer && Vector3.ProjectOnPlane(ground - player, Vector3.up).sqrMagnitude > 1f) continue;
                if (IsNearDoor(room, ground, settings.ApproachWidth * 0.5f) ||
                    !Clear(room, ground + Vector3.up * (standHalf.y + 0.07f), standHalf, rotation, null))
                    continue;
                Vector3 shoulder = ground - front * settings.ShoulderForward +
                    Vector3.up * (standingEyeHeight.Value - settings.ShoulderBelowEyes);
                if (!CanReachWorkArea(room, root, rotation, size, depthCenter, shoulder, support, localSupport))
                {
                    if (!allowSideSteps || !CanStepAlongSurface(room, root, rotation, size, shoulder,
                        ground, standHalf, support, localSupport))
                        continue;
                }

                feet = ground;
                return true;
            }
            return false;
        }

        private bool CanStepAlongSurface(MRUKRoom room, Vector3 root, Quaternion rotation, Vector3 size,
            Vector3 shoulder, Vector3 ground, Vector3 standHalf, MRUKAnchor support, RoomLocalShape localSupport)
        {
            // Весь проход вдоль кромки должен быть свободен, включая место между стойками.
            float step = size.x * 0.25f;
            standHalf.x += step;
            if (IsNearDoor(room, ground, standHalf.x) ||
                !Clear(room, ground + Vector3.up * (standHalf.y + 0.07f), standHalf, rotation, null))
                return false;

            Vector3 halfSize = size;
            halfSize.x *= 0.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 shift = rotation * Vector3.right * (side * step);
                Vector3 position = ground + shift;
                float floor = FloorAt(room, position);
                if (!WithinBoundary(position, boundary) || Mathf.Abs(floor - ground.y) > 0.01f ||
                    !CanReachWorkArea(room, root + shift, rotation, halfSize, 0,
                        shoulder + shift + Vector3.up * (floor - ground.y), support, localSupport))
                    return false;
            }
            return true;
        }

        private bool CanReachWorkArea(MRUKRoom room, Vector3 root, Quaternion rotation, Vector3 size, float depthCenter,
            Vector3 shoulder, MRUKAnchor support, RoomLocalShape localSupport)
        {
            float clearance = settings.HandClearance;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            for (int y = 0; y <= 1; y++)
            {
                float height = y == 0 ? settings.WorkingEdgeHeight : size.y;
                Vector3 target = root + rotation * new Vector3(size.x * 0.5f * x, height, depthCenter + size.z * 0.5f * z);
                if (!settings.CanReach(shoulder, target))
                    return false;
                Vector3 path = target - shoulder;
                if (path.sqrMagnitude < 0.0001f)
                    continue;
                if (!Clear(room, (target + shoulder) * 0.5f, new Vector3(clearance, clearance, path.magnitude * 0.5f),
                    Quaternion.LookRotation(path), support, localSupport))
                    return false;
            }
            return true;
        }
    }
}
