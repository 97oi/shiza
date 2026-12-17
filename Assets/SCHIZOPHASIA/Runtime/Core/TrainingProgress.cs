namespace Schizophasia
{
    public enum TrainingStep { OpenJournal, SetHeight, TurnPage, InspectWatch, Ready }

    public sealed class TrainingProgress
    {
        public TrainingStep Step { get; private set; }

        public void Reset(bool completed) => Step = completed ? TrainingStep.Ready : TrainingStep.OpenJournal;

        public bool Advance()
        {
            if (Step == TrainingStep.Ready)
                return false;
            Step++;
            return true;
        }

        public void Skip() => Step = TrainingStep.Ready;
    }
}
