using System;
using System.Linq;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;

namespace Schizophasia
{
    public sealed class RoomSpatialInput : MonoBehaviour, IGameObjectFilter
    {
        [SerializeField] private RoomSetupController setup;
        [SerializeField] private RectTransform ui;
        [SerializeField] private RectTransform extraUi;
        [SerializeField] private RayInteractor[] rays;
        [SerializeField] private MonoBehaviour[] selectors;
        [SerializeField] private Transform[] rayOrigins;
        private Channel[] channels;
        private PointableCanvas[] canvases;
        private RayInteractable[] uiSurfaces;
        private int uiInputVersion;
        private int lastUiInputFrame = -2;

        private sealed class Channel
        {
            public Action Press;
            public Action Release;
            public RoomRayHit PressHit;
            public RoomRayHit ReleaseHit;
            public Ray ReleaseRay;
            public int UiVersion;
            public bool Pending;
        }

        private void OnEnable()
        {
            if (rays == null || selectors == null || rayOrigins == null ||
                rays.Length != selectors.Length || rays.Length != rayOrigins.Length) return;
            canvases = ui.GetComponentsInChildren<PointableCanvas>(true);
            uiSurfaces = ui.GetComponentsInChildren<RayInteractable>(true);
            if (extraUi != null)
            {
                canvases = canvases.Concat(extraUi.GetComponentsInChildren<PointableCanvas>(true)).ToArray();
                uiSurfaces = uiSurfaces.Concat(extraUi.GetComponentsInChildren<RayInteractable>(true)).ToArray();
            }
            foreach (var canvas in canvases) canvas.WhenPointerEventRaised += OnUiPointer;
            channels = new Channel[rays.Length];
            for (int i = 0; i < rays.Length; i++)
            {
                int index = i;
                var channel = new Channel { Press = () => Press(index), Release = () => Release(index) };
                channels[i] = channel;
                if (selectors[i] is not ISelector selector) continue;
                selector.WhenSelected += channel.Press;
                selector.WhenUnselected += channel.Release;
            }
        }

        private void OnDisable()
        {
            if (canvases != null)
                foreach (var canvas in canvases)
                    if (canvas != null) canvas.WhenPointerEventRaised -= OnUiPointer;
            if (channels == null) return;
            for (int i = 0; i < channels.Length; i++)
            {
                if (selectors[i] is not ISelector selector) continue;
                selector.WhenSelected -= channels[i].Press;
                selector.WhenUnselected -= channels[i].Release;
            }
            channels = null;
        }

        private bool TryAim(int index, out Ray ray, out float reach)
        {
            var source = rays[index];
            var origin = rayOrigins[index];
            reach = source == null ? 0f : source.MaxRayLength;
            ray = origin == null ? default : new Ray(origin.position, origin.forward);
            return setup.CanUseRoomRay && source != null && source.isActiveAndEnabled && origin != null
                && source.State != InteractorState.Disabled;
        }

        public RoomRayHit Resolve(Ray ray, float reach)
        {
            var room = setup.FirstRoomSurface(ray, reach, ui);
            return UiDistance(ray, reach) <= room.Distance + RoomSetupController.RayTie
                ? new RoomRayHit(float.PositiveInfinity)
                : room;
        }

        private void Press(int index)
        {
            var channel = channels[index];
            channel.Pending = false;
            channel.UiVersion = uiInputVersion;
            channel.PressHit = TryAim(index, out var ray, out float reach) ? Resolve(ray, reach) : default;
        }

        private void Release(int index)
        {
            var channel = channels[index];
            channel.Pending = false;
            if (!channel.PressHit.Selectable || !TryAim(index, out var ray, out float reach)) return;
            channel.ReleaseRay = ray;
            channel.ReleaseHit = Resolve(ray, reach);
            channel.Pending = channel.PressHit.SameTarget(channel.ReleaseHit);
            channel.PressHit = default;
        }

        private void LateUpdate()
        {
            if (channels == null) return;
            setup.BeginRayFrame();
            for (int i = 0; i < channels.Length; i++)
            {
                var channel = channels[i];
                bool clicked = channel.Pending && channel.UiVersion == uiInputVersion &&
                    Time.frameCount > lastUiInputFrame + 1;
                channel.Pending = false;
                if (clicked)
                    setup.SubmitRoomRay(channel.ReleaseRay, channel.ReleaseHit, true);
                else if (TryAim(i, out var ray, out float reach))
                    setup.SubmitRoomRay(ray, Resolve(ray, reach), false);
            }
            setup.EndRayFrame();
        }

        private void OnUiPointer(PointerEvent e)
        {
            if (e.Type != PointerEventType.Select && e.Type != PointerEventType.Unselect && e.Type != PointerEventType.Cancel)
                return;
            uiInputVersion++;
            lastUiInputFrame = Time.frameCount;
        }

        // Ближайшее препятствие блокирует и интерфейс за ним.
        public bool Filter(GameObject interactor)
        {
            if (channels == null || !setup.CanUseRoomRay) return true;
            var rayInteractor = interactor.GetComponent<RayInteractor>();
            if (rayInteractor == null) return true;
            int index = Array.IndexOf(rays, rayInteractor);
            if (index < 0 || !TryAim(index, out var ray, out float reach)) return true;

            var hit = setup.FirstRoomSurface(ray, reach, ui);
            return UiDistance(ray, reach) <= hit.Distance + RoomSetupController.RayTie;
        }

        private float UiDistance(Ray ray, float reach)
        {
            float best = float.PositiveInfinity;
            foreach (var surface in uiSurfaces)
            {
                if (surface.isActiveAndEnabled && surface.Surface != null &&
                    surface.Raycast(ray, out SurfaceHit hit, reach, false))
                    best = Mathf.Min(best, hit.Distance);
            }

            best = Mathf.Min(best, CanvasDistance(ui, ray, reach));
            return Mathf.Min(best, CanvasDistance(extraUi, ray, reach));
        }

        private static float CanvasDistance(RectTransform canvas, Ray ray, float reach)
        {
            if (canvas == null || !canvas.gameObject.activeInHierarchy)
                return float.PositiveInfinity;
            var plane = new Plane(canvas.forward, canvas.position);
            if (!plane.Raycast(ray, out float distance) || distance > reach)
                return float.PositiveInfinity;
            Vector3 point = canvas.InverseTransformPoint(ray.GetPoint(distance));
            return canvas.rect.Contains(new Vector2(point.x, point.y)) ? distance : float.PositiveInfinity;
        }
    }
}
