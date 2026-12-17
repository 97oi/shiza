using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using TrackedHand = Oculus.Interaction.Input.Hand;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class XrSessionMonitor : MonoBehaviour
    {
        [SerializeField] private GameFlowController controller;
        [SerializeField] private UIController presenter;
        [SerializeField] private Transform headAnchor;
        [SerializeField] private OVRInput.Button pauseButton = OVRInput.Button.Start;
        [SerializeField] private Key editorPauseKey = Key.F8;
        [SerializeField] private TrackedHand leftHand;
        [SerializeField] private TrackedHand rightHand;
        [SerializeField, Min(0.25f)] private float pauseHoldSeconds = 0.8f;
        [SerializeField] private bool logInputDiagnostics;

        private readonly List<XRInputSubsystem> inputs = new List<XRInputSubsystem>();
        private readonly List<Vector3> boundary = new List<Vector3>();
        private readonly PauseHold controllerPause = new PauseHold();
        private readonly PauseHold handPause = new PauseHold();
        private IInteractorView[] leftInteractions;
        private IInteractorView[] rightInteractions;
        private bool inputFocus = true;
        private bool vrFocus = true;
        private bool applicationFocus = true;
        private bool suspended;
        private bool outsideBoundary;
        private double nextBoundaryCheck;
        private (OVRInput.Controller Controller, bool LeftHand, bool RightHand)? lastInputState;
        private (bool Xr, bool Head, bool Left, bool Right, GameState Ui, PauseReason? Block)? lastSession;

        public PauseReason? BlockingReason
        {
            get
            {
                if ((!applicationFocus && !UsesSimulatorWindow) || !inputFocus || !vrFocus || suspended)
                    return PauseReason.Focus;

                if (!HasTrackedHead)
                    return PauseReason.Tracking;

                if (outsideBoundary)
                    return PauseReason.SystemBoundary;
                return null;
            }
        }

        public bool HasTrackedHead
        {
            get
            {
                var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                if (!head.isValid)
                    return false;
                if (head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && !tracked)
                    return false;
                if (head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trackingState, out InputTrackingState state))
                    return (state & InputTrackingState.Position) != 0;
                return tracked;
            }
        }

        internal bool TryGetHeadPose(out Pose pose)
        {
            pose = default;
            if (headAnchor == null || !HasTrackedHead)
                return false;
            pose = new Pose(headAnchor.position, headAnchor.rotation);
            return true;
        }

        // Отдельное окно симулятора может быть активным при сохранённом фокусе XR.
        private static bool UsesSimulatorWindow
        {
            get
            {
#if UNITY_EDITOR
                return XRSettings.isDeviceActive && UnityEngine.XR.OpenXR.OpenXRRuntime.name == "Meta XR Simulator";
#else
                return false;
#endif
            }
        }

        private void Awake()
        {
            leftInteractions = FindHandInteractions(leftHand);
            rightInteractions = FindHandInteractions(rightHand);
        }

        private void OnEnable()
        {
            applicationFocus = Application.isFocused;
            OVRManager.InputFocusAcquired += RecoverInputFocus;
            OVRManager.InputFocusLost += LoseInputFocus;
            OVRManager.VrFocusAcquired += RecoverVrFocus;
            OVRManager.VrFocusLost += LoseVrFocus;
            PointableCanvasModule.WhenHoverStarted += LogUiHover;
            PointableCanvasModule.WhenSelectStarted += LogUiPress;
            PointableCanvasModule.WhenSelectEnded += LogUiRelease;
            PointableCanvasModule.WhenSelectCancelled += LogUiCancel;
        }

        private void OnDisable()
        {
            OVRManager.InputFocusAcquired -= RecoverInputFocus;
            OVRManager.InputFocusLost -= LoseInputFocus;
            OVRManager.VrFocusAcquired -= RecoverVrFocus;
            OVRManager.VrFocusLost -= LoseVrFocus;
            PointableCanvasModule.WhenHoverStarted -= LogUiHover;
            PointableCanvasModule.WhenSelectStarted -= LogUiPress;
            PointableCanvasModule.WhenSelectEnded -= LogUiRelease;
            PointableCanvasModule.WhenSelectCancelled -= LogUiCancel;
            if (observedButton != null)
                observedButton.onClick.RemoveListener(LogButtonClick);
            observedButton = null;
        }

        private void Update()
        {
            if (Time.realtimeSinceStartupAsDouble >= nextBoundaryCheck)
            {
                nextBoundaryCheck = Time.realtimeSinceStartupAsDouble + 0.2;
                // Симулятор может вернуть тестовый контур вместо системной границы.
                outsideBoundary = !UsesSimulatorWindow && HasTrackedHead && IsOutsideReportedBoundary();
                if (outsideBoundary)
                    controller.OnXrBlocked(PauseReason.SystemBoundary);
            }
        }

        private void LateUpdate() => CheckPauseInput();

        private void CheckPauseInput()
        {
            bool playing = controller.Flow.State == GameState.Playing;
            bool canPause = playing && controller.CanPlay;
            if (logInputDiagnostics)
                ReportInputState();

            double now = Time.realtimeSinceStartupAsDouble;
            bool stick = OVRInput.Get(OVRInput.RawButton.LThumbstick, OVRInput.Controller.LTouch)
                || OVRInput.Get(OVRInput.RawButton.RThumbstick, OVRInput.Controller.RTouch);
            bool pinching = IsIndexPinching(leftHand) && IsIndexPinching(rightHand);
            bool fromStick = controllerPause.Update(stick, canPause, now, pauseHoldSeconds);
            // Щипок, начатый во время захвата или нажатия, не может стать паузой после отпускания объекта.
            bool handInputFree = !HasSelection(leftInteractions) && !HasSelection(rightInteractions);
            bool fromHands = handPause.Update(pinching, canPause && handInputFree, now, pauseHoldSeconds);

            bool fromButton = OVRInput.GetDown(pauseButton);
            bool fromKeyboard = false;
#if UNITY_EDITOR
            fromKeyboard = Keyboard.current != null && Keyboard.current[editorPauseKey].wasPressedThisFrame;
#endif
            bool requested = fromButton || fromKeyboard;
            if (canPause && (requested || fromStick || fromHands))
            {
                if (logInputDiagnostics && (fromButton || fromStick))
                    Debug.Log("[SCHIZOPHASIA][XR] Пауза с контроллера.", this);
                if (logInputDiagnostics && fromHands)
                    Debug.Log("[SCHIZOPHASIA][XR] Пауза двуручным щипком.", this);
                controller.ManualPause();
            }
            else if (requested && !playing)
                presenter.Recenter();
        }

        private void LogUiHover(PointableCanvasEventArgs data) => LogUi("Наведение", data);
        private UnityEngine.UI.Button observedButton;

        private void LogUiPress(PointableCanvasEventArgs data)
        {
            if (!logInputDiagnostics)
                return;
            LogUi("Select", data);
            var button = data.Hovered == null ? null : data.Hovered.GetComponentInParent<UnityEngine.UI.Button>();
            if (observedButton == button)
                return;
            if (observedButton != null)
                observedButton.onClick.RemoveListener(LogButtonClick);
            observedButton = button;
            if (button != null)
                button.onClick.AddListener(LogButtonClick);
        }

        private void LogButtonClick()
        {
            if (logInputDiagnostics && observedButton != null)
                LogInputAction($"Button.onClick: {observedButton.name}.");
        }

        private void LogUiRelease(PointableCanvasEventArgs data) => LogUi("Отпускание", data);
        private void LogUiCancel(PointableCanvasEventArgs data) => LogUi("Отмена", data);

        private void LogUi(string action, PointableCanvasEventArgs data)
        {
            if (!logInputDiagnostics)
                return;
            var target = data.Hovered;
            var control = target == null ? null : target.GetComponentInParent<UnityEngine.UI.Selectable>();
            string detail = target == null ? "нет элемента" : target.name;
            if (control != null)
                detail = control.name + "/" + target.name;
            if (control != null && !control.IsInteractable())
                detail += " (недоступно)";
            Debug.Log($"[SCHIZOPHASIA][XR UI] {action}: {detail}, указатель {data.PointerId}.", target);
        }

        internal void LogInputAction(string action)
        {
            if (logInputDiagnostics)
                Debug.Log($"[SCHIZOPHASIA][XR UI] {action}", this);
        }

        private void ReportInputState()
        {
            var session = (Xr: XRSettings.isDeviceActive, Head: HasTrackedHead,
                Left: OVRInput.GetControllerPositionTracked(OVRInput.Controller.LTouch),
                Right: OVRInput.GetControllerPositionTracked(OVRInput.Controller.RTouch),
                Ui: controller.Flow.State, Block: BlockingReason);
            if (!lastSession.HasValue || lastSession.Value != session)
            {
                lastSession = session;
                Debug.Log($"[SCHIZOPHASIA][XR] XR={session.Xr} head={session.Head} " +
                    $"touch L={session.Left} R={session.Right} UI={session.Ui} block={session.Block}", this);
            }
            var state = (Controller: OVRInput.GetActiveController(),
                LeftHand: IsHandTracked(leftHand), RightHand: IsHandTracked(rightHand));
            if (lastInputState.HasValue && lastInputState.Value == state)
                return;

            lastInputState = state;
            Debug.Log($"[SCHIZOPHASIA][XR] Ввод: {state.Controller}. Руки: L={state.LeftHand}, R={state.RightHand}.", this);
        }

        private static IInteractorView[] FindHandInteractions(TrackedHand hand)
        {
            if (hand == null)
                return System.Array.Empty<IInteractorView>();
            return hand.GetComponentsInChildren<IInteractorView>(true);
        }

        private static bool HasSelection(IInteractorView[] interactions)
        {
            foreach (IInteractorView interaction in interactions)
                if (interaction is Behaviour component && component.isActiveAndEnabled && interaction.HasSelectedInteractable)
                    return true;
            return false;
        }

        private static bool IsHandTracked(TrackedHand hand) =>
            hand != null && hand.isActiveAndEnabled && hand.IsConnected && hand.IsTrackedDataValid;

        private static bool IsIndexPinching(TrackedHand hand) =>
            IsHandTracked(hand) && hand.GetIndexFingerIsPinching();

        private bool IsOutsideReportedBoundary()
        {
            if (headAnchor == null)
                return false;

            SubsystemManager.GetSubsystems(inputs);
            foreach (var input in inputs)
            {
                if (!input.running || !input.TryGetBoundaryPoints(boundary) || boundary.Count < 3)
                    continue;

                var head = headAnchor.localPosition;
                bool inside = false;
                for (int i = 0, j = boundary.Count - 1; i < boundary.Count; j = i++)
                {
                    var a = boundary[i];
                    var b = boundary[j];
                    if ((a.z > head.z) != (b.z > head.z) &&
                        head.x < (b.x - a.x) * (head.z - a.z) / (b.z - a.z) + a.x)
                        inside = !inside;
                }
                return !inside;
            }
            return false;
        }

        private void OnApplicationFocus(bool focused)
        {
            applicationFocus = focused;
            if (!focused && !UsesSimulatorWindow)
                controller?.OnXrBlocked(PauseReason.Focus);
        }

        private void OnApplicationPause(bool paused)
        {
            suspended = paused;
            if (paused)
                controller?.OnXrBlocked(PauseReason.Focus);
        }

        private void RecoverInputFocus() => inputFocus = true;
        private void RecoverVrFocus() => vrFocus = true;

        private void LoseInputFocus()
        {
            inputFocus = false;
            controller.OnXrBlocked(PauseReason.Focus);
        }

        private void LoseVrFocus()
        {
            vrFocus = false;
            controller.OnXrBlocked(PauseReason.Focus);
        }
    }
}
