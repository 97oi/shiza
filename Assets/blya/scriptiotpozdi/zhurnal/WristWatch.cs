using System;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using TMPro;
using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class WristWatch : MonoBehaviour, IGameObjectFilter
    {
        [SerializeField] private GameFlowController game;
        [SerializeField] private SettingsService settings;
        [SerializeField] private Transform head;
        [SerializeField] private Transform leftController;
        [SerializeField] private Transform rightController;
        [SerializeField] private Hand leftHand;
        [SerializeField] private Hand rightHand;
        [SerializeField] private Transform leftInputRoot;
        [SerializeField] private Transform rightInputRoot;
        [SerializeField] private Transform face;
        [SerializeField] private TMP_Text timer;
        [SerializeField] private TMP_Text progress;
        [SerializeField] private TMP_Text penalty;
        [SerializeField] private GameObject pause;
        [SerializeField] private GameObject inspect;
        [SerializeField] private PuzzleDirector puzzleDirector;
        [SerializeField] private GameObject answer;
        [SerializeField] private TMP_Text answerText;
        [SerializeField] private GameObject raySurface;
        [SerializeField] private GameObject pokeSurface;
        [SerializeField, Min(0.1f)] private float interactionBelowEyes = 0.55f;
        [SerializeField] private Vector3 controllerOffset = new Vector3(0, 0.045f, -0.07f);
        [SerializeField] private Vector3 handOffset = Vector3.zero;
        [SerializeField, Min(0f)] private float wristLift = 0.024f;
        [SerializeField, Min(0f)] private float forearmShift = 0.006f;
        [SerializeField, Min(0.1f)] private float penaltyDuration = 1.8f;
        private TimerModel clock;
        private int displayedTime = -1, displayedProgress = -1, observedErrors;
        private double penaltyUntil;
        private bool wantsIntroduction;
        public event Action Inspected;
        public bool IsVisible => face.gameObject.activeSelf;

        internal void OfferIntroduction(bool value) => wantsIntroduction = value;

        public void Inspect()
        {
            if (wantsIntroduction && raySurface.activeInHierarchy && game.Flow.State == GameState.Ready && game.CanPlay)
                Inspected?.Invoke();
        }

        public void Pause()
        {
            if (raySurface.activeInHierarchy && game.CanPlay)
                game.ManualPause();
        }

        public void ConfirmAnswer()
        {
            if (answer != null && answer.activeInHierarchy && puzzleDirector != null)
                puzzleDirector.PressWatchAnswer();
            else
                game.LogInputAction("Часы: кнопка недоступна или нет выбранной задачи.");
        }

        public bool Filter(GameObject interactor)
        {
            // Луч и палец руки, на которой надеты часы, проходят мимо их кнопки.
            Transform watchSide = settings.LeftHanded ? rightInputRoot : leftInputRoot;
            return watchSide == null || !interactor.transform.IsChildOf(watchSide);
        }

        private void LateUpdate()
        {
            var flow = game.Flow;
            if (flow == null)
                return;
            var state = flow.State;
            if (clock != flow.Clock)
            {
                clock = flow.Clock;
                displayedTime = displayedProgress = -1;
                observedErrors = 0;
                penaltyUntil = 0;
            }
            if (flow.Errors != observedErrors)
            {
                penaltyUntil = Time.unscaledTimeAsDouble + penaltyDuration;
                observedErrors = flow.Errors;
            }

            if ((state != GameState.Ready && state != GameState.Playing) || !game.HasTrackedHead ||
                !game.CanPlay || !TryWristPose(out Pose wrist))
            {
                puzzleDirector?.CancelWatchAnswer();
                face.gameObject.SetActive(false);
                return;
            }

            Vector3 fromEye = wrist.position - head.position;
            if (fromEye.sqrMagnitude < 0.003f)
            {
                puzzleDirector?.CancelWatchAnswer();
                face.gameObject.SetActive(false);
                return;
            }
            face.SetPositionAndRotation(wrist.position, wrist.rotation);
            int seconds = (int)Math.Ceiling(clock.Remaining);
            if (seconds != displayedTime)
            {
                displayedTime = seconds;
                timer.SetText($"{seconds / 60:00}:{seconds % 60:00}");
            }
            if (flow.Solved != displayedProgress)
            {
                displayedProgress = flow.Solved;
                progress.SetText($"{flow.Solved}/{flow.RequiredSolutions}");
            }
            bool penaltyVisible = Time.unscaledTimeAsDouble < penaltyUntil;
            penalty.gameObject.SetActive(penaltyVisible);
            // Нижнее запястье не должно перехватывать луч, которым игрок целится в меню.
            bool raised = wrist.position.y >= head.position.y - interactionBelowEyes && fromEye.sqrMagnitude >= 0.04f;
            bool readable = raised && Vector3.Dot(-face.forward, -fromEye.normalized) > 0.15f;
            bool canPause = readable && state == GameState.Playing;
            bool canInspect = readable && state == GameState.Ready && wantsIntroduction;
            bool canAnswer = false;
            if (answer != null && puzzleDirector != null)
            {
                string title = puzzleDirector.WatchPuzzleTitle;
                canAnswer = raised && state == GameState.Playing && !penaltyVisible && title.Length > 0;
                answer.SetActive(canAnswer);
                if (canAnswer)
                    answerText.SetText(puzzleDirector.WatchAnswerPending ? $"{title}\nЕщё раз" : title);
            }
            pause.SetActive(canPause);
            inspect.SetActive(canInspect);
            raySurface.SetActive(canPause || canInspect || canAnswer);
            pokeSurface.SetActive(canPause || canInspect || canAnswer);
            face.gameObject.SetActive(true);
        }

        private bool TryWristPose(out Pose pose)
        {
            bool left = !settings.LeftHanded;
            var controller = left ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;
            var hand = left ? leftHand : rightHand;
            bool activeController = (OVRInput.GetActiveController() & OVRInput.Controller.Touch) != 0;
            if (!activeController && TryHand(hand, left, out pose))
                return true;

            Transform controllerAnchor = left ? leftController : rightController;
            if (controllerAnchor != null && OVRInput.GetControllerPositionTracked(controller))
            {
                Vector3 pinkySide = left ? -controllerAnchor.right : controllerAnchor.right;
                pose = new Pose(controllerAnchor.TransformPoint(controllerOffset),
                    Quaternion.LookRotation(-controllerAnchor.up, pinkySide));
                return true;
            }

            return TryHand(hand, left, out pose);
        }

        private bool TryHand(Hand hand, bool left, out Pose pose)
        {
            pose = default;
            if (hand == null || !hand.isActiveAndEnabled || !hand.IsConnected || !hand.IsTrackedDataValid ||
                !hand.GetJointPose(HandJointId.HandWristRoot, out Pose wrist))
                return false;

            Vector3 fingers = wrist.rotation * (left ? Constants.LeftDistal : Constants.RightDistal);
            Vector3 backOfHand = wrist.rotation * (left ? Constants.LeftDorsal : Constants.RightDorsal);
            Vector3 pinkySide = wrist.rotation * (left ? Constants.LeftPinkySide : Constants.RightPinkySide);

            // Экран модели смотрит вдоль локальной оси −Z, ремешок охватывает запястье поперёк.
            Vector3 center = wrist.position + wrist.rotation * handOffset + backOfHand * wristLift - fingers * forearmShift;
            pose = new Pose(center, Quaternion.LookRotation(-backOfHand, pinkySide));
            return true;
        }
    }
}
