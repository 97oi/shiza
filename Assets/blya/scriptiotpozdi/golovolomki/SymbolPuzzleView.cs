using UnityEngine;

namespace Schizophasia
{
    public sealed class SymbolPuzzleView : PrototypePuzzleView
    {
        [SerializeField] private SymbolRing[] rings;
        [SerializeField] private Transform[] sourceMarks;
        [SerializeField] private Transform[] glyphs;
        private SymbolPuzzleDefinition definition;
        protected override string Title => "Символьные кольца";
        protected override string Hint => "От внешнего к внутреннему";
        public bool CanTurn => CanEdit;

        protected override bool Busy
        {
            get
            {
                foreach (SymbolRing ring in rings)
                    if (ring.Held)
                        return true;
                return false;
            }
        }

        protected override string Answer
        {
            get
            {
                if (definition == null)
                    return "";
                var code = new char[rings.Length];
                for (int i = 0; i < rings.Length; i++)
                    code[i] = (char)('0' + definition.Rings[i][rings[rings.Length - 1 - i].Selection]);
                return new string(code);
            }
        }

        protected override void Initialize(PuzzleDefinition data)
        {
            definition = (SymbolPuzzleDefinition)data;
            for (int i = 0; i < rings.Length; i++)
            {
                rings[rings.Length - 1 - i].Initialize(this, definition.Rings[i], glyphs);
                Instantiate(glyphs[definition.Source[i]], sourceMarks[i], false);
            }
        }

        public void TurnWithRay(int index)
        {
            if (!CanEdit || Busy || index < 0 || index >= rings.Length)
                return;
            rings[index].Step();
            Changed();
        }

        public void PressCenter()
        {
            if (ConfirmationPending)
                Confirm();
            else
                RequestConfirmation();
        }

        internal void RingChanged() => Changed();

        protected override void RefreshControls()
        {
            foreach (SymbolRing ring in rings)
                ring.SetInteractable(CanEdit);
        }
    }
}
