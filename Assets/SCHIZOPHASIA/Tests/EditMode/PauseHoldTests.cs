using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class PauseHoldTests
    {
        [Test]
        public void TapDoesNotPauseAndHoldTriggersOnlyOnce()
        {
            var input = new PauseHold();
            Assert.That(input.Update(true, true, 0, 0.8), Is.False);
            Assert.That(input.Update(false, true, 0.2, 0.8), Is.False);
            Assert.That(input.Update(true, true, 1, 0.8), Is.False);
            Assert.That(input.Update(true, true, 1.6, 0.8), Is.False);
            Assert.That(input.Update(true, true, 1.9, 0.8), Is.True);
            Assert.That(input.Update(true, true, 3, 0.8), Is.False);
        }

        [Test]
        public void ContinuouslyHeldInputDoesNotPauseAgainAfterResume()
        {
            var input = new PauseHold();
            Assert.That(input.Update(true, false, 1, 0.8), Is.False);
            Assert.That(input.Update(true, true, 10, 0.8), Is.False);
            Assert.That(input.Update(false, true, 11, 0.8), Is.False);
            Assert.That(input.Update(true, true, 12, 0.8), Is.False);
            Assert.That(input.Update(true, true, 13, 0.8), Is.True);
        }
    }
}
