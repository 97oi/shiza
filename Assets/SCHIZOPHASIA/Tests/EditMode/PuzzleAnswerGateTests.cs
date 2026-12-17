using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class PuzzleAnswerGateTests
    {
        [Test]
        public void SameInputCannotConfirmTwiceInOneFrame()
        {
            var gate = new PuzzleAnswerGate();
            Assert.That(gate.Press("a", "1", false, 1), Is.False);
            Assert.That(gate.Press("a", "1", false, 1), Is.False);
            Assert.That(gate.Press("a", "1", false, 2), Is.True);
            Assert.That(gate.Press("a", "1", false, 2), Is.False);
        }

        [Test]
        public void ChangedAnswerTargetOrInputRequiresFreshConfirmation()
        {
            var gate = new PuzzleAnswerGate();
            Assert.That(gate.Press("a", "1", true, 1), Is.False);
            Assert.That(gate.Press("b", "1", true, 2), Is.False);
            Assert.That(gate.Press("b", "2", true, 3), Is.False);
            Assert.That(gate.Press("b", "2", false, 4), Is.False);
            Assert.That(gate.Press("b", "2", false, 5), Is.True);
        }

        [Test]
        public void LosingWristTrackingCancelsOnlyTheWatchConfirmation()
        {
            var gate = new PuzzleAnswerGate();
            Assert.That(gate.Press("a", "1", true, 1), Is.False);
            gate.CancelWatch();
            Assert.That(gate.Press("a", "1", true, 2), Is.False);
            Assert.That(gate.Press("a", "1", false, 3), Is.False);
            gate.CancelWatch();
            Assert.That(gate.Press("a", "1", false, 4), Is.True);
        }

        [Test]
        public void PausedOrExpiredConfirmationCannotSubmit()
        {
            var gate = new PuzzleAnswerGate();
            Assert.That(gate.Press("a", "1", false, 1), Is.False);
            gate.Clear();
            Assert.That(gate.Press("a", "1", false, 2), Is.False);
            Assert.That(gate.Press("a", "1", false, 8), Is.False);
            Assert.That(gate.Press("a", "1", false, 9), Is.True);
        }
    }
}
