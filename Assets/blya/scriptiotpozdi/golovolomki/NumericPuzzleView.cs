using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class NumericPuzzleView : MonoBehaviour, IWatchPuzzleAnswer
    {
        [SerializeField] private TMP_Text sequence;
        [SerializeField] private TMP_Text feedback;
        [SerializeField] private GameObject pieces;
        [SerializeField] private NumericFragment[] fragments;
        [SerializeField] private Transform socket;
        [SerializeField] private Button reset;
        [SerializeField, Min(0.01f)] private float snapRadius = 0.065f;
        [SerializeField, Min(0.2f)] private float recoveryDistance = 0.70f;
        [SerializeField] private GameObject confirmation;
        [SerializeField] private GameObject rotation;
        [SerializeField] private Button inspect;
        [SerializeField] private Button solve;
        [SerializeField] private Button answer;

        private PuzzleDirector director;
        private PuzzleInstance puzzle;
        private NumericFragment attached;
        private string confirmationId;

        public string WatchAnswer => director != null && director.AllowsPuzzleInput && Editable &&
            attached != null && !HasHeldFragment() ? attached.Value.ToString(CultureInfo.InvariantCulture) : null;

        internal void Focus() => director?.Focus(puzzle);

        public void FocusAndInspect()
        {
            if (director == null || !director.AllowsPuzzleInput)
                return;
            Focus();
            Inspect();
        }

        internal void Bind(PuzzleDirector owner, PuzzleInstance instance, bool canRotate)
        {
            director = owner;
            puzzle = instance;
            var definition = (NumericSequencePuzzle)instance.Definition;
            for (int i = 0; i < fragments.Length; i++)
                fragments[i].Bind(this, definition.Choices[i]);
            rotation.SetActive(canRotate);
            Refresh();
        }

        public void Inspect()
        {
            director.Inspect(puzzle);
            Refresh();
        }

        public void BeginSolving()
        {
            if (puzzle.Status == PuzzleStatus.Inspected)
                director.BeginSolving(puzzle);
            Refresh();
        }

        public void ResetFragments()
        {
            if (!Editable || HasHeldFragment())
                return;
            attached = null;
            foreach (NumericFragment fragment in fragments)
                fragment.ReturnToTray();
            feedback.SetText("");
            Refresh();
        }

        internal void SelectFragment(NumericFragment fragment)
        {
            if (!Editable || HasHeldFragment())
                return;
            Focus();
            if (fragment == attached)
            {
                DetachFragment(fragment);
                fragment.ReturnToTray();
            }
            else
                AttachFragment(fragment);
        }

        internal void DetachFragment(NumericFragment fragment)
        {
            if (attached != fragment)
                return;
            attached = null;
            feedback.SetText("");
            Refresh();
        }

        internal void ReleaseFragment(NumericFragment fragment)
        {
            if (Editable && Vector3.Distance(fragment.transform.position, socket.position) <= snapRadius)
            {
                Focus();
                AttachFragment(fragment);
            }
            else
                fragment.ReturnToTray();
            Refresh();
        }

        internal bool IsLost(Vector3 position) =>
            position.y < transform.position.y - 0.20f ||
            (position - transform.position).sqrMagnitude > recoveryDistance * recoveryDistance;

        private void AttachFragment(NumericFragment fragment)
        {
            if (attached != null && attached != fragment)
                attached.ReturnToTray();
            attached = fragment;
            fragment.MoveTo(socket);
            feedback.SetText("");
            Refresh();
        }

        private bool HasHeldFragment()
        {
            foreach (NumericFragment fragment in fragments)
                if (fragment.IsHeld)
                    return true;
            return false;
        }

        public void RequestAnswer()
        {
            if (!Editable || attached == null || HasHeldFragment())
                return;
            confirmationId = Guid.NewGuid().ToString("N");
            feedback.SetText("Подтвердить ответ?");
            Refresh();
        }

        public void CancelConfirmation()
        {
            confirmationId = null;
            feedback.SetText("");
            Refresh();
        }

        public void Confirm()
        {
            string id = confirmationId;
            if (id == null || attached == null)
                return;
            confirmationId = null;
            string value = attached.Value.ToString(CultureInfo.InvariantCulture);
            var result = director.Confirm(puzzle, id, PuzzleDecision.Answer, value);
            if (result == AnswerOutcome.GenuineSolved)
                return;
            feedback.SetText(result == AnswerOutcome.Incorrect ? "Ошибка  −30 с" : "");
            Refresh();
        }

        public void NextPuzzle()
        {
            if (confirmationId == null)
                director.Rotate();
        }

        private bool Editable => director != null && director.AllowsPuzzleInput &&
            puzzle.Status == PuzzleStatus.Solving && confirmationId == null;

        private void OnDisable()
        {
            if (confirmationId != null)
                CancelConfirmation();
        }

        private void Refresh()
        {
            bool discovered = puzzle.Status == PuzzleStatus.Inspected || puzzle.Status == PuzzleStatus.Solving;
            bool confirming = confirmationId != null;
            var definition = (NumericSequencePuzzle)puzzle.Definition;
            sequence.SetText(discovered ? definition.Sequence : "");
            inspect.gameObject.SetActive(true);
            solve.gameObject.SetActive(false);
            pieces.SetActive(puzzle.Status == PuzzleStatus.Solving);
            foreach (NumericFragment fragment in fragments)
                fragment.SetInteractive(Editable);
            confirmation.SetActive(confirming);
            answer.gameObject.SetActive(false);
            reset.gameObject.SetActive(false);
            answer.interactable = attached != null;
        }
    }
}
