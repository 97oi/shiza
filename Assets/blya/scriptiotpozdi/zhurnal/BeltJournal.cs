using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class BeltJournal : MonoBehaviour
    {
        public enum Position { Belt, Held, Open, Docked, Returned }

        [SerializeField] private GameFlowController game;
        [SerializeField] private SettingsService settings;
        [SerializeField] private Transform head;
        [SerializeField] private JournalView view;
        [SerializeField] private Grabbable book;
        [SerializeField] private RoomSetupController roomSetup;
        [SerializeField] private PuzzleDirector director;
        [SerializeField] private Vector3 openHalfExtents = new Vector3(.21f, .145f, .072f);
        [SerializeField] private LayerMask obstacles = ~0;
        [SerializeField, Min(0.1f)] private float beltBelowEyes = 0.53f;
        [SerializeField, Min(0)] private float beltSide = 0.26f;
        [SerializeField] private bool followDominantHand = true;
        [SerializeField] private bool beltOnLeft;
        [SerializeField, Min(0)] private float beltForward = 0.32f;
        [SerializeField, Min(0.1f)] private float followSpeed = 12f;
        [SerializeField, Min(0.3f)] private float dockDistance = 0.68f;
        [SerializeField, Min(0)] private float trainingDockSide = 0.46f;
        [SerializeField, Min(0.5f)] private float recallDistance = 2.2f;
        [SerializeField] private Key editorRecallKey = Key.F7;
        private readonly Collider[] overlaps = new Collider[32];
        private readonly RaycastHit[] rayHits = new RaycastHit[24];
        private readonly List<Bounds> puzzleBounds = new();
        private static readonly float[] DockDistances = { 1f, 0.88f, 1.18f };
        private static readonly float[] DockSides = { 1f, -1f, 0.55f, -0.55f, 0f, 1.33f, -1.33f };
        private static readonly float[] DockDrops = { .25f, .35f, .17f };
        private bool wasHeld, cancelOnRelease, snapToBelt = true;
        private Vector3 facing = Vector3.forward;

        public Position State { get; private set; } = Position.Belt;
        public bool IsOpen => State == Position.Open || State == Position.Docked;
        private bool IsHeld => book.SelectingPoints?.Count > 0;
        public event System.Action Opened;

        private void LateUpdate()
        {
            bool usable = game.HasTrackedHead && game.CanPlay &&
                (game.Flow.State == GameState.Ready || game.Flow.State == GameState.Playing);
            if (!usable)
            {
                if (book.gameObject.activeSelf)
                {
                    Return();
                    book.gameObject.SetActive(false);
                    wasHeld = false;
                }
                return;
            }

            var flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude > 0.01f)
                facing = flat.normalized;
            bool held = IsHeld;
            if (held && !wasHeld)
                State = IsOpen ? Position.Open : Position.Held;
            if (!held && wasHeld)
            {
                if (IsOpen && !cancelOnRelease)
                    Dock();
                else
                    Return();
            }
            wasHeld = held;
            if (!held && IsOpen && (book.transform.position - head.position).sqrMagnitude > recallDistance * recallDistance)
                Return();

            bool recall = OVRInput.GetDown(OVRInput.RawButton.B) || OVRInput.GetDown(OVRInput.RawButton.Y);
#if UNITY_EDITOR
            recall |= Keyboard.current != null && Keyboard.current[editorRecallKey].wasPressedThisFrame;
#endif
            if (recall && !held)
            {
                if (IsOpen) Return();
                else Open();
            }

            if (!held && !IsOpen)
                FollowBelt();
            if (!book.gameObject.activeSelf)
                book.gameObject.SetActive(true);
        }

        public void Open()
        {
            if (!game.CanPlay || (game.Flow.State != GameState.Ready && game.Flow.State != GameState.Playing))
                return;
            CollectPuzzleBounds();
            if (IsHeld)
            {
                if (!IsClear(BookPose(), false))
                    return;
                State = Position.Open;
            }
            else if (!TryPlaceInFront())
            {
                Return();
                return;
            }

            cancelOnRelease = false;
            view.SetOpen(true);
            Opened?.Invoke();
        }

        public void Dock()
        {
            if (!IsOpen || IsHeld)
                return;
            Vector3 position = book.transform.position;
            if ((position - BeltPosition()).sqrMagnitude < .04f || position.y < head.position.y - .56f)
            {
                Return();
                return;
            }

            CollectPuzzleBounds();
            Vector3 fromEye = position - head.position;
            if (fromEye.sqrMagnitude >= .16f && fromEye.sqrMagnitude <= recallDistance * recallDistance &&
                Vector3.Dot(book.transform.forward, fromEye.normalized) > .40f && IsClear(BookPose(), true))
            {
                State = Position.Docked;
                return;
            }

            if (!TryPlaceInFront())
                Return();
        }

        private Pose BookPose() => new Pose(book.transform.position, book.transform.rotation);

        private void CollectPuzzleBounds()
        {
            puzzleBounds.Clear();
            if (director != null)
                director.AddVisiblePuzzleBounds(puzzleBounds);
        }

        private bool TryPlaceInFront()
        {
            Vector3 right = Vector3.Cross(Vector3.up, facing);
            float preferredSide = settings.LeftHanded ? -1f : 1f;
            float sideDistance = game.Flow.State == GameState.Ready ? trainingDockSide : .31f;
            foreach (float reach in DockDistances)
            foreach (float drop in DockDrops)
            foreach (float side in DockSides)
            {
                Vector3 direction = facing * (dockDistance * reach) + right * (preferredSide * sideDistance * side);
                var pose = new Pose(head.position + direction - Vector3.up * drop,
                    Quaternion.LookRotation(direction, Vector3.up));
                if (!IsClear(pose, true))
                    continue;

                book.transform.SetPositionAndRotation(pose.position, pose.rotation);
                State = Position.Docked;
                return true;
            }
            return false;
        }

        private bool IsClear(Pose pose, bool checkSight)
        {
            Vector3 center = pose.position - pose.rotation * Vector3.forward * .013f;
            if (roomSetup != null && !roomSetup.ContainsTablet(center, pose.rotation, openHalfExtents))
                return false;

            int count = Physics.OverlapBoxNonAlloc(center, openHalfExtents, overlaps, pose.rotation,
                obstacles, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length)
                return false;
            for (int i = 0; i < count; i++)
                if (IsObstacle(overlaps[i].transform))
                    return false;

            Vector3 size = Abs(pose.rotation * new Vector3(openHalfExtents.x, 0, 0)) +
                Abs(pose.rotation * new Vector3(0, openHalfExtents.y, 0)) +
                Abs(pose.rotation * new Vector3(0, 0, openHalfExtents.z));
            Bounds openVolume = new Bounds(center, size * 2f);
            foreach (Bounds puzzle in puzzleBounds)
                if (openVolume.Intersects(puzzle))
                    return false;

            if (!checkSight)
                return true;
            Vector3 pageOffset = pose.rotation * Vector3.right * (openHalfExtents.x * .75f);
            return HasClearView(center) && HasClearView(center - pageOffset) && HasClearView(center + pageOffset);
        }

        private bool HasClearView(Vector3 point)
        {
            Vector3 offset = point - head.position;
            float distance = offset.magnitude;
            if (distance < .25f)
                return false;
            int count = Physics.RaycastNonAlloc(head.position, offset / distance, rayHits, distance - .04f,
                obstacles, QueryTriggerInteraction.Ignore);
            if (count == rayHits.Length)
                return false;
            for (int i = 0; i < count; i++)
                if (IsObstacle(rayHits[i].transform))
                    return false;
            return true;
        }

        private bool IsObstacle(Transform other) =>
            !other.IsChildOf(transform) && !other.IsChildOf(head.root);

        private static Vector3 Abs(Vector3 vector) =>
            new Vector3(Mathf.Abs(vector.x), Mathf.Abs(vector.y), Mathf.Abs(vector.z));

        public void Return()
        {
            cancelOnRelease = IsHeld;
            State = Position.Returned;
            snapToBelt = true;
            view.SetOpen(false);
        }

        private Vector3 BeltPosition()
        {
            bool onLeft = followDominantHand ? settings.LeftHanded : beltOnLeft;
            Vector3 right = Vector3.Cross(Vector3.up, facing);
            return head.position + right * (onLeft ? -beltSide : beltSide)
                + facing * beltForward - Vector3.up * (beltBelowEyes - settings.JournalHeight);
        }

        private void FollowBelt()
        {
            Vector3 position = BeltPosition();
            var rotation = Quaternion.LookRotation(facing, Vector3.up);
            float blend = snapToBelt ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime * followSpeed);
            book.transform.SetPositionAndRotation(
                Vector3.Lerp(book.transform.position, position, blend),
                Quaternion.Slerp(book.transform.rotation, rotation, blend));
            snapToBelt = false;
            State = Position.Belt;
        }
    }
}
