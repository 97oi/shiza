using System;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Schizophasia
{
    public enum RoomObjectKind { Table, Storage, Surface, Obstacle }

    public sealed class RoomLocalShape
    {
        public Guid Id { get; }
        public MRUKAnchor Source { get; }
        public RoomObjectKind Kind { get; }
        public Vector3 Center { get; }
        public Vector3 Size { get; }
        public float Yaw { get; }
        public Quaternion Rotation => Quaternion.Euler(0, Yaw, 0);
        public string Name => Kind switch
        {
            RoomObjectKind.Table => "Стол",
            RoomObjectKind.Storage => "Шкаф или полка",
            RoomObjectKind.Surface => "Горизонтальная поверхность",
            _ => "Препятствие"
        };

        public RoomLocalShape(Guid id, MRUKAnchor source, RoomObjectKind kind, Vector3 center, Vector3 size, float yaw)
        {
            Id = id;
            Source = source;
            Kind = kind;
            Center = center;
            Size = size;
            Yaw = yaw;
        }

        public RoomLocalShape With(RoomObjectKind? kind = null, Vector3? center = null, Vector3? size = null, float? yaw = null)
            => new RoomLocalShape(Id, Source, kind ?? Kind, center ?? Center, size ?? Size, yaw ?? Yaw);

        public bool Raycast(Ray ray, float reach, out float distance)
        {
            var inverse = Quaternion.Inverse(Rotation);
            return new Bounds(Vector3.zero, Size).IntersectRay(
                new Ray(inverse * (ray.origin - Center), inverse * ray.direction), out distance) && distance <= reach;
        }

        public bool Intersects(Vector3 center, Vector3 half, Quaternion rotation)
        {
            Vector3 delta = center - Center;
            if (Mathf.Abs(delta.y) >= Size.y * 0.5f + half.y - 0.001f)
                return false;

            var ax = Rotation * Vector3.right;
            var az = Rotation * Vector3.forward;
            var bx = rotation * Vector3.right;
            var bz = rotation * Vector3.forward;
            bool Separated(Vector3 axis) =>
                Mathf.Abs(Vector3.Dot(axis, delta)) >=
                Mathf.Abs(Vector3.Dot(axis, ax)) * Size.x * 0.5f + Mathf.Abs(Vector3.Dot(axis, az)) * Size.z * 0.5f +
                Mathf.Abs(Vector3.Dot(axis, bx)) * half.x + Mathf.Abs(Vector3.Dot(axis, bz)) * half.z - 0.001f;
            return !Separated(ax) && !Separated(az) && !Separated(bx) && !Separated(bz);
        }
    }
}
