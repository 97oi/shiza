using Oculus.Interaction;
using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class RoomTablet : MonoBehaviour
    {
        [SerializeField] private Grabbable grab;
        [SerializeField] private Transform layout;
        [SerializeField] private Transform controls;
        [SerializeField] private BoxCollider backGrip;
        [SerializeField] private BoxCollider leftGrip;
        [SerializeField] private BoxCollider rightGrip;
        [SerializeField] private Vector2 size = new Vector2(.24f, .34f);
        [SerializeField, Min(.35f)] private float distance = .66f;
        [SerializeField, Min(0f)] private float side = .24f;
        [SerializeField, Min(0f)] private float belowEyes = .20f;
        [SerializeField, Min(.7f)] private float recallDistance = 1.65f;
        [SerializeField] private LayerMask obstacles = ~0;

        private static readonly float[] offsets = { 1f, -1f, .55f, -.55f, 0f };
        private static readonly float[] distances = { 1f, .80f, 1.22f };
        private readonly Collider[] hits = new Collider[48];
        private Transform head;
        private GameFlowController game;
        private UIController presenter;
        private RoomSetupController setup;
        private GameObject recall;
        private Pose accepted;
        private bool placed, held;
        private float lostAt = -1f;
        private float trackedSince = -1f;
        private float openedAt;
        private bool startupReported, waitReported;

        public bool IsHeld => grab != null && grab.SelectingPoints?.Count > 0;
        public bool IsPlaced => placed;

        public void Bind(GameFlowController controller, RoomSetupController room, Transform camera, GameObject recovery, UIController ui = null)
        {
            game = controller;
            presenter = ui;
            setup = room;
            head = camera;
            recall = recovery;
            Resize();
        }

        public void ResumeRound() => game?.Resume();

        public void OpenPauseSettings() => presenter?.OpenSettings();

        public void SetJournalHeight(float value) => presenter?.SetJournalHeight(value);

        public void InterruptRound() => game?.Interrupt();

        public void Show(bool visible)
        {
            if (visible == gameObject.activeSelf)
                return;
            if (visible && !placed)
            {
                openedAt = Time.unscaledTime;
                trackedSince = -1f;
                waitReported = false;
                SetPresentation(false);
            }
            gameObject.SetActive(visible);
            if (!visible)
            {
                placed = held = false;
                lostAt = -1f;
                if (recall != null)
                    recall.SetActive(false);
            }
        }

        private void OnValidate() => Resize();

        private void Resize()
        {
            size.x = Mathf.Max(.12f, size.x);
            size.y = Mathf.Max(.16f, size.y);
            if (layout != null)
                layout.localScale = new Vector3(size.x / .24f, size.y / .34f, 1f);
            if (backGrip == null || leftGrip == null || rightGrip == null)
                return;

            backGrip.size = new Vector3(size.x, size.y, .008f);
            backGrip.center = new Vector3(0f, 0f, .008f);
            leftGrip.size = rightGrip.size = new Vector3(.012f, size.y, .019f);
            leftGrip.center = new Vector3(-size.x * .5f + .006f, 0f, 0f);
            rightGrip.center = new Vector3(size.x * .5f - .006f, 0f, 0f);
        }

        private void LateUpdate()
        {
            if (game == null || head == null)
                return;
            if (!game.HasTrackedHead || !head.gameObject.activeInHierarchy)
            {
                trackedSince = -1f;
                ReportWait("XR tracking");
                return;
            }
            if (!placed)
            {
                // На первом кадре трекинга XR-камера ещё может сохранять позу сцены.
                if (trackedSince < 0f) trackedSince = Time.unscaledTime;
                if (Time.unscaledTime - trackedSince < .2f) return;
                if (!TryPlace())
                {
                    ReportWait("placement");
                    UpdateRecall();
                }
                return;
            }

            bool grabbing = IsHeld;
            if (held && !grabbing)
                FinishGrab();
            held = grabbing;
            UpdateRecall();
        }

        private void ReportWait(string reason)
        {
            if (placed || startupReported || waitReported || Time.unscaledTime - openedAt < 5f) return;
            waitReported = true;
            Debug.LogWarning($"[SCHIZOPHASIA][Startup] Waiting for {reason}, head={head.position}", this);
        }

        private void FinishGrab()
        {
            if (IsClear(transform.position, transform.rotation))
                accepted = new Pose(transform.position, transform.rotation);
            else
                transform.SetPositionAndRotation(accepted.position, accepted.rotation);
        }

        public void Recall()
        {
            if (game != null && game.HasTrackedHead && !IsHeld)
                TryPlace();
        }

        private bool TryPlace()
        {
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward == Vector3.zero)
                return false;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            foreach (float reach in distances)
            foreach (float offset in offsets)
            {
                Vector3 point = head.position + forward * (distance * reach) + right * (offset * side)
                    - Vector3.up * belowEyes;
                Vector3 facing = Vector3.ProjectOnPlane(point - head.position, Vector3.up);
                Quaternion rotation = Quaternion.LookRotation(facing, Vector3.up);
                if (!IsClear(point, rotation))
                    continue;

                accepted = new Pose(point, rotation);
                transform.SetPositionAndRotation(point, rotation);
                placed = true;
                lostAt = -1f;
                SetPresentation(true);
                if (!startupReported)
                {
                    startupReported = true;
                    Debug.Log($"[SCHIZOPHASIA][Startup] Placed head={head.position}, tablet={point}, " +
                        $"scale={transform.lossyScale}, layout={layout != null && layout.gameObject.activeInHierarchy}, " +
                        $"controls={controls != null && controls.gameObject.activeInHierarchy}", this);
                }
                if (recall != null)
                    recall.SetActive(false);
                return true;
            }
            return false;
        }

        private bool IsClear(Vector3 point, Quaternion rotation)
        {
            Vector3 half = new Vector3(size.x * .5f + .008f, size.y * .5f + .010f, .018f);
            return !Overlaps(point, rotation, half) &&
                (setup == null || setup.ContainsTablet(point, rotation, half));
        }

        private bool Overlaps(Vector3 point, Quaternion rotation, Vector3 half)
        {
            int count = Physics.OverlapBoxNonAlloc(point, half, hits, rotation, obstacles, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
                return true;
            for (int i = 0; i < count; i++)
            {
                Transform hit = hits[i].transform;
                if (!hit.IsChildOf(transform) && !hit.IsChildOf(head.root))
                    return true;
            }
            return false;
        }

        private void UpdateRecall()
        {
            if (recall == null)
                return;
            Vector3 delta = transform.position - head.position;
            bool lost = !placed || delta.sqrMagnitude > recallDistance * recallDistance ||
                (delta.sqrMagnitude > .001f && Vector3.Dot(head.forward, delta.normalized) < .20f);
            if (IsHeld || !lost)
            {
                lostAt = -1f;
                recall.SetActive(false);
                return;
            }

            if (lostAt < 0f)
                lostAt = Time.unscaledTime;
            if (Time.unscaledTime - lostAt < 2f)
                return;

            if (recall.activeSelf && Vector3.Dot(head.forward,
                (recall.transform.position - head.position).normalized) > .65f)
                return;

            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward == Vector3.zero)
                return;
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
            Vector3 point = head.position + forward * .58f - Vector3.up * .25f;
            if (Overlaps(point, rotation, new Vector3(.11f, .04f, .012f)))
                return;
            recall.transform.SetPositionAndRotation(point, rotation);
            recall.SetActive(true);
        }

        private void SetPresentation(bool visible)
        {
            if (layout != null) layout.gameObject.SetActive(visible);
            if (controls != null && controls != layout) controls.gameObject.SetActive(visible);
            if (backGrip != null) backGrip.enabled = visible;
            if (leftGrip != null) leftGrip.enabled = visible;
            if (rightGrip != null) rightGrip.enabled = visible;
        }
    }
}
