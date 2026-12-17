using System;
using System.Collections;
using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class GameFlowController : MonoBehaviour
    {
        [SerializeField] private XrSessionMonitor sessionMonitor;
        [SerializeField] private RoomSetupController roomSetup;
        [SerializeField] private PuzzleDirector puzzleDirector;
        [SerializeField] private FirstRoundTraining training;
        [SerializeField] private StatisticsRecorder statistics;
        [SerializeField, Min(1)] private int durationSeconds = 600;
        [SerializeField, Min(1)] private int penaltySeconds = 30;
        [SerializeField, Min(1)] private int requiredSolutions = 5;
        [SerializeField] private bool enableStageOneDebugRoom = true;

        public GameFlowModel Flow { get; private set; }
        public event Action<GameState> EndingPresentationStarted;
        public event Action EndingPresentationCancelled;
        public bool IsEndingPresentation => endingPresentationDeadline > 0;
        private Pose endingHeadPose;
        private double endingPresentationDeadline;

        public bool DebugRoomAvailable
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return enableStageOneDebugRoom;
#else
                return false;
#endif
            }
        }

        private static double Now => Time.realtimeSinceStartupAsDouble;

        private void Awake()
        {
            Flow = new GameFlowModel(durationSeconds, penaltySeconds, requiredSolutions);
            if (sessionMonitor == null)
                Debug.LogError("[SCHIZOPHASIA][XR] Не назначен XrSessionMonitor.", this);
        }

        private IEnumerator Start()
        {
            bool trackingReady = false;
            bool passthroughChecked = false;
            double deadline = Now + 12;
            while (Now < deadline)
            {
                if (!trackingReady)
                    trackingReady = HasTrackedHead;

                bool passthroughReady = OVRManager.IsInsightPassthroughInitialized();
                if (!passthroughChecked && (passthroughReady || OVRManager.HasInsightPassthroughInitFailed()))
                {
                    if (!passthroughReady)
                        Debug.LogWarning("[SCHIZOPHASIA][Passthrough] Инициализация завершилась ошибкой.", this);
                    passthroughChecked = true;
                }
                if (trackingReady && passthroughChecked)
                    yield break;
                yield return new WaitForSecondsRealtime(0.25f);
            }

            if (!trackingReady)
                Debug.LogWarning("[SCHIZOPHASIA][XR] Отслеживание головы не запустилось.", this);
            if (!passthroughChecked)
                Debug.LogWarning("[SCHIZOPHASIA][Passthrough] Видеопросмотр комнаты не запустился.", this);
        }

        private void Update()
        {
            if (Flow.IsEnding)
            {
                CompleteRound();
                return;
            }

            if (endingPresentationDeadline > 0 && !CanContinueEndingPresentation())
                CancelEndingPresentation();

            if (Flow.State == GameState.Paused && sessionMonitor != null && !sessionMonitor.BlockingReason.HasValue &&
                roomSetup != null && roomSetup.HasEnteredAnotherRoom())
            {
                Flow.Interrupt(Now);
                return;
            }

            if (Flow.State != GameState.Playing)
                return;

            var reason = PlayBlock;
            if (reason.HasValue)
                Flow.Pause(reason.Value, Now);
            else
                Flow.Tick(Now);
        }

        public void BeginSetup()
        {
            CancelEndingPresentation();
            Flow.BeginSetup();
            LogInputAction($"«Начать» или «Повторить»: {Flow.State}.");
        }

        public void ReturnToMenu()
        {
            CancelEndingPresentation();
            Flow.ReturnToMenu();
        }
        public void ReturnToSetup() => Flow.ReturnToSetup();
        public void ManualPause() => Flow.Pause(PauseReason.Manual, Now);
        public void Interrupt()
        {
            CancelEndingPresentation();
            Flow.Interrupt(Now);
        }

        private void CompleteRound()
        {
            GameState outcome = Flow.Outcome.Value;
            bool canPresent = outcome != GameState.Interrupted && EndingPresentationStarted != null && !PlayBlock.HasValue &&
                sessionMonitor.TryGetHeadPose(out endingHeadPose);
            statistics?.Complete();
            puzzleDirector?.ClearRound();
            if (canPresent)
                endingPresentationDeadline = Now + 2;
            Flow.ShowResults();
            if (canPresent)
                EndingPresentationStarted?.Invoke(outcome);
        }

        private bool CanContinueEndingPresentation()
        {
            if (Flow.State != GameState.Results || Now >= endingPresentationDeadline ||
                sessionMonitor.BlockingReason.HasValue || !sessionMonitor.TryGetHeadPose(out Pose head))
                return false;
            return (head.position - endingHeadPose.position).sqrMagnitude <= 0.06f * 0.06f &&
                Quaternion.Angle(head.rotation, endingHeadPose.rotation) <= 12f;
        }

        private void CancelEndingPresentation()
        {
            if (endingPresentationDeadline == 0)
                return;
            endingPresentationDeadline = 0;
            EndingPresentationCancelled?.Invoke();
        }

        private void OnDisable() => CancelEndingPresentation();

        public void ConfirmDebugRoom()
        {
            if (roomSetup == null && DebugRoomAvailable)
                Flow.ConfirmRoom(debugRound: true);
        }

        internal void LogInputAction(string action) => sessionMonitor?.LogInputAction(action);

        public bool HasTrackedHead => sessionMonitor != null && sessionMonitor.HasTrackedHead;
        internal RoomSetupController RoomSetup => roomSetup;
        public bool RequiresPreparedRoom => roomSetup != null;
        public bool CanPlay => !PlayBlock.HasValue;
        public FirstRoundTraining Training => training;
        public StatisticsRecorder Statistics => statistics;
        public PauseReason? PlayBlock
        {
            get
            {
                if (sessionMonitor == null)
                    return PauseReason.Tracking;
                if (sessionMonitor.BlockingReason is PauseReason reason)
                    return reason;
                return roomSetup != null && !roomSetup.IsConfirmedRoomSafe() ? PauseReason.Boundary : (PauseReason?)null;
            }
        }

        public void ConfirmPreparedRoom()
        {
            if (roomSetup != null && roomSetup.IsConfirmedRoomSafe(fresh: true))
                Flow.ConfirmRoom(debugRound: puzzleDirector == null && DebugRoomAvailable);
        }

        public void StartRound()
        {
            if (Flow.State != GameState.Ready || !CanPlay || (training != null && !training.CanStart) ||
                (roomSetup != null && !roomSetup.IsConfirmedRoomSafe(fresh: true)))
            {
                LogInputAction($"Запуск отклонён: {PlayBlock?.ToString() ?? Flow.State.ToString()}.");
                return;
            }
            if (puzzleDirector != null && !Flow.IsDebugRound && !puzzleDirector.Prepare(roomSetup?.ConfirmedPlan))
            {
                LogInputAction("Запуск отклонён: головоломки не готовы.");
                return;
            }
            Flow.Start(Now);
            LogInputAction($"«Запустить»: {Flow.State}.");
        }

        public void Resume()
        {
            if (CanPlay && (roomSetup == null || roomSetup.IsConfirmedRoomSafe(fresh: true)))
                Flow.Resume(Now);
        }

        public void OnXrBlocked(PauseReason reason)
        {
            CancelEndingPresentation();
            Flow?.Pause(reason, Now);
        }

        public void DebugPenalty() => ConfirmDebugAnswer(AnswerOutcome.Incorrect);
        public void DebugSolve() => ConfirmDebugAnswer(AnswerOutcome.GenuineSolved);
        public void DebugReject() => ConfirmDebugAnswer(AnswerOutcome.FalseRejected);

        private void ConfirmDebugAnswer(AnswerOutcome answer)
        {
            if (DebugRoomAvailable && Flow.IsDebugRound && CanPlay)
                Flow.Submit(Guid.NewGuid().ToString("N"), answer, Now);
        }

        public void ExitGame()
        {
            if (Flow.State != GameState.MainMenu)
                return;

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
