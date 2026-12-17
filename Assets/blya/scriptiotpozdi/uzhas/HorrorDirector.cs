using System;
using System.Collections.Generic;
using Oculus.Interaction.Input;
using UnityEngine;
using Label = Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class HorrorDirector : MonoBehaviour
    {
        [SerializeField] private GameFlowController game;
        [SerializeField] private PuzzleDirector puzzles;
        [SerializeField] private RoomSetupController setup;
        [SerializeField] private SettingsService settings;
        [SerializeField] private OVRPassthroughLayer passthrough;
        [SerializeField] private GameObject entityPrefab;
        [SerializeField] private Shader decalShader;
        [SerializeField] private AudioClip hum, steps, knock, breath, whisper, scare, ticking;
        [SerializeField] private AudioClip rumble, defeat, click, confirm, error;
        [SerializeField] private GameObject insectPrefab;
        [SerializeField] private Texture2D[] decay, eyeBases, eyeMasks;
        [SerializeField] private Texture2D iris;
        [SerializeField, Min(1.5f)] private float minimumDistance = 1.65f;
        [SerializeField] private Vector2 strongCooldown = new Vector2(24, 38);
        [SerializeField, Min(.3f)] private float cleanseRadius = 1.1f;
        [SerializeField, Range(0, 1)] private float errorScareChance = .35f;

        private readonly List<Decal> stains = new();
        private readonly List<Decal> insects = new();
        private readonly List<Decal> eyes = new();
        private readonly Dictionary<HorrorImages.Kind, Material> materials = new();
        private MaterialPropertyBlock block;
        private readonly Collider[] obstacles = new Collider[48];
        private readonly Plane[] frustum = new Plane[6];
        private int baseColor, baseMap;
        private static readonly int[] InsectCounts = { 0, 5, 10, 20 };
        private static readonly int[] EyeCounts = { 0, 4, 8, 18 };
        private HorrorTimeline timeline;
        private RoomPlan plan;
        private System.Random random;
        private string attemptId;
        private Transform effects;
        private Camera view;
        private Hand[] hands;
        private Vector3[] handTips;
        private Vector3[] movingTips;
        private bool[] handTracked;
        private int movingTipCount;
        private Animator entity;
        private SkinnedMeshRenderer mouth;
        private AudioSource ambience, lateAmbience, sound, clockSound, uiSound;
        private float soundLevel, endingLevel, endingRumble;
        private int lastTick;
        private double nextEvent, nextStrong, entityUntil, colorUntil, silenceUntil;
        private bool colorChanged, paused, ending, scareRequested, entitySeen;
        private GameState endingOutcome;
        private float endingAt, reliefFlash, lastColorAmount;
        private Decal ghost;
        private Decal softEye, distortionTarget;
        private double ghostUntil;
        private bool blurGhost;
        private string entityState;
        private double entityStart;

        private sealed class Decal
        {
            public Transform Pose;
            public MeshRenderer Renderer;
            public HorrorImages.Kind Kind;
            public Animator Bug;
            public bool Walking;
            public Texture2D Image;
            public bool Cabinet;
            public Vector4 Region = new Vector4(0, 0, 1, 1);
            public int Variant;
            public Vector2 Gaze;
            public Vector3 Origin;
            public Quaternion Rotation;
            public float Variation;
            public float Alpha;
            public bool Cleaned;
            public bool Reported;
        }

        private void Awake()
        {
            uiSound = gameObject.AddComponent<AudioSource>();
            uiSound.playOnAwake = false;
            block = new MaterialPropertyBlock();
            baseColor = Shader.PropertyToID("_BaseColor");
            baseMap = Shader.PropertyToID("_BaseMap");
        }

        private void OnEnable()
        {
            if (!game || !puzzles || !setup || !settings)
                return;
            Oculus.Interaction.PointableCanvasModule.WhenSelectStarted += OnPress;
            puzzles.Confirmed += OnConfirmed;
            game.EndingPresentationStarted += BeginEnding;
            game.EndingPresentationCancelled += Clear;
        }

        private void OnDisable()
        {
            Oculus.Interaction.PointableCanvasModule.WhenSelectStarted -= OnPress;
            if (uiSound) uiSound.Stop();
            if (puzzles) puzzles.Confirmed -= OnConfirmed;
            if (game)
            {
                game.EndingPresentationStarted -= BeginEnding;
                game.EndingPresentationCancelled -= Clear;
            }
            Clear();
            foreach (var material in materials.Values)
                Destroy(material);
            materials.Clear();
        }

        private void Update()
        {
            if (!game || game.Flow == null || !puzzles || !setup || !settings)
                return;
            if (ending)
            {
                UpdateEnding();
                return;
            }
            var flow = game.Flow;
            if (flow.IsEnding) return;
            var round = puzzles.Round;
            if (round == null || setup.ConfirmedPlan == null ||
                flow.State != GameState.Playing && flow.State != GameState.Paused)
            {
                if (effects) Clear();
                return;
            }
            if (flow.State == GameState.Paused || !game.CanPlay)
            {
                Suspend();
                return;
            }
            if (round.AttemptId != attemptId)
                BeginAttempt(round);
            if (!effects || !view)
                return;
            Resume();

            var clock = flow.Clock;
            double elapsed = clock.ActiveElapsed;
            timeline.Update(elapsed, clock.Duration);
            float comfort = settings.HorrorIntensity;
            UpdateDecals(elapsed, comfort);
            UpdateEntity(elapsed, comfort);
            UpdateColor(elapsed, comfort);
            UpdateGhost(elapsed);
            UpdateSound(elapsed, clock.Remaining, comfort);
            if (!entitySeen && elapsed >= 85 && nextStrong < 85)
                nextEvent = nextStrong = 85;
            if (elapsed >= nextEvent || scareRequested && elapsed >= nextStrong)
                ScheduleEvent(elapsed, comfort);
        }

        private void BeginAttempt(PuzzleRound round)
        {
            Clear();
            attemptId = round.AttemptId;
            plan = setup.ConfirmedPlan;
            view = Camera.main;
            hands = FindObjectsByType<Hand>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            handTips = new Vector3[hands.Length];
            movingTips = new Vector3[hands.Length];
            handTracked = new bool[hands.Length];
            timeline = new HorrorTimeline();
            random = new System.Random(round.Seed ^ 72131);
            nextEvent = 11 + random.NextDouble() * 5;
            nextStrong = 0;
            effects = new GameObject("horror effects").transform;
            effects.SetParent(plan.Room.transform, true);
            ambience = MakeSource("horror ambience", false);
            lateAmbience = MakeSource("late ambience", false);
            clockSound = MakeSource("clock", false);
            lastTick = 31;
            sound = MakeSource("horror spatial sound", true);
            if (decalShader)
            {
                BuildStains();
                BuildFloorInsects();
                BuildEyes();
                ghost = MakeDecal(HorrorImages.Kind.Eye, Vector3.zero, Quaternion.identity, .12f);
                softEye = MakeDecal(HorrorImages.Kind.SoftEye, Vector3.zero, Quaternion.identity, .12f);
            }
        }

        private void BuildStains()
        {
            foreach (var surface in plan.StainSurfaces)
            {
                if ((surface.Labels & Label.STORAGE) != 0 && surface.LocalVolume.HasValue)
                    AddCabinetStains(surface);
            }
            foreach (var surface in plan.StainSurfaces)
            {
                if (stains.Count >= 52)
                    continue;
                if ((surface.Labels & (Label.WALL_FACE | Label.INNER_WALL_FACE)) != 0)
                {
                    if (surface.Outline.Count >= 4)
                        AddStainsToFace(surface.Outline[0], surface.Outline[1], surface.Outline[2], surface.Outline[3], 14, surface);
                }
                else if (surface.LocalKind.HasValue && surface.Outline.Count >= 4)
                    AddStainsToFace(surface.Outline[0], surface.Outline[1], surface.Outline[2], surface.Outline[3], 3);
                else if (surface.LocalVolume.HasValue)
                    AddFurnitureStains(surface);
            }
        }

        private void AddCabinetStains(RoomSurfaceSnapshot surface)
        {
            var box = surface.LocalVolume.Value;
            var matrix = surface.LocalToWorld;
            var center = matrix.MultiplyPoint3x4(box.center);
            var towardRoom = plan.RoomBounds.center - center;
            for (int axis = 0; axis < 3 && stains.Count < 10; axis++)
            {
                Vector3 normal = matrix.GetColumn(axis);
                if (Mathf.Abs(normal.y) > .05f) continue;
                if (Vector3.Dot(normal, towardRoom) < 0) normal = -normal;
                normal.Normalize();
                var rotation = Quaternion.LookRotation(-normal, Vector3.up);
                var extent = matrix.transpose.MultiplyVector(rotation * Vector3.right);
                float width = Vector3.Scale(extent, box.size).magnitude;
                float height = Vector3.Scale(matrix.transpose.MultiplyVector(Vector3.up), box.size).magnitude;
                float size = Mathf.Min(width * .78f, height * .78f, .9f);
                if (size < .35f) continue;
                var point = center + normal * (box.extents[axis] + .014f);
                if (NearPuzzle(point, size * .5f + .3f) ||
                    !FreePoint(point + normal * .03f, new Vector3(size * .46f, size * .46f, .015f), rotation))
                    continue;
                var stain = MakeDecal(HorrorImages.Kind.Mold, point, rotation, size);
                stain.Image = decay[0];
                stain.Cabinet = true;
                stains.Add(stain);
            }
        }

        private void AddFurnitureStains(RoomSurfaceSnapshot surface)
        {
            var box = surface.LocalVolume.Value;
            Matrix4x4 matrix = surface.LocalToWorld;
            Vector3 topAxis = matrix.transpose.MultiplyVector(Vector3.up);
            int up = Mathf.Abs(topAxis.x) > Mathf.Abs(topAxis.y) ? 0 : 1;
            if (Mathf.Abs(topAxis.z) > Mathf.Abs(topAxis[up])) up = 2;
            int x = (up + 1) % 3, z = (up + 2) % 3;
            Vector3 a = box.min, b = box.min, c = box.max, d = box.max;
            a[up] = b[up] = c[up] = d[up] = topAxis[up] >= 0 ? box.max[up] : box.min[up];
            b[x] = box.max[x];
            d[x] = box.min[x];
            AddStainsToFace(matrix.MultiplyPoint3x4(a), matrix.MultiplyPoint3x4(b),
                matrix.MultiplyPoint3x4(c), matrix.MultiplyPoint3x4(d), 3);
        }

        private void AddStainsToFace(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int count,
            RoomSurfaceSnapshot wall = null)
        {
            Vector3 normal = Vector3.Cross(b - a, d - a).normalized;
            Vector3 middle = (a + b + c + d) * .25f;
            if (Vector3.Dot(normal, plan.RoomBounds.center - middle) < 0) normal = -normal;
            if (normal == Vector3.zero) return;
            if (wall != null)
            {
                AddWallStains(wall, normal);
                return;
            }
            if (normal.y < 0) normal = -normal;
            for (int i = 0; i < count && stains.Count < 52; i++)
            {
                float u = .25f + .5f * (float)random.NextDouble();
                float v = .25f + .5f * (float)random.NextDouble();
                Vector3 point = Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), v);
                var kind = (HorrorImages.Kind)(i % 4);
                float cap = kind == HorrorImages.Kind.Dirt ? .88f : kind == HorrorImages.Kind.Cracks ? .69f : .52f;
                float size = Mathf.Min(cap, Mathf.Min((b - a).magnitude, (d - a).magnitude) * .34f);
                if (size < .11f || NearPuzzle(point, size * .5f + .46f)) continue;
                Quaternion rotation = Quaternion.LookRotation(-normal, (d - a).normalized) *
                    Quaternion.Euler(0, 0, random.Next(-35, 36));
                if (stains.Exists(other => Vector3.Distance(other.Origin, point) <
                    (other.Pose.localScale.x + size) * .71f)) continue;
                var stain = MakeDecal(kind, point + normal * .015f, rotation, size);
                stain.Image = decay[i == 2 ? 4 : 0];
                stains.Add(stain);
            }
        }

        private bool HasJoint(RoomSurfaceSnapshot wall, Vector3 edge, Vector3 normal, float height)
        {
            foreach (var other in plan.StainSurfaces)
            {
                if (other == wall || (other.Labels & (Label.WALL_FACE | Label.INNER_WALL_FACE)) == 0)
                    continue;
                float low = float.MaxValue;
                float high = float.MinValue;
                bool bends = false;
                foreach (var vertex in other.Outline)
                {
                    Vector3 delta = vertex - edge;
                    if (Mathf.Abs(Vector3.Dot(delta, normal)) > .10f) bends = true;
                    if (delta.x * delta.x + delta.z * delta.z > .04f * .04f) continue;
                    low = Mathf.Min(low, delta.y);
                    high = Mathf.Max(high, delta.y);
                }
                if (bends && low <= .04f && high >= height - .04f) return true;
            }
            return false;
        }

        private void AddWallStains(RoomSurfaceSnapshot wall, Vector3 normal)
        {
            Quaternion rotation = Quaternion.LookRotation(-normal, Vector3.up);
            var local = Quaternion.Inverse(rotation);
            var box = new Bounds(local * wall.Outline[0], Vector3.zero);
            foreach (var vertex in wall.Outline) box.Encapsulate(local * vertex);
            var floor = RoomPlacement.PrimaryFloor(plan.Room).transform;
            int[] order = { 1, 1, 2, 3, 3, 0, 4, 5, 0, 4, 5 };
            float[] widths = { .56f, .52f, 1.15f, .19f, .84f, 1.02f };
            foreach (int index in order)
            {
                if (stains.Count >= 52) break;
                var image = decay[index];
                float width = widths[index] * (.86f + .14f * (float)random.NextDouble());
                float height = width * image.height / image.width;
                if (index == 1) height = .62f;
                if (index == 3) height = .85f;
                bool joint = index == 1 || index == 3;
                bool bottom = index == 1 || index == 2;
                if (box.size.x < width + .04f || box.size.y < height + .04f) continue;
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    float u = joint ? attempt % 2 : (float)random.NextDouble();
                    float v = bottom ? 0 : .10f + .8f * (float)random.NextDouble();
                    float x = Mathf.Lerp(box.min.x + .003f, box.max.x - width - .003f, u);
                    float y = Mathf.Lerp(box.min.y + .003f, box.max.y - height - .003f, v);
                    var edge = rotation * new Vector3(x + (u == 1 ? width : 0), y, box.center.z);
                    if (joint && !HasJoint(wall, edge, normal, height)) continue;
                    if (bottom && Mathf.Abs(y - RoomPlacementSettings.FloorHeightAt(floor.position, floor.forward, edge)) > .035f)
                        continue;
                    var point = rotation * new Vector3(x + width / 2, y + height / 2, box.center.z);
                    if (NearPuzzle(point, Mathf.Max(width, height) * .5f + .35f) ||
                        !FitsWallDecal(wall, point, rotation, width, height)) continue;
                    bool overlap = false;
                    foreach (var other in stains)
                    {
                        Vector3 offset = local * (point - other.Origin);
                        var size = other.Pose.localScale;
                        if (Mathf.Abs(offset.z) < .05f && Mathf.Abs(offset.x) < (width + size.x) * .5f &&
                            Mathf.Abs(offset.y) < (height + size.y) * .5f)
                        {
                            overlap = true;
                            break;
                        }
                    }
                    if (overlap) continue;
                    var kind = HorrorImages.Kind.Mold;
                    if (index == 0) kind = HorrorImages.Kind.Damp;
                    if (index == 4) kind = HorrorImages.Kind.Cracks;
                    if (index == 5) kind = HorrorImages.Kind.Dirt;
                    var stain = MakeDecal(kind, point + normal * .015f, rotation, width);
                    stain.Pose.localScale = new Vector3(width, height, 1);
                    stain.Image = image;
                    // Привязываем к стыку плотную часть рисунка внутри прозрачного PNG.
                    if (index == 1) stain.Region = new Vector4(.32f, .19f, .68f, .81f);
                    if (index == 2) stain.Region = new Vector4(0, .28f, 1, .72f);
                    if (index == 3) stain.Region = new Vector4(.50f, 0, .22f, 1);
                    if (joint && u == 1)
                    {
                        stain.Region.x += stain.Region.z;
                        stain.Region.z *= -1;
                    }
                    stains.Add(stain);
                    break;
                }
            }
        }

        private bool FitsWallDecal(RoomSurfaceSnapshot wall, Vector3 point, Quaternion rotation, float width, float height)
        {
            Matrix4x4 toWall = wall.LocalToWorld.inverse;
            var outline = new Vector2[wall.Outline.Count];
            for (int i = 0; i < outline.Length; i++)
                outline[i] = toWall.MultiplyPoint3x4(wall.Outline[i]);
            for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
            {
                Vector3 sample = point + rotation * new Vector3(x * (width * .5f), y * (height * .5f), 0);
                Vector3 local = toWall.MultiplyPoint3x4(sample);
                if (!RoomPlacement.InPolygon(local, outline))
                    return false;
            }

            var decal = Matrix4x4.TRS(point, rotation, Vector3.one).inverse;
            var bound = new Bounds(Vector3.zero, new Vector3(width + .08f, height + .08f, .32f));
            const Label openings = Label.WINDOW_FRAME | Label.DOOR_FRAME | Label.WALL_ART | Label.SCREEN;
            foreach (var surface in plan.Surfaces)
            {
                if (surface == wall || (surface.Labels & openings) == 0)
                    continue;
                var exclusion = new Bounds(decal.MultiplyPoint3x4(surface.LocalToWorld.GetColumn(3)), Vector3.zero);
                foreach (Vector3 vertex in surface.Outline)
                    exclusion.Encapsulate(decal.MultiplyPoint3x4(vertex));
                if (surface.LocalVolume is Bounds volume)
                    for (int x = -1; x <= 1; x += 2)
                    for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        Vector3 corner = volume.center + Vector3.Scale(volume.extents, new Vector3(x, y, z));
                        exclusion.Encapsulate(decal.MultiplyPoint3x4(surface.LocalToWorld.MultiplyPoint3x4(corner)));
                    }
                if (bound.Intersects(exclusion))
                    return false;
            }
            return true;
        }

        private void BuildFloorInsects()
        {
            var bounds = plan.RoomBounds;
            var floor = RoomPlacement.PrimaryFloor(plan.Room).transform;
            for (int i = 0; i < 100 && insects.Count < 20; i++)
            {
                Vector3 point = bounds.center + new Vector3(
                    ((float)random.NextDouble() * 2 - 1) * bounds.extents.x, 0,
                    ((float)random.NextDouble() * 2 - 1) * bounds.extents.z);
                point.y = RoomPlacementSettings.FloorHeightAt(floor.position, floor.forward, point) + .00012f;
                if (!FreePoint(point + Vector3.up * .10f, new Vector3(.21f, .08f, .21f), Quaternion.identity) ||
                    NearPuzzle(point, .57f))
                    continue;
                var bug = Instantiate(insectPrefab, point, Quaternion.identity, effects);
                bug.SetActive(false);
                insects.Add(new Decal
                {
                    Pose = bug.transform, Bug = bug.GetComponent<Animator>(), Origin = point,
                    Variation = (float)random.NextDouble(), Kind = HorrorImages.Kind.Insect
                });
            }
        }

        private void BuildEyes()
        {
            foreach (var stain in stains)
            {
                if (eyes.Count >= 18) break;
                if ((int)stain.Kind > 1 || Mathf.Abs(stain.Pose.forward.y) > .2f) continue;
                var eye = MakeDecal(HorrorImages.Kind.Eye, stain.Origin - stain.Pose.forward * .005f,
                    stain.Rotation, .14f);
                eye.Pose.localScale = new Vector3(.14f, .07f, 1);
                eye.Variant = eyes.Count % 3;
                eyes.Add(eye);
            }
        }

        private Decal MakeDecal(HorrorImages.Kind kind, Vector3 point, Quaternion rotation, float size)
        {
            if (!materials.TryGetValue(kind, out Material material))
            {
                material = new Material(decalShader);
                materials.Add(kind, material);
            }
            var obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            obj.name = kind.ToString();
            obj.SetActive(false);
            var collider = obj.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            var pose = obj.transform;
            pose.SetParent(effects, true);
            pose.SetPositionAndRotation(point, rotation);
            pose.localScale = Vector3.one * size;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = kind == HorrorImages.Kind.Eye || kind == HorrorImages.Kind.SoftEye ? 2 : 1;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return new Decal { Pose = pose, Renderer = renderer, Kind = kind, Origin = point, Rotation = rotation,
                Variation = (float)random.NextDouble() };
        }

        private void UpdateDecals(double elapsed, float comfort)
        {
            float speed = Time.unscaledDeltaTime;
            reliefFlash = Mathf.MoveTowards(reliefFlash, 0, speed * .42f);
            foreach (var stain in stains)
            {
                float alpha = Mathf.Clamp01(timeline.Decay * 4 - (int)stain.Kind) * comfort;
                if (stain.Kind == HorrorImages.Kind.Damp) alpha *= .86f;
                if (stain.Cabinet)
                {
                    float damage = Mathf.Clamp01((timeline.Decay - .5f) * 2);
                    alpha = Mathf.Min(.78f, alpha * (1 + .6f * damage));
                }
                SetAlpha(stain, stain.Cleaned || !settings.VisualEffects ? 0 : alpha, speed * .9f);
            }
            int insectLimit = settings.Insects ? Mathf.RoundToInt(InsectCounts[timeline.Stage] * comfort) : 0;
            SampleMovingHands(insectLimit > 0);
            for (int i = 0; i < insects.Count; i++)
            {
                var insect = insects[i];
                if (i >= insectLimit || insect.Cleaned)
                {
                    if (insect.Alpha > 0) SetAlpha(insect, 0, speed * 4);
                    continue;
                }
                SetAlpha(insect, 1, 1);
                float phase = (float)elapsed * .58f + insect.Variation * 28;
                Vector3 patrol = insect.Origin + Vector3.ClampMagnitude(
                    new Vector3(Mathf.Sin(phase), 0, Mathf.Cos(phase * .73f)), 1f) * .13f;
                bool fleeing = false;
                for (int hand = 0; hand < movingTipCount; hand++)
                {
                    Vector3 away = insect.Pose.position - movingTips[hand];
                    if (away.sqrMagnitude > .32f * .32f) continue;
                    patrol = insect.Origin + Vector3.ProjectOnPlane(away, Vector3.up).normalized * .145f;
                    fleeing = true;
                    break;
                }
                bool walking = fleeing || Mathf.Repeat(phase, 3) > .8f;
                Vector3 next = Vector3.MoveTowards(insect.Pose.position, patrol, speed * (fleeing ? .16f : .07f));
                Vector3 course = next - insect.Pose.position;
                walking &= course.sqrMagnitude > .000000001f;
                if (walking != insect.Walking)
                {
                    insect.Walking = walking;
                    insect.Bug.CrossFadeInFixedTime(walking ? "walking" : "idle", .06f);
                }
                insect.Bug.speed = fleeing ? 2 : 1;
                if (walking) insect.Pose.SetPositionAndRotation(next, Quaternion.LookRotation(-course, Vector3.up));
            }
            int eyeLimit = settings.VisualEffects ? Mathf.RoundToInt(EyeCounts[timeline.Stage] * comfort) : 0;
            for (int i = 0; i < eyes.Count; i++)
            {
                var eye = eyes[i];
                Vector3 toHead = view.transform.position - eye.Pose.position;
                Vector3 direction = eye.Pose.InverseTransformDirection(toHead.normalized);
                var target = new Vector2(direction.x * .085f, direction.y * .025f);
                eye.Gaze = Vector2.Lerp(eye.Gaze, target, 1 - Mathf.Exp(-speed * 7));
                float alpha = i < eyeLimit && !eye.Cleaned && toHead.sqrMagnitude > 1f
                    ? (timeline.InRelief ? .17f : .89f) : 0;
                SetAlpha(eye, alpha, speed * .9f);
            }
        }

        private void SampleMovingHands(bool enabled)
        {
            movingTipCount = 0;
            for (int i = 0; i < hands.Length; i++)
            {
                var hand = hands[i];
                if (!enabled || !hand || !hand.isActiveAndEnabled || !hand.IsTrackedDataValid ||
                    !hand.GetJointPose(HandJointId.HandIndexTip, out Pose tip))
                {
                    handTracked[i] = false;
                    continue;
                }
                float threshold = .18f * Mathf.Max(.006f, Time.unscaledDeltaTime);
                if (handTracked[i] && (tip.position - handTips[i]).sqrMagnitude >= threshold * threshold)
                    movingTips[movingTipCount++] = tip.position;
                handTracked[i] = true;
                handTips[i] = tip.position;
            }
        }

        private void SetAlpha(Decal decal, float value, float step)
        {
            decal.Alpha = Mathf.MoveTowards(decal.Alpha, value, step);
            bool visible = decal.Alpha > .01f;
            decal.Pose.gameObject.SetActive(visible);
            if (!visible) return;
            if (decal.Renderer)
            {
                block.Clear();
                float tint = decal.Image ? .62f : 1f;
                block.SetColor(baseColor, new Color(tint, tint, tint, decal.Alpha));
                block.SetVector("_Region", decal.Region);
                if (decal.Image) block.SetTexture(baseMap, decal.Image);
                if (decal.Cabinet)
                {
                    block.SetTexture("_Damage", decay[decal.Variation < .5f ? 4 : 5]);
                    block.SetFloat("_Decay", Mathf.Clamp01((timeline.Decay - .5f) * 2));
                }
                if (decal.Kind == HorrorImages.Kind.Eye || decal.Kind == HorrorImages.Kind.SoftEye)
                {
                    int i = decal.Variant;
                    block.SetTexture(baseMap, eyeBases[i]);
                    block.SetTexture("_EyeMask", eyeMasks[i]);
                    block.SetTexture("_Iris", iris);
                    float diameter = i switch { 0 => .375f, 1 => .363f, _ => .352f };
                    block.SetVector("_Gaze", new Vector4(.5f + decal.Gaze.x, (i == 2 ? .55f : .51f) + decal.Gaze.y,
                        diameter, decal == softEye ? 2.5f : 0));
                }
                decal.Renderer.SetPropertyBlock(block);
            }
            if (!decal.Reported)
            {
                decal.Reported = true;
                Record("Horror:" + decal.Kind);
            }
        }

        private void ScheduleEvent(double elapsed, float comfort)
        {
            nextEvent = elapsed + Mathf.Lerp(27, 8, timeline.Intensity) + random.NextDouble() * 6;
            bool strong = elapsed >= nextStrong && !timeline.InRelief && comfort > 0;
            bool force = strong && scareRequested;
            scareRequested = false;
            if (comfort <= 0) return;
            if (!entitySeen && elapsed >= 85 && strong && settings.VisualEffects && TryShowEntity(elapsed, false))
                return;
            int choice = force ? 0 : random.Next(8);
            if (entitySeen && choice < 2 && strong && settings.VisualEffects && TryShowEntity(elapsed, force)) return;
            if (choice == 2 && settings.VisualEffects && !timeline.InRelief && passthrough &&
                passthrough.colorMapEditorType == OVRPassthroughLayer.ColorMapEditorType.None)
            {
                colorUntil = elapsed + 4;
                return;
            }
            if (choice == 3 && settings.VisualEffects && !timeline.InRelief && TryShowGhost(elapsed)) return;
            if (choice == 7)
            {
                
                silenceUntil = elapsed + 3 + random.NextDouble() * 3;
                return;
            }
            AudioClip clip = choice == 4 ? steps : choice == 5 ? knock : choice == 6 ? breath : whisper;
            if (TrySoundPoint(out Vector3 point))
                PlaySound(clip, point, .46f, clip ? clip.name : null);
        }

        private bool TryShowEntity(double elapsed, bool startle)
        {
            if (!entityPrefab || entity && entity.gameObject.activeSelf || !TryEntityPose(startle, out Pose pose))
                return false;
            if (!entity)
            {
                entity = Instantiate(entityPrefab, effects).GetComponentInChildren<Animator>(true);
                if (!entity) return false;
                foreach (var mesh in entity.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (mesh.sharedMesh && mesh.sharedMesh.GetBlendShapeIndex("Mouth_OpenDistorted") >= 0)
                        mouth = mesh;
            }
            entity.transform.SetPositionAndRotation(pose.position, pose.rotation);
            entity.gameObject.SetActive(true);
            string state = random.Next(4) switch
            {
                0 => "Pose_Crouched",
                1 => "PeekOut",
                2 => "HeadTilt",
                _ => "Pose_Standing"
            };
            if (!entitySeen) state = "Pose_Standing";
            if (startle) state = "HeadTwitch";
            entityState = state;
            entityStart = elapsed;
            entity.Play(state, 0, 0f);
            entity.Update(0f);
            SetMouth(startle ? 65 : 0);
            entityUntil = elapsed + (startle ? 1.15 : 8 + random.NextDouble() * 4);
            entitySeen = true;
            nextStrong = elapsed + Mathf.Lerp(strongCooldown.x, strongCooldown.y, (float)random.NextDouble());
            PlaySound(scare, pose.position + Vector3.up, .48f, null);
            Record("Horror:Entity:" + state);
            return true;
        }

        private bool TryEntityPose(bool startle, out Pose pose)
        {
            GeometryUtility.CalculateFrustumPlanes(view, frustum);
            var floor = RoomPlacement.PrimaryFloor(plan.Room).transform;
            foreach (var zone in plan.Horror)
            {
                Vector3 point = zone.Center + zone.Rotation * Vector3.forward * .30f;
                if (TryVisibleEntityAt(point, floor, startle, out pose)) return true;
            }
            var bounds = plan.RoomBounds;
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
            {
                if (Mathf.Abs(x) != 2 && Mathf.Abs(z) != 2) continue;
                Vector3 point = bounds.center + new Vector3(x * bounds.extents.x * .34f, 0,
                    z * bounds.extents.z * .34f);
                if (TryVisibleEntityAt(point, floor, startle, out pose)) return true;
            }
            pose = default;
            return false;
        }

        private bool TryVisibleEntityAt(Vector3 point, Transform floor, bool startle, out Pose pose)
        {
            pose = default;
            point.y = RoomPlacementSettings.FloorHeightAt(floor.position, floor.forward, point);
            Vector3 center = point + Vector3.up * .98f;
            Vector3 eye = view.transform.position;
            Vector3 direction = center - eye;
            float angle = Vector3.Angle(view.transform.forward, direction);
            float buffer = minimumDistance + .45f;
            if (direction.sqrMagnitude < buffer * buffer || NearPuzzle(center, .85f) ||
                angle < (startle ? 26 : 20) || angle > 72 ||
                !GeometryUtility.TestPlanesAABB(frustum, new Bounds(center, new Vector3(.70f, 1.8f, .70f))))
                return false;
            Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(-direction, Vector3.up));
            if (!FreePoint(center, new Vector3(.38f, .96f, .38f), facing) ||
                Physics.Linecast(eye, point + Vector3.up * 1.43f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            pose = new Pose(point, facing);
            return true;
        }
        private void UpdateEntity(double elapsed, float comfort)
        {
            if (!entity || !entity.gameObject.activeSelf) return;
            Vector3 center = entity.transform.position + Vector3.up * .9f;
            if (entityState == "Pose_Standing" && elapsed - entityStart > .8)
            {
                entityState = "Idle_Breathing";
                entity.CrossFadeInFixedTime(entityState, .35f);
            }
            if (entityState == "PeekOut" && elapsed - entityStart > 1.2)
            {
                entityState = "Pose_Peek";
                entity.CrossFadeInFixedTime(entityState, .25f);
            }
            if (entityState == "Pose_Peek" && entityUntil - elapsed < 1.2)
            {
                entityState = "PeekHide";
                entity.CrossFadeInFixedTime(entityState, .2f);
            }
            if (elapsed >= entityUntil || timeline.InRelief || !settings.VisualEffects || comfort <= 0 ||
                (view.transform.position - center).sqrMagnitude < minimumDistance * minimumDistance)
            {
                SetMouth(0);
                entity.gameObject.SetActive(false);
            }
        }

        private void SetMouth(float weight)
        {
            if (mouth) mouth.SetBlendShapeWeight(mouth.sharedMesh.GetBlendShapeIndex("Mouth_OpenDistorted"), weight);
        }

        private bool TryShowGhost(double elapsed)
        {
            if (ghost == null) return false;
            foreach (var eye in eyes)
            {
                if (eye.Alpha < .15f || (view.transform.position - eye.Pose.position).sqrMagnitude < 2.25f)
                    continue;
                blurGhost = random.Next(2) == 0;
                distortionTarget = eye;
                Decal effect = blurGhost ? softEye : ghost;
                effect.Pose.SetPositionAndRotation(eye.Pose.position + eye.Pose.right * (blurGhost ? 0f : .04f)
                    - eye.Pose.forward * .003f, eye.Pose.rotation);
                effect.Pose.localScale = eye.Pose.localScale;
                effect.Reported = true;
                ghostUntil = elapsed + (blurGhost ? 1.0 : 1.5);
                Record(blurGhost ? "Horror:LocalBlur" : "Horror:Double");
                return true;
            }
            return false;
        }

        private void UpdateGhost(double elapsed)
        {
            if (ghost == null) return;
            bool visible = ghostUntil > elapsed && settings.VisualEffects && !timeline.InRelief &&
                distortionTarget != null && !distortionTarget.Cleaned &&
                (view.transform.position - distortionTarget.Pose.position).sqrMagnitude > 1f;
            float step = Time.unscaledDeltaTime * 4f;
            if (distortionTarget != null)
            {
                ghost.Variant = softEye.Variant = distortionTarget.Variant;
                ghost.Gaze = softEye.Gaze = distortionTarget.Gaze;
            }
            SetAlpha(ghost, visible && !blurGhost ? .41f : 0f, step);
            SetAlpha(softEye, visible && blurGhost ? .89f : 0f, step);
            if (distortionTarget != null)
            {
                distortionTarget.Renderer.enabled = softEye.Alpha < .44f;
                if (!visible && ghost.Alpha <= .01f && softEye.Alpha <= .01f)
                    distortionTarget = null;
            }
        }

        private void UpdateColor(double elapsed, float comfort)
        {
            if (!passthrough) return;
            float amount = colorUntil > elapsed && settings.VisualEffects && !timeline.InRelief
                ? comfort * Mathf.Clamp01((float)Math.Min(colorUntil - elapsed, 4 - (colorUntil - elapsed))) : 0;
            ApplyColor(amount);
        }

        private void ApplyColor(float amount)
        {
            if (!passthrough) return;
            if (amount <= .001f)
            {
                if (colorChanged) passthrough.DisableColorMap();
                colorChanged = false;
                lastColorAmount = 0;
                return;
            }
            if (!colorChanged && passthrough.colorMapEditorType != OVRPassthroughLayer.ColorMapEditorType.None)
                return;
            if (Mathf.Abs(amount - lastColorAmount) < .02f) return;
            passthrough.SetBrightnessContrastSaturation(-.10f * amount, -.05f * amount, -.27f * amount);
            lastColorAmount = amount;
            if (!colorChanged && !ending) Record("Horror:PassthroughTone");
            colorChanged = true;
        }

        private AudioSource MakeSource(string title, bool spatial)
        {
            var source = new GameObject(title).AddComponent<AudioSource>();
            source.transform.SetParent(effects, false);
            source.playOnAwake = false;
            source.spatialBlend = spatial ? 1 : 0;
            source.volume = 0;
            source.minDistance = .7f;
            source.maxDistance = 5f;
            source.dopplerLevel = 0;
            return source;
        }

        private void UpdateSound(double elapsed, double remaining, float comfort)
        {
            float duck = RadioPuzzleView.PlayingSample ? .18f : 1f;
            float level = elapsed < silenceUntil ? 0 : settings.Ambience * comfort * timeline.Intensity * duck;
            UpdateLoop(ambience, hum, .29f * level);
            UpdateLoop(lateAmbience, rumble, timeline.Stage >= 2 ? .18f * level : 0);
            sound.volume = soundLevel * settings.HorrorVolume * duck * (timeline.InRelief ? .35f : 1f);
            int seconds = Mathf.CeilToInt((float)remaining);
            if (seconds > 0 && seconds < lastTick && ticking)
            {
                lastTick = seconds;
                clockSound.volume = settings.PuzzleVolume * .35f;
                clockSound.clip = ticking;
                clockSound.Play();
            }
        }

        private void UpdateLoop(AudioSource source, AudioClip clip, float target)
        {
            source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * .45f);
            if (!clip || source.isPlaying || target <= 0) return;
            source.clip = clip;
            source.loop = true;
            source.Play();
            Record("Horror:" + clip.name);
        }

        private void OnPress(Oculus.Interaction.PointableCanvasEventArgs data)
        {
            if (!data.Hovered || !click || !settings) return;
            var button = data.Hovered.GetComponentInParent<UnityEngine.UI.Button>();
            if (button && button.IsInteractable() && !button.GetComponentInParent<RadioPuzzleView>())
                uiSound.PlayOneShot(click, settings.PuzzleVolume * .32f);
        }

        private bool TrySoundPoint(out Vector3 point)
        {
            foreach (var zone in plan.Horror)
                if ((zone.Center - view.transform.position).sqrMagnitude > minimumDistance * minimumDistance)
                {
                    point = zone.Center;
                    return true;
                }
            point = default;
            return false;
        }

        private void PlaySound(AudioClip clip, Vector3 point, float scale, string label)
        {
            if (!clip || !sound || settings.HorrorVolume <= 0 || sound.isPlaying) return;
            sound.transform.position = point;
            soundLevel = scale;
            sound.volume = settings.HorrorVolume * scale * (RadioPuzzleView.PlayingSample ? .18f : 1f);
            sound.clip = clip;
            sound.Play();
            if (label != null) Record("Horror:Sound:" + label);
        }

        private bool NearPuzzle(Vector3 point, float clearance)
        {
            foreach (var zone in plan.Puzzles)
                if ((point - zone.Center).sqrMagnitude < clearance * clearance ||
                    (point - zone.Approach).sqrMagnitude < clearance * clearance)
                    return true;
            return false;
        }

        private bool FreePoint(Vector3 center, Vector3 half, Quaternion rotation)
        {
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                if (!plan.Room.IsPositionInRoom(center + rotation * new Vector3(x * half.x, y * half.y, z * half.z)))
                    return false;
            foreach (var shape in plan.LocalObjects)
                if (shape.Intersects(center, half, rotation)) return false;
            return Physics.OverlapBoxNonAlloc(center, half, obstacles, rotation, ~0,
                QueryTriggerInteraction.Ignore) == 0;
        }

        private void OnConfirmed(PuzzleInstance puzzle, string id, AnswerOutcome outcome)
        {
            if (effects && puzzles.Round?.AttemptId == attemptId)
            {
                var response = outcome == AnswerOutcome.Incorrect ? error : confirm;
                if (response) uiSound.PlayOneShot(response, settings.PuzzleVolume * .55f);
            }
            if (!effects || game.Flow.State != GameState.Playing || puzzles.Round?.AttemptId != attemptId)
                return;
            if (outcome == AnswerOutcome.Incorrect)
            {
                scareRequested = timeline.Stage >= 2 && random.NextDouble() < errorScareChance;
                return;
            }
            if (outcome != AnswerOutcome.GenuineSolved) return;
            timeline.Solve(game.Flow.Clock.ActiveElapsed);
            colorUntil = ghostUntil = 0;
            ApplyColor(0);
            reliefFlash = 1;
            scareRequested = false;
            if (puzzles.TryGetPuzzlePosition(puzzle, out Vector3 position))
            {
                MarkCleaned(stains, position);
                MarkCleaned(eyes, position);
                MarkCleaned(insects, position);
            }
            Record("Horror:Relief");
        }

        private void MarkCleaned(List<Decal> decals, Vector3 point)
        {
            Decal closest = null;
            float distance = float.PositiveInfinity;
            foreach (var decal in decals)
            {
                if (decal.Cleaned) continue;
                float squared = (decal.Origin - point).sqrMagnitude;
                if (squared < distance) { distance = squared; closest = decal; }
                if (squared <= cleanseRadius * cleanseRadius) decal.Cleaned = true;
            }
            if (closest != null && distance <= 2.25f * cleanseRadius * cleanseRadius)
                closest.Cleaned = true;
        }

        private void Suspend()
        {
            ApplyColor(0);
            if (!effects || paused) return;
            paused = true;
            effects.gameObject.SetActive(false);
        }

        private void Resume()
        {
            if (!paused) return;
            effects.gameObject.SetActive(true);
            paused = false;
        }

        private void BeginEnding(GameState outcome)
        {
            if (!effects) return;
            ending = true;
            endingAt = Time.unscaledTime;
            endingOutcome = outcome;
            sound.Stop();
            clockSound.Stop();
            endingLevel = ambience.volume;
            endingRumble = lateAmbience.volume;
            if (entity) entity.gameObject.SetActive(false);
            foreach (var eye in eyes) SetAlpha(eye, 0, 1);
            foreach (var insect in insects) SetAlpha(insect, 0, 1);
            if (outcome == GameState.Defeat && defeat)
            {
                clockSound.clip = defeat;
                clockSound.volume = settings.HorrorVolume * .48f;
                clockSound.Play();
            }
            if (ghost != null) ghost.Pose.gameObject.SetActive(false);
            if (softEye != null) softEye.Pose.gameObject.SetActive(false);
        }

        private void UpdateEnding()
        {
            float t = Mathf.Clamp01((Time.unscaledTime - endingAt) * .5f);
            if (!effects || t >= 1 || game.Flow.State != GameState.Results)
            {
                Clear();
                return;
            }
            ambience.volume = endingLevel * (1 - t);
            lateAmbience.volume = endingRumble * (1 - t);
            clockSound.volume = settings.HorrorVolume * .48f * Mathf.Clamp01((1 - t) * 3);
            float fade = Time.unscaledDeltaTime * .80f;
            foreach (var stain in stains)
                SetAlpha(stain, endingOutcome == GameState.Defeat && t < .55f && settings.VisualEffects
                    ? settings.HorrorIntensity * .70f : 0, fade);
            ApplyColor(endingOutcome == GameState.Defeat && settings.VisualEffects
                ? Mathf.Sin(t * Mathf.PI) * settings.HorrorIntensity : 0);
        }

        private void Record(string kind)
        {
            if (!ending && game.Statistics && game.Flow.State == GameState.Playing)
                game.Statistics.RecordHorror(kind);
        }

        private void Clear()
        {
            ApplyColor(0);
            if (effects)
            {
                effects.gameObject.SetActive(false);
                Destroy(effects.gameObject);
            }
            effects = null;
            plan = null;
            attemptId = null;
            entity = null;
            mouth = null;
            ghost = softEye = distortionTarget = null;
            ambience = lateAmbience = clockSound = null;
            sound = null;
            soundLevel = 0;
            entityState = null;
            paused = ending = scareRequested = entitySeen = false;
            colorUntil = entityUntil = ghostUntil = silenceUntil = 0;
            reliefFlash = 0;
            stains.Clear();
            insects.Clear();
            eyes.Clear();
        }
    }
}
