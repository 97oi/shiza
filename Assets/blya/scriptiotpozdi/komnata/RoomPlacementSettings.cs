using UnityEngine;

namespace Schizophasia
{
    [CreateAssetMenu(menuName = "SCHIZOPHASIA/Room placement settings")]
    public sealed class RoomPlacementSettings : ScriptableObject
    {
        [Min(0.1f)] public float PuzzleWidth = 0.30f;
        [Min(0f)] public float SurfaceMargin = 0.06f;
        [Min(0f)] public float Gap = 0.15f;
        [Min(0.1f)] public float MinHeight = 0.65f;
        [Min(0.1f)] public float MaxHeight = 1.40f;
        [Min(0.1f)] public float ApproachDepth = 0.46f;
        [Min(0.1f)] public float ApproachWidth = 0.44f;
        [Min(0.1f)] public float ApproachHeight = 1.65f;
        [Min(0.1f)] public float MaximumReach = 0.85f;
        [Min(0.1f)] public float FallbackDistance = 1.1f;
        [Min(0.01f)] public float ManualStep = 0.1f;
        [Min(0.1f)] public float HorrorMinDistance = 1.65f;
        [Range(1, 3)] public int MaximumZones = 3;
        [Min(2f)] public float LoadTimeout = 12f;
        [Min(0.01f)] public float WallGap = 0.02f;
        [Min(0.01f)] public float WallBackDepth = 0.035f;
        [Min(0.1f)] public float DoorClearance = 0.55f;
        public Vector3 WallSize = new Vector3(0.32f, 0.29f, 0.16f);
        public Vector3 FreeSpaceSize = new Vector3(0.36f, 0.30f, 0.36f);
        public Vector3 SurfaceSize = new Vector3(0.32f, 0.29f, 0.32f);
        public LayerMask ObstacleMask = ~0;

        [Header("Standing interaction (metres)")]
        [Min(0.1f)] public float LowestBelowEyes = 0.90f;
        [Min(0f)] public float HighestBelowEyes = 0.13f;
        [Min(0.1f)] public float WallCenterBelowEyes = 0.52f;
        [Min(0.1f)] public float AssemblyCenterBelowEyes = 0.29f;
        [Min(0.1f)] public float FallbackCenterBelowEyes = 0.53f;
        [Min(0.1f)] public float ShoulderBelowEyes = 0.29f;
        [Min(0f)] public float ShoulderForward = 0.10f;
        [Min(0.1f)] public float ComfortableHandReach = 0.79f;
        [Min(0.01f)] public float HandClearance = 0.025f;
        [Min(0f)] public float WorkingEdgeHeight = 0.02f;
        [Min(0.1f)] public float ValidStandingEyeHeight = 0.95f;

        public static float FloorHeightAt(Vector3 floorPoint, Vector3 floorNormal, Vector3 position)
        {
            if (Mathf.Abs(floorNormal.y) < 0.01f)
                return floorPoint.y;
            return floorPoint.y - (floorNormal.x * (position.x - floorPoint.x) +
                floorNormal.z * (position.z - floorPoint.z)) / floorNormal.y;
        }

        public bool FitsWorkingHeight(float eye, float bottom, float top) =>
            bottom >= eye - LowestBelowEyes - 0.001f && top <= eye - HighestBelowEyes + 0.001f;

        public float PreferredRootHeight(PuzzlePlacement type, float eye, float height)
        {
            float offset = FallbackCenterBelowEyes;
            if (type == PuzzlePlacement.Wall)
                offset = WallCenterBelowEyes;
            else if (type == PuzzlePlacement.FreeSpace)
                offset = AssemblyCenterBelowEyes;
            float minimum = eye - LowestBelowEyes - Mathf.Min(WorkingEdgeHeight, height);
            float maximum = eye - HighestBelowEyes - height;
            return Mathf.Clamp(eye - offset - height * 0.5f, minimum, Mathf.Max(minimum, maximum));
        }

        public bool CanReach(Vector3 shoulder, Vector3 target) =>
            (target - shoulder).sqrMagnitude <= ComfortableHandReach * ComfortableHandReach;
    }
}
