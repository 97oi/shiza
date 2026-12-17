using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Schizophasia.Tests
{
    // The test assembly can use the engine but Unity forbids referencing its predefined Assembly-CSharp.
    public sealed class RoomPlacementTests
    {
        private static Type RuntimeType(string name) =>
            Type.GetType("Schizophasia." + name + ", Assembly-CSharp", throwOnError: true);

        [TestCase(1.40f)]
        [TestCase(1.65f)]
        [TestCase(1.90f)]
        public void MemoryTrayAndGridStayWithinStandingReach(float eyes)
        {
            var type = RuntimeType("RoomPlacementSettings");
            var settings = ScriptableObject.CreateInstance(type);
            try
            {
                var size = (Vector3)type.GetField("FreeSpaceSize").GetValue(settings);
                float y = (float)type.GetMethod("PreferredRootHeight").Invoke(settings,
                    new object[] { PuzzlePlacement.FreeSpace, eyes, size.y });
                Assert.That(y, Is.EqualTo(eyes - .44f).Within(.001f));
                var shoulder = new Vector3(0, eyes - .29f, .355f);
                foreach (float height in new[] { .015f, .065f, .14f, size.y })
                {
                    var farCorner = new Vector3(size.x / 2, y + height, -size.z / 2);
                    Assert.IsTrue((bool)type.GetMethod("CanReach").Invoke(settings, new object[] { shoulder, farCorner }));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [TestCase("TABLE", true)]
        [TestCase("STORAGE", true)]
        [TestCase("TABLE, BED", false)]
        [TestCase("STORAGE, COUCH", false)]
        [TestCase("FLOOR", false)]
        [TestCase("OTHER", false)]
        public void FurnitureLabelsLimitWorkSurfaces(string labels, bool expected)
        {
            var supports = RuntimeType("RoomPlacement").GetMethod("IsWorkSurfaceLabel");
            Type label = supports.GetParameters()[0].ParameterType;
            Assert.That(supports.Invoke(null, new[] { Enum.Parse(label, labels) }), Is.EqualTo(expected));
        }

        [TestCase(0, true)]
        [TestCase(2, false)]
        public void VirtualSurfaceCannotFloatAboveBed(float lateralDistance, bool expected)
        {
            var method = RuntimeType("RoomPlacement").GetMethod("OverlapsFootprint");
            var rotation = Quaternion.Euler(0, 30, 0);
            var bedPose = Matrix4x4.TRS(new Vector3(2f, .22f, 4f), rotation, Vector3.one);
            var bed = new Bounds(Vector3.zero, new Vector3(1.50f, .44f, 2f));
            Vector3 center = bedPose.MultiplyPoint3x4(new Vector3(lateralDistance, 1f, 0));
            Assert.That(method.Invoke(null, new object[] { bed, bedPose, center, Vector3.one * .21f, Quaternion.identity }),
                Is.EqualTo(expected));
        }

        [Test]
        public void InclinedSurfaceCannotSupportAHorizontalPuzzleWithVisibleGap()
        {
            Type surfaceType = RuntimeType("RoomPlacement").GetNestedType("Surface", System.Reflection.BindingFlags.NonPublic);
            var tilt = Quaternion.Euler(12, 0, 0);
            object surface = Activator.CreateInstance(surfaceType, new object[]
                { Vector3.zero, tilt * Vector3.right, tilt * Vector3.forward, .3f, .3f, null });
            var fit = surfaceType.GetMethod("Fits");
            Assert.That(fit.Invoke(surface, new object[]
                { Vector3.zero, new Vector3(.28f, .15f, .28f), Quaternion.identity, .02f }), Is.False);
        }

        [TestCase(0, true)]
        [TestCase(45, false)]
        public void TabletopChecksTheRotatedWorkspaceFootprint(float angle, bool expected)
        {
            Type surfaceType = RuntimeType("RoomPlacement").GetNestedType("Surface", System.Reflection.BindingFlags.NonPublic);
            object surface = Activator.CreateInstance(surfaceType, new object[]
                { Vector3.zero, Vector3.right, Vector3.forward, .25f, .25f, null });
            var fits = surfaceType.GetMethod("Fits");
            object[] args = { Vector3.zero, new Vector3(.32f, .29f, .32f), Quaternion.Euler(0, angle, 0), .06f };
            Assert.That(fits.Invoke(surface, args), Is.EqualTo(expected));
        }

        [TestCase(1.25f)]
        [TestCase(1.55f)]
        [TestCase(1.70f)]
        [TestCase(1.90f)]
        [TestCase(2.05f)]
        public void StandingHeightFitsEntireWorkspaceAcrossPlayerHeights(float eyeHeight)
        {
            var settings = ScriptableObject.CreateInstance(RuntimeType("RoomPlacementSettings"));
            try
            {
                var type = settings.GetType();
                var rootHeight = type.GetMethod("PreferredRootHeight");
                var fits = type.GetMethod("FitsWorkingHeight");
                foreach (PuzzlePlacement category in Enum.GetValues(typeof(PuzzlePlacement)))
                {
                    float volume = category == PuzzlePlacement.FreeSpace ? .38f : .29f;
                    float root = (float)rootHeight.Invoke(settings, new object[] { category, eyeHeight, volume });
                    Assert.That(root, Is.GreaterThan(.50f));
                    Assert.That(fits.Invoke(settings, new object[] { eyeHeight, root + .02f, root + volume }), Is.True);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(settings); }
        }

        [Test]
        public void ComfortableCenterDoesNotExcuseAnUnreachableEdgeOrLowTable()
        {
            var settings = ScriptableObject.CreateInstance(RuntimeType("RoomPlacementSettings"));
            try
            {
                var type = settings.GetType();
                var height = type.GetMethod("FitsWorkingHeight");
                Assert.That(height.Invoke(settings, new object[] { 1.70f, .62f, .89f }), Is.False);
                Assert.That(height.Invoke(settings, new object[] { 1.70f, 1.20f, 1.62f }), Is.False);
                var reach = type.GetMethod("CanReach");
                var shoulder = new Vector3(0, 1.40f, 0);
                Assert.That(reach.Invoke(settings, new object[] { shoulder, new Vector3(0, 1.16f, .52f) }), Is.True);
                Assert.That(reach.Invoke(settings, new object[] { shoulder, new Vector3(.20f, 1.01f, .69f) }), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(settings); }
        }

        [Test]
        public void StandingReferenceUsesTheFloorAtThePlayerPosition()
        {
            var floor = RuntimeType("RoomPlacementSettings").GetMethod("FloorHeightAt");
            var point = new Vector3(3, 10, 4);
            var normal = new Vector3(-.10f, 1, 0).normalized;
            float height = (float)floor.Invoke(null, new object[] { point, normal, new Vector3(5, 50, 4) });
            Assert.That(height, Is.EqualTo(10.2f).Within(.0001f));
        }

        private static object Obstacle(Vector3 center, Vector3 size, float yaw)
        {
            var kind = Enum.Parse(RuntimeType("RoomObjectKind"), "Obstacle");
            return Activator.CreateInstance(RuntimeType("RoomLocalShape"), Guid.NewGuid(), null, kind, center, size, yaw);
        }

        [Test]
        public void MainMenuIsBoundDirectlyToRoomTablet()
        {
            const string path = "Assets/Scenes/Main.unity";
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path,
                    UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var root = Array.Find(scene.GetRootGameObjects(), item => item.name == "gameinterface");
                Assert.That(root, Is.Not.Null);
                var ui = (MonoBehaviour)root.GetComponent(RuntimeType("UIController"));
                Assert.That(ui.isActiveAndEnabled, Is.True);
                using var data = new UnityEditor.SerializedObject(ui);
                Assert.That(data.FindProperty("menuAnchor"), Is.Null);
                var tablet = (MonoBehaviour)data.FindProperty("tablet").objectReferenceValue;
                var page = (GameObject)data.FindProperty("mainMenu").objectReferenceValue;
                var head = (Transform)data.FindProperty("headAnchor").objectReferenceValue;
                Assert.That(tablet.enabled, Is.True);
                Assert.That(page.transform.IsChildOf(tablet.transform), Is.True);
                Assert.That(head.GetComponent<Camera>(), Is.Not.Null);
                Assert.That(data.FindProperty("controller").objectReferenceValue, Is.Not.Null);
            }
            finally
            {
                if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }

        [TestCase(0.35f, 1.6f, true)]
        [TestCase(1.6f, 0.35f, true)]
        [TestCase(1.6f, 1.6f, false)]
        [TestCase(-0.2f, 0.3f, false)]
        public void ApproachUsesActualTrackingBoundary(float x, float z, bool allowed)
        {
            Vector2[] outline = { new(0, 0), new(2, 0), new(2, 1), new(1, 1), new(1, 2), new(0, 2) };
            var check = RuntimeType("RoomPlacement").GetMethod("WithinBoundary");
            Assert.That(check.Invoke(null, new object[] { new Vector3(x, 1.65f, z), outline }), Is.EqualTo(allowed));
        }

        [Test]
        public void MissingBoundaryDoesNotInventAPlayRadius()
        {
            var check = RuntimeType("RoomPlacement").GetMethod("WithinBoundary");
            Assert.That(check.Invoke(null, new object[] { Vector3.right * 4, Array.Empty<Vector2>() }), Is.True);
        }

        [Test]
        public void JournalMoveHasOnlyOneActionAndNoAnswerBinding()
        {
            const string path = "Assets/Scenes/Main.unity";
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path,
                    UnityEditor.SceneManagement.OpenSceneMode.Additive);
            try
            {
                var journal = Array.Find(scene.GetRootGameObjects(), item => item.name == "zhurnal");
                var move = Array.Find(journal.GetComponentsInChildren<Transform>(true), t => t.name == "bring closer");
                Assert.That(move, Is.Not.Null);
                var button = Array.Find(move.GetComponents<Component>(),
                    component => component.GetType().FullName == "UnityEngine.UI.Button");
                Assert.That(button, Is.Not.Null);
                using var data = new UnityEditor.SerializedObject(button);
                var calls = data.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");
                Assert.That(calls.arraySize, Is.EqualTo(1));
                var call = calls.GetArrayElementAtIndex(0);
                Assert.That(call.FindPropertyRelative("m_MethodName").stringValue, Is.EqualTo("BringCloser"));
                Assert.That(call.FindPropertyRelative("m_Target").objectReferenceValue,
                    Is.EqualTo(journal.GetComponent(RuntimeType("JournalView"))));
            }
            finally
            {
                if (opened) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TabletRejectsInvalidReleaseAndKeepsLastSafePose()
        {
            var tablet = new GameObject("tablet test");
            var head = new GameObject("head test");
            var wall = new GameObject("wall test");
            var size = new Vector3(.35f, .5f, .1f);
            try
            {
                var behavior = tablet.AddComponent(RuntimeType("RoomTablet"));
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = behavior.GetType();
                type.GetField("head", flags).SetValue(behavior, head.transform);
                var accepted = type.GetField("accepted", flags);
                var finish = type.GetMethod("FinishGrab", flags);
                var origin = new Vector3(30, 30, 30);
                var rotation = Quaternion.Euler(12, 31, 19);
                tablet.transform.SetPositionAndRotation(origin, rotation);
                finish.Invoke(behavior, null);
                Assert.That(((Pose)accepted.GetValue(behavior)).position, Is.EqualTo(origin));

                var collider = wall.AddComponent<BoxCollider>();
                collider.size = size;
                wall.transform.position = origin + Vector3.right;
                tablet.transform.SetPositionAndRotation(wall.transform.position, Quaternion.identity);
                Physics.SyncTransforms();
                finish.Invoke(behavior, null);
                Assert.That(tablet.transform.position, Is.EqualTo(origin));
                Assert.That(Quaternion.Angle(tablet.transform.rotation, rotation), Is.LessThan(.01f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(wall);
                UnityEngine.Object.DestroyImmediate(head);
                UnityEngine.Object.DestroyImmediate(tablet);
            }
        }

        [Test]
        public void ShowingAnOpenTabletPreservesPositionRotationAndScale()
        {
            var root = new GameObject("tablet test");
            try
            {
                var tablet = root.AddComponent(RuntimeType("RoomTablet"));
                var subject = root.transform;
                subject.SetPositionAndRotation(new Vector3(1, 2, 3), Quaternion.Euler(13, 30, 5));
                var before = subject.localToWorldMatrix;
                var show = tablet.GetType().GetMethod("Show");
                show.Invoke(tablet, new object[] { true });
                show.Invoke(tablet, new object[] { true });
                Assert.That(subject.localToWorldMatrix, Is.EqualTo(before));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RoomOperationHasABoundedWait()
        {
            var method = RuntimeType("RoomProvider").GetMethod("CompletedWithin");
            var context = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            try
            {
                var ready = (Task<bool>)method.Invoke(null, new object[] { Task.CompletedTask, 1f });
                Assert.That(ready.GetAwaiter().GetResult(), Is.True);

                var pending = new TaskCompletionSource<bool>();
                var timed = (Task<bool>)method.Invoke(null, new object[] { pending.Task, .01f });
                Assert.That(timed.GetAwaiter().GetResult(), Is.False);
                Assert.That(pending.Task.IsCompleted, Is.False);
                pending.SetResult(true);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(context);
            }
        }

        [Test]
        public void WallFootprintRejectsAnOpeningBetweenTheCorners()
        {
            var outline = new[] { new Vector2(0,0), new Vector2(4,0), new Vector2(4,4),
                new Vector2(2.2f,4), new Vector2(2.2f,2), new Vector2(1.8f,2),
                new Vector2(1.8f,4), new Vector2(0,4) };
            var fits = RuntimeType("RoomPlacement").GetMethod("FitsWallRectangle");
            var wall = new Rect(0, 0, 4, 4);
            Assert.That(fits.Invoke(null, new object[] { wall, outline,
                new Vector2(2, 2.4f), new Vector2(.5f, .5f) }), Is.False);
            Assert.That(fits.Invoke(null, new object[] { wall, outline,
                new Vector2(1, 2.4f), new Vector2(.4f, .5f) }), Is.True);
            Assert.That(fits.Invoke(null, new object[] { wall, outline,
                new Vector2(3.8f, 2.4f), new Vector2(.4f, .5f) }), Is.False);
        }

        [Test]
        public void ConcaveBoundaryRejectsTheMissingCorner()
        {
            var outline = new[] { new Vector2(0,0), new Vector2(4,0), new Vector2(4,2),
                new Vector2(2,2), new Vector2(2,4), new Vector2(0,4) };
            var contains = RuntimeType("RoomPlacement").GetMethod("InPolygon");
            Assert.That(contains.Invoke(null, new object[] { new Vector2(1,3), outline }), Is.True);
            Assert.That(contains.Invoke(null, new object[] { new Vector2(3,3), outline }), Is.False);
        }

        [Test]
        public void RotatedObstacleRejectsPlacementAndAllowsVerticalClearance()
        {
            var obstacle = Obstacle(Vector3.zero, new Vector3(1.2f, 0.8f, 0.3f), 45);
            var overlaps = obstacle.GetType().GetMethod("Intersects");
            Assert.That(overlaps.Invoke(obstacle, new object[] {
                new Vector3(0.3f,0,-0.3f), Vector3.one * 0.2f, Quaternion.identity }), Is.True);
            Assert.That(overlaps.Invoke(obstacle, new object[] {
                new Vector3(0.3f,1,-0.3f), Vector3.one * 0.2f, Quaternion.identity }), Is.False);
        }

        [Test]
        public void PointerDistinguishesHitAndMissOnManualObject()
        {
            var obstacle = Obstacle(new Vector3(0, 0, 1), Vector3.one, 30);
            var hit = obstacle.GetType().GetMethod("Raycast");
            var arguments = new object[] { new Ray(Vector3.zero, Vector3.forward), 2f, 0f };
            Assert.That(hit.Invoke(obstacle, arguments), Is.True);
            Assert.That((float)arguments[2], Is.GreaterThan(0));
            arguments[0] = new Ray(Vector3.zero, Vector3.right);
            Assert.That(hit.Invoke(obstacle, arguments), Is.False);
        }

        [Test]
        public void NoPlanDoesNotStartClockAndInterruptedRetryNeedsNewConfirmation()
        {
            var flow = new GameFlowModel(600, 30, 5);
            flow.BeginSetup();
            Assert.That(flow.Start(10), Is.False);
            Assert.That(flow.Clock.Remaining, Is.EqualTo(600));
            Assert.That(flow.ConfirmRoom(false), Is.True);
            Assert.That(flow.Clock.Remaining, Is.EqualTo(600));
            Assert.That(flow.Start(12), Is.True);
            Assert.That(flow.Interrupt(17), Is.True);
            Assert.That(flow.Outcome, Is.EqualTo(GameState.Interrupted));
            flow.ShowResults();
            flow.BeginSetup();
            Assert.That(flow.Start(20), Is.False);
            Assert.That(flow.Clock.Remaining, Is.EqualTo(600));
        }
    }
}
