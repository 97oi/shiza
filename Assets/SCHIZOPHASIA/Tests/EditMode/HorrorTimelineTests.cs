using NUnit.Framework;

namespace Schizophasia.Tests
{
    public sealed class HorrorTimelineTests
    {
        [TestCase(0, 0)]
        [TestCase(119, 0)]
        [TestCase(120, 1)]
        [TestCase(300, 2)]
        [TestCase(480, 3)]
        public void StageUsesActiveTime(double elapsed, int expected)
        {
            var horror = new HorrorTimeline();
            horror.Update(elapsed, 600);
            Assert.That(horror.Stage, Is.EqualTo(expected));
        }

        [Test]
        public void ReliefRefreshesWithoutStacking()
        {
            var horror = new HorrorTimeline();
            horror.Solve(200);
            horror.Solve(230);
            horror.Update(240, 600);
            Assert.That(horror.InRelief, Is.True);
            Assert.That(horror.Intensity, Is.LessThan(.25f));
            horror.Update(270, 600);
            Assert.That(horror.InRelief, Is.False);
            Assert.That(horror.Intensity, Is.GreaterThan(.5f));
        }

        [Test]
        public void DecayIsContinuousAtStageBoundary()
        {
            var horror = new HorrorTimeline();
            horror.Update(149.99, 300);
            float before = horror.Decay;
            horror.Update(150, 300);
            Assert.That(horror.Stage, Is.EqualTo(2));
            Assert.That(horror.Decay, Is.EqualTo(before).Within(.0001));
        }
    }
}
