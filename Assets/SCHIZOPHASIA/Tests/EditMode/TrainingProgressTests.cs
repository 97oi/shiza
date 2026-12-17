using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class TrainingProgressTests
    {
        [Test]
        public void MainPanelCanAdvanceAllStepsWithoutGestures()
        {
            var training = new TrainingProgress();
            training.Reset(false);
            Assert.That(training.Advance(), Is.True);
            Assert.That(training.Step, Is.EqualTo(TrainingStep.SetHeight));
            Assert.That(training.Advance(), Is.True);
            Assert.That(training.Step, Is.EqualTo(TrainingStep.TurnPage));
            Assert.That(training.Advance(), Is.True);
            Assert.That(training.Step, Is.EqualTo(TrainingStep.InspectWatch));
            Assert.That(training.Advance(), Is.True);
            Assert.That(training.Step, Is.EqualTo(TrainingStep.Ready));
            Assert.That(training.Advance(), Is.False);
        }

        [Test]
        public void PreviouslyCompletedTutorialCanBeSkippedOrReplayed()
        {
            var training = new TrainingProgress();
            training.Reset(true);
            Assert.That(training.Step, Is.EqualTo(TrainingStep.Ready));
            training.Reset(false);
            Assert.That(training.Step, Is.EqualTo(TrainingStep.OpenJournal));
            training.Skip();
            Assert.That(training.Step, Is.EqualTo(TrainingStep.Ready));
        }
    }
}
