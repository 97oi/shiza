using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class UIController : MonoBehaviour
    {
        [SerializeField] private GameFlowController controller;
        [SerializeField] private SettingsService settings;
        [SerializeField] private StageOneText text;
        [SerializeField] private Transform headAnchor;
        [SerializeField] private RoomTablet tablet;
        [SerializeField] private RoomSetupController roomController;
        [SerializeField] private GameObject tabletRecall;

        [SerializeField] private GameObject mainMenu;
        [SerializeField] private GameObject rules;
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private GameObject[] rulePages;
        [SerializeField] private Button previousRulePage;
        [SerializeField] private Button nextRulePage;
        [SerializeField] private TMP_Text rulePageNumber;
        [SerializeField] private GameObject[] settingsPages;
        [SerializeField] private Button[] settingsTabs;
        private int rulePage;
        [SerializeField] private GameObject roomSetup;
        [SerializeField] private GameObject ready;
        [SerializeField] private GameObject pause;
        [SerializeField] private GameObject results;

        [SerializeField] private Button startRoundButton;
        [SerializeField] private Button replayTrainingButton;
        [SerializeField] private Button nextTrainingButton;
        [SerializeField] private Button skipTrainingButton;
        [SerializeField] private Button resumeButton;
        [SerializeField] private TMP_Text readyStatus;
        [SerializeField] private TMP_Text pauseStatus;
        [SerializeField] private TMP_Text outcome;
        [SerializeField] private TMP_Text resultSummary;
        [SerializeField] private Slider master;
        [SerializeField] private Slider ambience;
        [SerializeField] private Slider horrorVolume;
        [SerializeField] private Slider puzzleVolume;
        [SerializeField] private Slider horrorIntensity;
        [SerializeField] private Toggle insects;
        [SerializeField] private Toggle visualEffects;
        [SerializeField] private Toggle haptics;
        [SerializeField] private Toggle leftHanded;
        [SerializeField] private Slider journalHeight;
        [SerializeField] private TMP_Text journalHeightLabel;
        [SerializeField] private Toggle rightHanded;

        private enum Overlay { None, Rules, Settings }
        private Overlay overlay;
        private GameObject[] panels;
        private GameFlowModel flow;

        private void Start()
        {
            Debug.Log($"[SCHIZOPHASIA][Startup] RoomTablet direct v56, build={Application.buildGUID}", this);
            if (controller == null || controller.Flow == null || tablet == null || !tablet.enabled ||
                headAnchor == null || mainMenu == null || !mainMenu.transform.IsChildOf(tablet.transform))
            {
                Debug.LogError($"[SCHIZOPHASIA][Startup] Ошибка привязки. Flow={controller?.Flow != null}, " +
                    $"tablet={tablet}, head={headAnchor}, main={mainMenu}", this);
                enabled = false;
                return;
            }

            panels = new[] { mainMenu, rules, settingsPanel, roomSetup, ready, pause, results };
            flow = controller.Flow;
            tablet.Bind(controller, roomController, headAnchor, tabletRecall, this);
            flow.StateChanged += OnStateChanged;
            controller.EndingPresentationCancelled += RefreshPanel;

            RefreshPanel();
            Debug.Log($"[SCHIZOPHASIA][Startup] state={flow.State}, tablet={tablet.isActiveAndEnabled}, " +
                $"page={mainMenu.activeSelf}, head={headAnchor.name}", this);
        }

        private void LateUpdate()
        {
            if (flow.State == GameState.Ready)
            {
                var blocked = controller.PlayBlock;
                var training = controller.Training;
                bool needsTraining = training != null && !training.CanStart;
                startRoundButton.gameObject.SetActive(!needsTraining);
                startRoundButton.interactable = !blocked.HasValue;
                if (nextTrainingButton != null)
                    nextTrainingButton.gameObject.SetActive(needsTraining);
                if (skipTrainingButton != null)
                    skipTrainingButton.gameObject.SetActive(needsTraining);
                if (replayTrainingButton != null)
                    replayTrainingButton.gameObject.SetActive(training != null && training.CompletedBefore && !needsTraining);
                string instruction = text.Ready;
                if (needsTraining)
                    instruction = training.Instruction;
                else if (training != null)
                    instruction = "Нажми «Запустить», чтобы начать раунд.";
                if (blocked.HasValue)
                    instruction = PauseMessage(blocked.Value);
                if (readyStatus.text != instruction)
                    readyStatus.SetText(instruction);
            }
            else if (flow.State == GameState.Paused && overlay == Overlay.None)
            {
                var blocked = controller.PlayBlock;
                resumeButton.interactable = !blocked.HasValue;
                string message = PauseMessage(blocked ?? flow.PauseCause);
                if (pauseStatus.text != message)
                    pauseStatus.SetText(message);
            }
        }

        private void OnDestroy()
        {
            if (controller != null)
                controller.EndingPresentationCancelled -= RefreshPanel;
            if (flow != null)
                flow.StateChanged -= OnStateChanged;
        }

        public void OpenRules()
        {
            if (flow.State == GameState.MainMenu)
            {
                SetRulePage(0);
                SetOverlay(Overlay.Rules);
                controller.LogInputAction("Открыты правила.");
            }
        }

        public void OpenSettings()
        {
            controller.LogInputAction($"Настройки: вызван обработчик, состояние {flow.State}.");
            if (flow.State == GameState.MainMenu || flow.State == GameState.Paused)
            {
                master.SetValueWithoutNotify(settings.Master);
                ambience.SetValueWithoutNotify(settings.Ambience);
                horrorVolume.SetValueWithoutNotify(settings.HorrorVolume);
                puzzleVolume.SetValueWithoutNotify(settings.PuzzleVolume);
                horrorIntensity.SetValueWithoutNotify(settings.HorrorIntensity);
                insects.SetIsOnWithoutNotify(settings.Insects);
                visualEffects.SetIsOnWithoutNotify(settings.VisualEffects);
                haptics.SetIsOnWithoutNotify(settings.Haptics);
                leftHanded.SetIsOnWithoutNotify(settings.LeftHanded);
                if (rightHanded != null)
                    rightHanded.SetIsOnWithoutNotify(!settings.LeftHanded);
                journalHeight.SetValueWithoutNotify(settings.JournalHeight);
                UpdateJournalHeightLabel();
                OpenSettingsPage(0);
                SetOverlay(Overlay.Settings);
            }
        }

        public void PreviousRulePage() => SetRulePage(rulePage - 1);

        public void NextRulePage() => SetRulePage(rulePage + 1);

        private void SetRulePage(int index)
        {
            if (rulePages == null || rulePages.Length == 0)
                return;
            rulePage = Mathf.Clamp(index, 0, rulePages.Length - 1);
            for (int i = 0; i < rulePages.Length; i++)
                rulePages[i].SetActive(i == rulePage);
            previousRulePage.interactable = rulePage > 0;
            nextRulePage.interactable = rulePage < rulePages.Length - 1;
            rulePageNumber.SetText($"{rulePage + 1} / {rulePages.Length}");
        }

        public void OpenSettingsPage(int index)
        {
            if (settingsPages == null || index < 0 || index >= settingsPages.Length)
                return;
            for (int i = 0; i < settingsPages.Length; i++)
            {
                settingsPages[i].SetActive(i == index);
                settingsTabs[i].interactable = i != index;
            }
        }

        public void SetJournalHeight(float value)
        {
            settings.SetJournalHeight(value);
            UpdateJournalHeightLabel();
        }

        private void UpdateJournalHeightLabel()
        {
            int centimeters = Mathf.RoundToInt(settings.JournalHeight * 100f);
            string value = centimeters > 0 ? "+" + centimeters : centimeters.ToString();
            journalHeightLabel.SetText($"Высота журнала: {value} см");
        }

        public void SelectLeftHand(bool selected)
        {
            if (selected) settings.SetLeftHanded(true);
        }

        public void SelectRightHand(bool selected)
        {
            if (selected) settings.SetLeftHanded(false);
        }

        public void CloseOverlay()
        {
            settings.Flush();
            SetOverlay(Overlay.None);
        }

        public void Recenter()
        {
            if (tablet != null && tablet.gameObject.activeInHierarchy)
                tablet.Recall();
        }

        private static string FormatSeconds(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

        private void SetOverlay(Overlay next)
        {
            overlay = next;
            RefreshPanel();
        }

        private void OnStateChanged()
        {
            overlay = Overlay.None;
            RefreshPanel();
        }

        private void RefreshPanel()
        {
            var panel = overlay switch
            {
                Overlay.Rules => rules,
                Overlay.Settings => settingsPanel,
                _ => flow.State switch
                {
                    GameState.MainMenu => mainMenu,
                    GameState.RoomSetup => roomSetup,
                    GameState.Ready => ready,
                    GameState.Paused => pause,
                    GameState.Results => controller.IsEndingPresentation ? null : results,
                    _ => null
                }
            };
            foreach (var view in panels)
                view.SetActive(view == panel);
            if (flow.State == GameState.Results)
                RefreshResults();
            tablet.Show(panel != null);
            controller.LogInputAction($"Планшет: {panel?.name ?? "скрыт"}.");
        }

        private void RefreshResults()
        {
            var record = flow.IsDebugRound ? null : controller.Statistics?.LastCompleted;
            string recordedOutcome = record?.outcome;
            GameState? currentOutcome = Enum.TryParse(recordedOutcome, out GameState state) ? state : flow.Outcome;
            outcome.SetText(currentOutcome switch
            {
                GameState.Victory => text.Victory,
                GameState.Defeat => text.Defeat,
                _ => text.Interrupted
            });
            resultSummary.SetText(string.Format(text.ResultFormat, record?.solved ?? flow.Solved, record?.required ?? flow.RequiredSolutions,
                record?.rejected ?? flow.Rejected, record?.errors ?? flow.Errors, (int)(record?.penaltySeconds ?? flow.Clock.PenaltySeconds),
                FormatSeconds((int)Math.Floor(record?.activeSeconds ?? flow.Clock.ActiveElapsed)),
                FormatSeconds((int)Math.Ceiling(record?.remainingSeconds ?? flow.Clock.Remaining))));
        }

        private string PauseMessage(PauseReason reason) => reason switch
        {
            PauseReason.Focus => text.FocusLost,
            PauseReason.Tracking => text.TrackingLost,
            PauseReason.Boundary => text.BoundaryExceeded,
            PauseReason.SystemBoundary => "Вернись внутрь безопасной границы.",
            _ => text.ManualPause
        };
    }
}
