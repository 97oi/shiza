using System;
using System.Collections.Generic;
using System.Linq;
using Meta.XR.MRUtilityKit;
using UnityEngine;
using Label = Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels;

namespace Schizophasia
{
    public readonly struct RoomZone
    {
        public readonly MRUKAnchor Support;
        public readonly Vector3 Center;
        public readonly Quaternion Rotation;
        public readonly bool IsFallback;
        public readonly RoomLocalShape LocalSupport;
        public readonly bool IsManual;
        public readonly PuzzlePlacement Placement;
        public readonly Vector3 Approach;
        public readonly float WallBackDepth;

        public RoomZone(MRUKAnchor support, Vector3 center, Quaternion rotation, bool fallback = false,
            RoomLocalShape localSupport = null, bool manual = false, PuzzlePlacement placement = PuzzlePlacement.Surface,
            Vector3 approach = default, float wallBackDepth = 0f)
        {
            Support = support;
            Center = center;
            Rotation = rotation;
            IsFallback = fallback;
            LocalSupport = localSupport;
            IsManual = manual;
            Placement = placement;
            Approach = approach;
            WallBackDepth = wallBackDepth;
        }
    }

    public sealed class RoomPlan
    {
        public Guid RoomId { get; }
        public MRUKRoom Room { get; }
        private readonly RoomZone[] slots;
        public IReadOnlyList<RoomZone> Puzzles { get; }

        internal void MoveSlot(int index, RoomZone zone) => slots[index] = zone;
        public IReadOnlyList<RoomZone> Horror { get; }
        public IReadOnlyList<RoomSurfaceSnapshot> Surfaces { get; }
        public IReadOnlyList<RoomLocalShape> LocalObjects { get; }
        public IReadOnlyList<Vector2> FloorOutline => Array.AsReadOnly(outline);
        public IEnumerable<RoomSurfaceSnapshot> StainSurfaces => Surfaces.Where(s =>
            (s.Labels & (Label.WALL_FACE | Label.INNER_WALL_FACE | Label.TABLE | Label.STORAGE | Label.COUCH | Label.BED)) != 0
            || s.LocalKind.HasValue && s.LocalKind != RoomObjectKind.Obstacle);
        public IEnumerable<RoomSurfaceSnapshot> SilhouetteReferences => Surfaces.Where(s =>
            (s.Labels & (Label.DOOR_FRAME | Label.WALL_FACE | Label.INNER_WALL_FACE)) != 0 || s.LocalVolume.HasValue);
        public IEnumerable<RoomSurfaceSnapshot> InsectSurfaces => Surfaces.Where(s =>
            (s.Labels & (Label.FLOOR | Label.WALL_FACE | Label.INNER_WALL_FACE)) != 0 || s.LocalVolume.HasValue);
        public Bounds RoomBounds { get; }
        private readonly Vector2[] outline;
        private readonly Transform floorSpace;

        public RoomPlan(MRUKRoom room, IEnumerable<RoomZone> puzzles, IEnumerable<RoomZone> horror, IEnumerable<RoomLocalShape> localObjects = null)
        {
            RoomId = room.Anchor.Uuid;
            Room = room;
            RoomBounds = room.GetRoomBounds();
            slots = puzzles.ToArray();
            Puzzles = Array.AsReadOnly(slots);
            Horror = Array.AsReadOnly(horror.ToArray());
            LocalObjects = Array.AsReadOnly((localObjects ?? Array.Empty<RoomLocalShape>()).ToArray());
            Surfaces = Array.AsReadOnly(room.Anchors.Where(a => a != null &&
                    !a.HasAnyLabel(Label.GLOBAL_MESH) && (a.PlaneRect.HasValue || a.VolumeBounds.HasValue)
                    && !LocalObjects.Any(s => s.Source == a))
                .Select(a => new RoomSurfaceSnapshot(a))
                .Concat(LocalObjects.Select(x => new RoomSurfaceSnapshot(x))).ToArray());
            MRUKAnchor floor = RoomPlacement.PrimaryFloor(room);
            floorSpace = floor.transform;
            // Контур остаётся в плоскости якоря при обновлении его позы.
            outline = RoomPlacement.GetFloorOutline(floor);
        }

        public bool ContainsHead(Vector3 head)
        {
            if (Room == null || Room.Anchor.Uuid != RoomId || floorSpace == null)
                return false;
            // Вертикальная проекция исключает влияние роста при наклонном якоре пола.
            Vector3 normal = floorSpace.forward;
            if (Mathf.Abs(normal.y) < 0.01f)
                return false;
            float height = Vector3.Dot(normal, head - floorSpace.position) / normal.y;
            Vector3 local = floorSpace.InverseTransformPoint(head - Vector3.up * height);
            return RoomPlacement.InPolygon(new Vector2(local.x, local.y), outline);
        }
    }

    public sealed partial class RoomPlacement
    {
        private readonly RoomPlacementSettings settings;
        private readonly Transform rig;
        private IReadOnlyList<RoomLocalShape> localObjects = Array.Empty<RoomLocalShape>();
        private IReadOnlyList<RoomZone> manualZones = Array.Empty<RoomZone>();
        private HashSet<Guid> localExcluded = new HashSet<Guid>();
        private readonly Collider[] overlaps = new Collider[96];
        private static readonly float[] surfaceOffsets = { 0f, -1f, 1f };
        private static readonly Vector3[] directions = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        private float? standingEyeHeight;

        public RoomPlacement(RoomPlacementSettings settings, Transform rig)
        {
            this.settings = settings;
            this.rig = rig;
        }

        public void SetLocal(IReadOnlyList<RoomLocalShape> objects, IReadOnlyList<RoomZone> zones, HashSet<Guid> excluded = null)
        {
            localExcluded = excluded ?? new HashSet<Guid>();
            localObjects = objects;
            manualZones = zones;
        }

        public List<RoomZone> BuildPuzzles(MRUKRoom room, Transform head, HashSet<MRUKAnchor> excluded)
        {
            if (!CaptureStandingHeight(room, head.position))
                return new List<RoomZone>();

            ReadBoundary(head);
            nearPlayer = true;
            var zones = BuildPlacementOrder(room, head, excluded, surfaceFirst: true);
            nearPlayer = false;
            if (CoversAllPlacements(zones))
                return zones;
            zones = BuildPlacementOrder(room, head, excluded, surfaceFirst: true);
            if (CoversAllPlacements(zones))
                return zones;
            var alternative = BuildPlacementOrder(room, head, excluded, surfaceFirst: false);
            return alternative.Count > zones.Count ? alternative : zones;
        }

        private List<RoomZone> BuildPlacementOrder(MRUKRoom room, Transform head, HashSet<MRUKAnchor> excluded,
            bool surfaceFirst)
        {
            var zones = new List<RoomZone>();
            if (surfaceFirst)
                AppendSurfaces(room, head.position, excluded, zones);
            if (TryFindWall(room, head.position, excluded, zones, out var wall))
                zones.Add(wall);
            if (!surfaceFirst)
                AppendSurfaces(room, head.position, excluded, zones);
            if (TryFindOpenZone(room, head, PuzzlePlacement.FreeSpace, zones, out var freeSpace))
                zones.Add(freeSpace);
            if (!HasPlacement(zones, PuzzlePlacement.Surface) &&
                TryFindOpenZone(room, head, PuzzlePlacement.Surface, zones, out var surfaceFallback))
                zones.Add(surfaceFallback);
            return zones;
        }

        public void ResetStandingHeight() => standingEyeHeight = null;

        public bool CaptureStandingHeight(MRUKRoom room, Vector3 head)
        {
            if (standingEyeHeight.HasValue)
                return true;
            if (PrimaryFloor(room) == null)
                return false;
            float measured = head.y - FloorAt(room, head);
            if (!(measured >= settings.ValidStandingEyeHeight))
                return false;
            standingEyeHeight = measured;
            return true;
        }

        internal static MRUKAnchor PrimaryFloor(MRUKRoom room)
        {
            if (room == null || room.FloorAnchors.Count == 0)
                return null;
            return room.FloorAnchors[0];
        }

        private static float FloorAt(MRUKRoom room, Vector3 position)
        {
            var floor = PrimaryFloor(room).transform;
            return RoomPlacementSettings.FloorHeightAt(floor.position, floor.forward, position);
        }

        private float EyeAt(MRUKRoom room, Vector3 position) => FloorAt(room, position) + standingEyeHeight.Value;

        public static bool CoversAllPlacements(IReadOnlyList<RoomZone> zones)
        {
            return HasPlacement(zones, PuzzlePlacement.Wall) &&
                HasPlacement(zones, PuzzlePlacement.Surface) &&
                HasPlacement(zones, PuzzlePlacement.FreeSpace);
        }

        private static bool HasPlacement(IReadOnlyList<RoomZone> zones, PuzzlePlacement placement)
        {
            foreach (var zone in zones)
                if (zone.Placement == placement)
                    return true;
            return false;
        }

        private void AppendSurfaces(MRUKRoom room, Vector3 head, HashSet<MRUKAnchor> excluded, List<RoomZone> zones)
        {
            foreach (var manual in manualZones)
            {
                if (manual.Support != null && excluded.Contains(manual.Support))
                    continue;
                if (TryManual(room, manual.Center, head, manual.Support, manual.LocalSupport,
                    manual.Rotation.eulerAngles.y, zones, out var validated))
                {
                    zones.Add(validated);
                    return;
                }
            }

            foreach (var shape in localObjects.OrderBy(s => s.Kind))
            {
                if (!IsWorkSurface(shape) || localExcluded.Contains(shape.Id) ||
                    shape.Source != null && excluded.Contains(shape.Source))
                    continue;
                var surface = LocalTop(shape);
                if (TrySurfacePositions(room, shape.Source, shape, surface, head, zones, out var adjusted))
                {
                    zones.Add(adjusted);
                    return;
                }
            }

            var tables = room.Anchors.Where(a => a != null && !excluded.Contains(a) && IsSurface(a) &&
                    !localObjects.Any(s => s.Source == a))
                .OrderBy(a => a.HasAnyLabel(Label.TABLE) ? 0 : 1)
                .ThenBy(a => (a.transform.position - head).sqrMagnitude);
            foreach (var anchor in tables)
            {
                if (!TrySurface(anchor, out var surface))
                    continue;
                if (TrySurfacePositions(room, anchor, null, surface, head, zones, out var zone))
                {
                    zones.Add(zone);
                    return;
                }
            }
        }

        private bool TrySurfacePositions(MRUKRoom room, MRUKAnchor anchor, RoomLocalShape local,
            Surface surface, Vector3 head, IReadOnlyList<RoomZone> existing, out RoomZone zone)
        {
            float padding = SurfaceWidth * .5f + settings.SurfaceMargin;
            Vector3 right = surface.Right * Mathf.Max(0, surface.HalfWidth - padding);
            Vector3 forward = surface.Forward * Mathf.Max(0, surface.HalfDepth - padding);
            foreach (float x in surfaceOffsets)
            foreach (float z in surfaceOffsets)
                if (TryZone(room, anchor, surface.Center + right * x + forward * z, head, surface,
                    existing, -1, false, out zone, local))
                    return true;
            zone = default;
            return false;
        }

        public List<RoomZone> BuildHorror(MRUKRoom room, Vector3 head, IReadOnlyList<RoomZone> puzzles, HashSet<MRUKAnchor> excluded)
        {
            var zones = new List<RoomZone>();
            var center = room.GetRoomBounds().center;
            var anchors = room.Anchors.Where(a => a != null && !excluded.Contains(a)
                    && a.HasAnyLabel(Label.DOOR_FRAME | Label.WALL_FACE | Label.INNER_WALL_FACE))
                .OrderBy(a => a.HasAnyLabel(Label.DOOR_FRAME) ? 0 : 1);
            foreach (var anchor in anchors)
            {
                if (!anchor.PlaneRect.HasValue || anchor.PlaneRect.Value.width < 0.3f)
                    continue;

                var rect = anchor.PlaneRect.Value;
                var point = anchor.transform.TransformPoint(new Vector3(rect.center.x, rect.center.y, 0));
                var inward = Vector3.ProjectOnPlane(center - point, Vector3.up).normalized;
                point += inward * 0.22f;
                if (inward == Vector3.zero || !room.IsPositionInRoom(point) ||
                    Vector3.Distance(head, point) < settings.HorrorMinDistance ||
                    puzzles.Any(z => Vector3.Distance(z.Center, point) < settings.ApproachDepth + settings.PuzzleWidth))
                    continue;

                zones.Add(new RoomZone(anchor, point, Quaternion.LookRotation(inward)));
                if (zones.Count == 2)
                    break;
            }

            var floorAnchor = PrimaryFloor(room);
            var floor = PlanePoints(floorAnchor);
            for (int i = 0; i < floor.Length; i++)
            {
                var edge = (floor[i] + floor[(i + 1) % floor.Length]) * 0.5f;
                var inward = Vector3.ProjectOnPlane(center - edge, Vector3.up).normalized;
                var point = edge + inward * 0.30f + Vector3.up * 0.04f;
                if (inward == Vector3.zero || Vector3.Distance(head, point) < settings.HorrorMinDistance ||
                    puzzles.Any(z => Vector3.ProjectOnPlane(z.Center - point, Vector3.up).magnitude < 0.85f) ||
                    !Clear(room, point + Vector3.up * 0.10f, new Vector3(0.16f, 0.09f, 0.16f),
                        Quaternion.identity, floorAnchor))
                    continue;

                zones.Add(new RoomZone(floorAnchor, point, Quaternion.LookRotation(inward)));
                break;
            }
            return zones;
        }

        public bool TryAdjust(MRUKRoom room, Vector3 head, List<RoomZone> zones, int index, float direction)
        {
            if (index < 0 || index >= zones.Count)
                return false;

            var old = zones[index];
            var point = old.Center + old.Rotation * Vector3.right * (settings.ManualStep * direction);
            if (old.IsManual)
            {
                var other = zones.Where((_, i) => i != index).ToArray();
                if (!TryManual(room, point, head, old.Support, old.LocalSupport, old.Rotation.eulerAngles.y,
                    other, out var manual)) return false;
                zones[index] = manual;
                return true;
            }
            if (old.Placement != PuzzlePlacement.Surface || old.IsFallback)
                return TryAdjustSpatial(room, zones, index, old, point);
            Surface surface = old.LocalSupport == null ? default : LocalTop(old.LocalSupport);
            if (!old.IsFallback && old.LocalSupport == null && !TrySurface(old.Support, out surface))
                return false;

            if (!TryZone(room, old.Support, point, head, surface, zones, index, old.IsFallback, out var changed,
                old.LocalSupport, old.Rotation))
                return false;
            zones[index] = changed;
            return true;
        }

        private static Surface LocalTop(RoomLocalShape shape) =>
            new Surface(shape.Center + Vector3.up * shape.Size.y * 0.5f,
                shape.Rotation * Vector3.right, shape.Rotation * Vector3.forward, shape.Size.x * 0.5f, shape.Size.z * 0.5f);

        public bool TryManual(MRUKRoom room, Vector3 point, Vector3 head, MRUKAnchor support,
            RoomLocalShape local, float yaw, IReadOnlyList<RoomZone> existing, out RoomZone zone)
        {
            zone = default;
            if (!CaptureStandingHeight(room, head))
                return false;
            if (local != null && (!localObjects.Contains(local) || !IsWorkSurface(local) || localExcluded.Contains(local.Id)))
                return false;
            Surface surface = local == null ? default : LocalTop(local);
            bool free = support == null && local == null;
            if (local == null && support != null && (!IsSurface(support) || !TrySurface(support, out surface)))
                return false;

            if (!free)
            {
                point.y = surface.HeightAt(point);
            }

            if (free)
                point.y = OpenZoneHeight(room, point, PuzzlePlacement.Surface);
            if (!TryZone(room, support, point, head, surface, existing, -1, free, out var candidate, local,
                Quaternion.Euler(0, yaw, 0)))
                return false;

            zone = new RoomZone(support, candidate.Center, candidate.Rotation, free, local, true,
                approach: candidate.Approach);
            return true;
        }

        private bool TryZone(MRUKRoom room, MRUKAnchor support, Vector3 point, Vector3 head, Surface surface,
            IReadOnlyList<RoomZone> existing, int ignore, bool fallback, out RoomZone zone,
            RoomLocalShape localSupport = null, Quaternion? fixedRotation = null)
        {
            zone = default;
            if (!fallback && (localSupport != null ? !IsWorkSurface(localSupport) : !IsSurface(support)))
                return false;
            if (!CaptureStandingHeight(room, head))
                return false;
            if (!fallback)
                point.y = surface.HeightAt(point);
            float height = point.y - FloorAt(room, point);
            float eye = EyeAt(room, point);
            Vector3 size = settings.SurfaceSize;
            if (height < settings.MinHeight || height > settings.MaxHeight ||
                !settings.FitsWorkingHeight(eye, point.y + settings.WorkingEdgeHeight, point.y + size.y) ||
                !IsSpaced(point, existing, ignore, SurfaceWidth) || IsNearDoor(room, point, SurfaceWidth * 0.5f))
                return false;

            var preferred = Vector3.ProjectOnPlane(head - point, Vector3.up).normalized;
            var basis = preferred == Vector3.zero ? Quaternion.identity : Quaternion.LookRotation(preferred);
            Vector3 alongEdge = Vector3.ProjectOnPlane(surface.Forward, Vector3.up).normalized;
            Quaternion edgeBasis = alongEdge == Vector3.zero ? basis : Quaternion.LookRotation(alongEdge);
            int orientationPasses = fallback || fixedRotation.HasValue ? 1 : 2;
            for (int pass = 0; pass < orientationPasses; pass++)
            foreach (var direction in directions)
            {
                var rotation = fixedRotation ?? (pass == 0 ? basis : edgeBasis) * Quaternion.LookRotation(direction);
                var half = size * 0.5f;
                var center = point + Vector3.up * (half.y + 0.014f);
                bool fits = fallback ? FitsStand(room, point, size, rotation)
                    : surface.Fits(point, size, rotation, settings.SurfaceMargin);
                if (fits && Clear(room, center, half, rotation, support, localSupport) &&
                    TryStandingApproach(room, point, rotation, size, 0f, support, localSupport, out Vector3 feet, allowSideSteps: !fallback))
                {
                    zone = new RoomZone(support, point, rotation, fallback, localSupport, approach: feet);
                    return true;
                }
                if (fixedRotation.HasValue)
                    break;
            }
            return false;
        }

        private float SurfaceWidth => Mathf.Max(settings.PuzzleWidth, settings.SurfaceSize.x, settings.SurfaceSize.z);

        private bool IsSpaced(Vector3 point, IReadOnlyList<RoomZone> zones, int ignore, float width)
        {
            for (int i = 0; i < zones.Count; i++)
            {
                if (i == ignore)
                    continue;
                Vector3 size = SizeFor(zones[i].Placement);
                float distance = (width + Mathf.Max(size.x, size.z)) * 0.5f + settings.Gap;
                if (Vector3.ProjectOnPlane(point - zones[i].Center, Vector3.up).sqrMagnitude < distance * distance)
                    return false;
            }
            return true;
        }

        private bool Clear(MRUKRoom room, Vector3 center, Vector3 half, Quaternion rotation, MRUKAnchor support, RoomLocalShape localSupport = null)
        {
            foreach (var shape in localObjects)
                if (shape != localSupport && shape.Intersects(center, half, rotation))
                    return false;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var corner = center + rotation * new Vector3(x * half.x, y * half.y, z * half.z);
                if (!room.IsPositionInRoom(corner))
                    return false;
            }

            int count = Physics.OverlapBoxNonAlloc(center, half, overlaps, rotation,
                settings.ObstacleMask, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length)
                return false;
            for (int i = 0; i < count; i++)
            {
                var hit = overlaps[i].transform;
                if (movingRoot && (hit.IsChildOf(movingRoot) || hit.GetComponentInParent<BeltJournal>() != null))
                    continue;
                if (hit.GetComponent<RoomManualCollider>() != null || hit.GetComponentInParent<RoomTablet>() != null || rig != null && hit.IsChildOf(rig) || support != null && hit.IsChildOf(support.transform))
                    continue;
                return false;
            }

            // Объёмы сцены дополняют коллайдеры в процессе загрузки.
            foreach (var anchor in room.Anchors)
            {
                if (anchor == null || anchor == support || !anchor.VolumeBounds.HasValue)
                    continue;
                var localBox = new Bounds(anchor.transform.InverseTransformPoint(center), Vector3.zero);
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                    localBox.Encapsulate(anchor.transform.InverseTransformPoint(
                        center + rotation * Vector3.Scale(half, new Vector3(x, y, z))));
                if (anchor.VolumeBounds.Value.Intersects(localBox))
                    return false;
            }
            return true;
        }

        public static bool IsSurface(MRUKAnchor anchor) => anchor != null && IsWorkSurfaceLabel(anchor.Label);

        public static bool IsWorkSurfaceLabel(Label labels) =>
            (labels & (Label.TABLE | Label.STORAGE)) != 0 &&
            (labels & (Label.BED | Label.COUCH | Label.FLOOR | Label.CEILING)) == 0;

        public static bool IsWorkSurface(RoomLocalShape shape)
        {
            if (shape == null || shape.Kind != RoomObjectKind.Table && shape.Kind != RoomObjectKind.Storage)
                return false;
            return shape.Source == null || IsSurface(shape.Source);
        }

        private readonly struct Surface
        {
            public readonly Vector3 Center;
            public readonly Vector3 Right;
            public readonly Vector3 Forward;
            public readonly float HalfWidth;
            public readonly float HalfDepth;
            private readonly MRUKAnchor plane;

            public Surface(Vector3 center, Vector3 right, Vector3 forward, float width, float depth, MRUKAnchor plane = null)
            {
                Center = center;
                Right = right;
                Forward = forward;
                HalfWidth = width;
                HalfDepth = depth;
                this.plane = plane;
            }

            public float HeightAt(Vector3 point) =>
                RoomPlacementSettings.FloorHeightAt(Center, Vector3.Cross(Forward, Right), point);

            public bool Fits(Vector3 point, Vector3 size, Quaternion orientation, float margin)
            {
                float halfX = size.x * .5f + margin;
                float halfZ = size.z * .5f + margin;
                Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
                Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    var corner = point + orientation * new Vector3(x * halfX, 0, z * halfZ);
                    if (Mathf.Abs(HeightAt(corner) - point.y) > 0.012f)
                        return false;
                    var delta = corner - Center;
                    if (Mathf.Abs(Vector3.Dot(delta, Right)) > HalfWidth ||
                        Mathf.Abs(Vector3.Dot(delta, Forward)) > HalfDepth)
                        return false;
                    if (plane != null && plane.PlaneBoundary2D.Count >= 3)
                    {
                        Vector2 local = plane.transform.InverseTransformPoint(corner);
                        min = Vector2.Min(min, local);
                        max = Vector2.Max(max, local);
                    }
                }
                return plane == null || plane.PlaneBoundary2D.Count < 3 ||
                    FitsWallRectangle(plane.PlaneRect.Value, plane.PlaneBoundary2D, (min + max) * .5f, (max - min) * .5f);
            }
        }

        private static bool TrySurface(MRUKAnchor anchor, out Surface surface)
        {
            var t = anchor.transform;
            if (anchor.PlaneRect.HasValue && Mathf.Abs(Vector3.Dot(t.forward, Vector3.up)) >= 0.94f)
            {
                var rect = anchor.PlaneRect.Value;
                surface = new Surface(t.TransformPoint(rect.center), t.right, t.up,
                    t.TransformVector(Vector3.right * rect.width * 0.5f).magnitude,
                    t.TransformVector(Vector3.up * rect.height * 0.5f).magnitude, anchor);
                return true;
            }
            if (anchor.VolumeBounds.HasValue)
            {
                var axes = new[] { t.right, t.up, t.forward };
                var bounds = anchor.VolumeBounds.Value;
                int vertical = 0;
                for (int i = 1; i < 3; i++)
                    if (Mathf.Abs(axes[i].y) > Mathf.Abs(axes[vertical].y))
                        vertical = i;
                if (Mathf.Abs(axes[vertical].y) >= 0.94f)
                {
                    var point = bounds.center;
                    point[vertical] += Mathf.Sign(axes[vertical].y) * bounds.extents[vertical];
                    int x = (vertical + 1) % 3, z = (vertical + 2) % 3;
                    surface = new Surface(t.TransformPoint(point), axes[x], axes[z],
                        bounds.extents[x] * Mathf.Abs(t.lossyScale[x]), bounds.extents[z] * Mathf.Abs(t.lossyScale[z]));
                    return true;
                }
            }
            surface = default;
            return false;
        }

        public static Vector2[] GetFloorOutline(MRUKAnchor floor)
        {
            if (floor == null || floor.PlaneBoundary2D == null || floor.PlaneBoundary2D.Count < 3)
                return Array.Empty<Vector2>();

            var points = floor.PlaneBoundary2D.ToArray();
            float doubleArea = 0f;
            for (int i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                doubleArea += a.x * b.y - a.y * b.x;
            }
            return Mathf.Abs(doubleArea) > 0.0001f ? points : Array.Empty<Vector2>();
        }

        public static Vector3[] PlanePoints(MRUKAnchor anchor)
        {
            if (anchor == null || !anchor.PlaneRect.HasValue)
                return Array.Empty<Vector3>();
            var rect = anchor.PlaneRect.Value;
            var points = anchor.PlaneBoundary2D.Count >= 3 ? anchor.PlaneBoundary2D.ToArray()
                : new[] { rect.min, new Vector2(rect.xMin, rect.yMax), rect.max, new Vector2(rect.xMax, rect.yMin) };
            return points.Select(p => anchor.transform.TransformPoint(p)).ToArray();
        }

        public static bool InPolygon(Vector2 point, IReadOnlyList<Vector2> points)
        {
            bool inside = false;
            for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
            {
                var a = points[i];
                var b = points[j];
                var edge = b - a;
                if (edge.sqrMagnitude > 0.00000001f)
                {
                    float t = Mathf.Clamp01(Vector2.Dot(point - a, edge) / edge.sqrMagnitude);
                    if ((point - (a + edge * t)).sqrMagnitude <= 0.00000025f)
                        return true;
                }
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }
    }

    public sealed class RoomSurfaceSnapshot
    {
        public Guid Id { get; }
        public MRUKAnchor.SceneLabels Labels { get; }
        public RoomObjectKind? LocalKind { get; }
        public Matrix4x4 LocalToWorld { get; }
        public Bounds? LocalVolume { get; }
        public IReadOnlyList<Vector3> Outline { get; }

        public RoomSurfaceSnapshot(MRUKAnchor anchor)
        {
            Id = anchor.Anchor.Uuid;
            Labels = anchor.Label;
            LocalToWorld = anchor.transform.localToWorldMatrix;
            LocalVolume = anchor.VolumeBounds;
            Outline = Array.AsReadOnly(RoomPlacement.PlanePoints(anchor));
        }

        public RoomSurfaceSnapshot(RoomLocalShape shape)
        {
            Id = shape.Id;
            LocalKind = shape.Kind;
            LocalToWorld = Matrix4x4.TRS(shape.Center, shape.Rotation, Vector3.one);
            LocalVolume = new Bounds(Vector3.zero, shape.Size);
            var h = shape.Size * 0.5f;
            Outline = Array.AsReadOnly(new[]
            {
                LocalToWorld.MultiplyPoint3x4(new Vector3(-h.x,h.y,-h.z)),
                LocalToWorld.MultiplyPoint3x4(new Vector3(-h.x,h.y,h.z)),
                LocalToWorld.MultiplyPoint3x4(new Vector3(h.x,h.y,h.z)),
                LocalToWorld.MultiplyPoint3x4(new Vector3(h.x,h.y,-h.z))
            });
        }
}
}
