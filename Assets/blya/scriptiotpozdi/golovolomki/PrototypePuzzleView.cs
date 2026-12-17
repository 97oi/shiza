using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Schizophasia
{
    public abstract class PrototypePuzzleView : MonoBehaviour, IWatchPuzzleAnswer
    {
        [SerializeField] private TMP_Text status;
        [SerializeField] private Button inspect;
        [SerializeField] private Button solve;
        [SerializeField] private Button answer;
        [SerializeField] private Button next;
        [SerializeField] private GameObject controls;
        [SerializeField] private GameObject confirmation;
        private PuzzleDirector director;
        private PuzzleInstance puzzle;
        private bool canRotate;
        private string confirmationId;
        private string confirmationValue;
        private double confirmationStarted;
        private TMP_Text answerLabel;

        protected bool CanUse => director != null && director.AllowsPuzzleInput;
        protected bool CanEdit => CanUse && puzzle.Status == PuzzleStatus.Solving && !ConfirmationPending;
        protected abstract string Title { get; }
        protected bool ConfirmationPending => confirmationId != null &&
            Time.unscaledTimeAsDouble - confirmationStarted <= 5;
        protected abstract string Answer { get; }
        protected virtual string Hint => "";
        protected virtual bool Busy => false;
        protected virtual bool UsesWatch => false;
        public string WatchAnswer => UsesWatch && CanEdit && !Busy ? Answer : null;

        protected void Focus() => director?.Focus(puzzle);

        public void FocusAndInspect()
        {
            if (!CanUse)
                return;
            Focus();
            Inspect();
        }

        internal void Bind(PuzzleDirector owner, PuzzleInstance instance, bool rotate)
        {
            director = owner;
            puzzle = instance;
            canRotate = rotate;
            answerLabel = answer.GetComponentInChildren<TMP_Text>(true);
            Initialize(instance.Definition);
            Refresh();
        }

        protected abstract void Initialize(PuzzleDefinition definition);
        protected abstract void RefreshControls();

        public void Inspect()
        {
            if (CanUse)
                director.Inspect(puzzle);
            Refresh();
        }

        public void BeginSolving()
        {
            if (CanUse)
                director.BeginSolving(puzzle);
            Refresh();
        }

        public void RequestConfirmation()
        {
            if (UsesWatch)
                return;
            if (ConfirmationPending)
            {
                Confirm();
                return;
            }
            if (!CanEdit || Busy || string.IsNullOrEmpty(Answer))
                return;
            confirmationId = Guid.NewGuid().ToString("N");
            confirmationValue = Answer;
            confirmationStarted = Time.unscaledTimeAsDouble;
            StartCoroutine(ExpireConfirmation(confirmationId));
            Refresh();
        }

        private System.Collections.IEnumerator ExpireConfirmation(string id)
        {
            yield return new WaitForSecondsRealtime(5f);
            if (confirmationId == id)
                CancelConfirmation();
        }

        protected virtual void OnIncorrectAnswer() { }

        public void CancelConfirmation()
        {
            confirmationId = null;
            Refresh();
        }

        public void Confirm()
        {
            if (!CanUse || !ConfirmationPending || Busy || confirmationValue != Answer ||
                Time.unscaledTimeAsDouble - confirmationStarted < 0.25)
                return;
            string id = confirmationId;
            confirmationId = null;
            AnswerOutcome? outcome = director.Confirm(puzzle, id, PuzzleDecision.Answer, Answer);
            if (outcome == AnswerOutcome.Incorrect)
                OnIncorrectAnswer();
            if (outcome == AnswerOutcome.GenuineSolved)
                return;
            Refresh();
        }

        public void NextPuzzle()
        {
            if (CanUse && !Busy && confirmationId == null)
                director.Rotate();
        }

        protected void Changed() => Refresh();

        protected void Refresh()
        {
            if (director == null)
                return;
            bool solving = puzzle.Status == PuzzleStatus.Solving;
            bool confirming = ConfirmationPending;
            inspect.gameObject.SetActive(true);
            solve.gameObject.SetActive(false);
            controls.SetActive(solving);
            confirmation.SetActive(false);
            next.gameObject.SetActive(canRotate && !confirming && !Busy);
            answer.gameObject.SetActive(solving && !UsesWatch);
            answer.interactable = confirming || (!Busy && !string.IsNullOrEmpty(Answer));
            status.gameObject.SetActive(false);
            if (answerLabel != null && !UsesWatch)
                answerLabel.SetText(confirming ? "Ещё раз" : "ОК");
            RefreshControls();
        }

        protected virtual void OnEnable() => Refresh();

        protected virtual void OnDisable()
        {
            confirmationId = null;
        }
    }
}
