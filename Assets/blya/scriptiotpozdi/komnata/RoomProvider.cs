using System;
using System.Threading;
using System.Threading.Tasks;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Schizophasia
{
    public sealed class RoomProvider : MonoBehaviour
    {
        [SerializeField] private MRUK mruk;
        [SerializeField, Min(2f)] private float loadTimeout = 12f;
        [SerializeField, Min(30f)] private float scanTimeout = 180f;

        private Task nativeOperation;
        private bool requiresNewRoom;
        public string Error { get; private set; }
        public string LoadingMessage { get; private set; }
        public bool IsReloading { get; private set; }
        public bool IsScanning { get; private set; }
        public int Revision { get; private set; }
        public event Action Changed;
        public MRUKRoom ChangedRoom { get; private set; }

        private void OnEnable()
        {
            if (mruk == null)
            {
                Debug.LogError("[SCHIZOPHASIA][MRUK] Ссылка на MRUK отсутствует.", this);
                return;
            }

            mruk.SceneLoadedEvent.AddListener(OnSceneLoaded);
            mruk.RoomCreatedEvent.AddListener(OnRoomChanged);
            mruk.RoomUpdatedEvent.AddListener(OnRoomChanged);
            mruk.RoomRemovedEvent.AddListener(OnRoomChanged);
        }

        private void OnDisable()
        {
            if (mruk == null)
                return;
            mruk.SceneLoadedEvent.RemoveListener(OnSceneLoaded);
            mruk.RoomCreatedEvent.RemoveListener(OnRoomChanged);
            mruk.RoomUpdatedEvent.RemoveListener(OnRoomChanged);
            mruk.RoomRemovedEvent.RemoveListener(OnRoomChanged);
        }

        public void OpenPreparation()
        {
            if (!IsReloading && (mruk == null || requiresNewRoom || !mruk.IsInitialized || mruk.Rooms.Count == 0))
                Reload(false);
        }

        public MRUKRoom Current(Vector3 head)
        {
            if (IsReloading || requiresNewRoom || mruk == null || !mruk.IsInitialized)
                return null;
            var current = mruk.GetCurrentRoom();
            if (current != null && current.IsPositionInRoom(head))
                return current;
            MRUKRoom match = null;
            foreach (var room in mruk.Rooms)
            {
                if (room == null || !room.IsPositionInRoom(head))
                    continue;
                if (match != null)
                    return null;
                match = room;
            }
            return match;
        }

        public string MissingDataMessage()
        {
            if (mruk == null)
                return "Подготовка комнаты недоступна. Вернись в меню.";
            if (Error != null)
                return Error;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!HasScenePermission())
                return "Разреши доступ к данным комнаты и повтори загрузку.";
#endif
            if (mruk.Rooms.Count != 0 && !requiresNewRoom)
                return "Войди в распознанную комнату или повтори сканирование.";
            return MissingRoomMessage();
        }

        public async void Reload(bool spaceSetup)
        {
            if (IsReloading)
                return;
            if (mruk == null)
            {
                FinishWithMessage("Подготовка комнаты недоступна. Вернись в меню.");
                return;
            }

#if !UNITY_ANDROID || UNITY_EDITOR
            if (spaceSetup)
            {
                FinishWithMessage("Для нового сканирования запусти игру на Quest.");
                return;
            }
#endif

            if (nativeOperation != null && !nativeOperation.IsCompleted)
            {
                FinishWithMessage("Закрой системное окно и повтори. Если оно зависло, перезапусти игру.");
                return;
            }

            IsReloading = true;
            IsScanning = spaceSetup;
            Error = null;
            LoadingMessage = "Загрузка комнаты…";
            OnRoomChanged(null);
            string failureDetail = null;
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!await EnsureScenePermission())
                {
                    Error = "Разреши доступ к данным комнаты и повтори.";
                    return;
                }
                if (!isActiveAndEnabled)
                    return;

                if (spaceSetup)
                {
                    LoadingMessage = "После сканирования вернись в игру.";
                    var capture = CaptureRoom();
                    nativeOperation = capture;
                    if (!await CompletedWithin(capture, scanTimeout))
                    {
                        requiresNewRoom = true;
                        Revision++;
                        Error = "Время сканирования истекло. Закрой системное окно и повтори.";
                        return;
                    }
                    if (!await capture)
                    {
                        Error = "Сканирование не завершено. Повтори его или загрузи сохранённую комнату.";
                        return;
                    }
                    if (!isActiveAndEnabled)
                        return;

                    requiresNewRoom = true;
                    Revision++;
                    LoadingMessage = "Вернись в игру после сканирования.";
                }

                if (!await WaitForInputFocus() || !isActiveAndEnabled)
                {
                    Error = "Вернись в игру и повтори загрузку.";
                    return;
                }
                if (spaceSetup)
                    mruk.ClearScene();
#endif

                LoadingMessage = "Загрузка комнаты…";
                var load = mruk.LoadSceneFromDevice(requestSceneCaptureIfNoDataFound: false, removeMissingRooms: true);
                nativeOperation = load;
                if (!await CompletedWithin(load, loadTimeout))
                {
                    Error = "Загрузка не завершена. Повтори попытку.";
                    return;
                }

                MRUK.LoadDeviceResult result = await load;
                if (!isActiveAndEnabled)
                    return;

                if (result == MRUK.LoadDeviceResult.Success && mruk.Rooms.Count > 0)
                {
                    requiresNewRoom = false;
                    Revision++;
                }
                else
                {
                    failureDetail = result.ToString();
                    Error = result switch
                    {
                        MRUK.LoadDeviceResult.Success => MissingRoomMessage(),
                        MRUK.LoadDeviceResult.NoRoomsFound => MissingRoomMessage(),
                        MRUK.LoadDeviceResult.NoScenePermission => "Разреши доступ к данным комнаты и повтори.",
                        MRUK.LoadDeviceResult.DiscoveryOngoing => "Комната загружается. Подожди и повтори.",
                        _ => "Не удалось загрузить комнату. Повтори попытку."
                    };
                }
            }
            catch (Exception exception)
            {
                failureDetail = exception.GetType().Name;
                Error = "Не удалось загрузить комнату. Повтори попытку.";
            }
            finally
            {
                IsReloading = false;
                IsScanning = false;
                LoadingMessage = null;
                if (this != null)
                {
                    if (Error != null)
                    {
                        string detail = failureDetail == null ? "" : $" ({failureDetail})";
                        Debug.LogWarning($"[SCHIZOPHASIA][MRUK] {Error}{detail}", this);
                    }
                    OnRoomChanged(null);
                }
            }
        }

        private void FinishWithMessage(string message)
        {
            Error = message;
            Debug.LogWarning($"[SCHIZOPHASIA][MRUK] {message}", this);
            OnRoomChanged(null);
        }

        public static async Task<bool> CompletedWithin(Task operation, float seconds)
        {
            using var timeout = new CancellationTokenSource();
            var delay = Task.Delay(TimeSpan.FromSeconds(seconds), timeout.Token);
            if (await Task.WhenAny(operation, delay) == operation)
            {
                timeout.Cancel();
                return true;
            }

            _ = ObserveLateFailure(operation);
            return false;
        }

        private static async Task ObserveLateFailure(Task operation)
        {
            try
            {
                await operation;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[SCHIZOPHASIA][MRUK] Поздняя ошибка: {exception.GetType().Name}.");
            }
        }

        private static string MissingRoomMessage()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return "Комната не найдена. Нажми «Сканировать заново».";
#else
            return "Комната не найдена. Выбери комнату в симуляторе или загрузи скан с Quest.";
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static bool HasScenePermission() =>
            OVRPermissionsRequester.IsPermissionGranted(OVRPermissionsRequester.Permission.Scene);

        private async Task<bool> EnsureScenePermission()
        {
            if (HasScenePermission())
                return true;

            LoadingMessage = "Разреши доступ к данным комнаты.";
            if (!await WaitForInputFocus() || !isActiveAndEnabled)
                return false;
            if (HasScenePermission())
                return true;

            var permission = new TaskCompletionSource<bool>();
            var callbacks = new UnityEngine.Android.PermissionCallbacks();
            callbacks.PermissionGranted += _ => permission.TrySetResult(true);
            callbacks.PermissionDenied += _ => permission.TrySetResult(false);
            UnityEngine.Android.Permission.RequestUserPermission(
                OVRPermissionsRequester.GetPermissionId(OVRPermissionsRequester.Permission.Scene), callbacks);
            return await CompletedWithin(permission.Task, 30f) && await permission.Task && HasScenePermission();
        }

        private static async Task<bool> WaitForInputFocus()
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (Time.realtimeSinceStartupAsDouble < deadline)
            {
                if (Application.isFocused && OVRManager.hasInputFocus)
                    return true;
                await Task.Delay(150);
            }
            return false;
        }

        private static async Task<bool> CaptureRoom() => await OVRScene.RequestSpaceSetup();
#endif

        private void OnSceneLoaded() => OnRoomChanged(null);

        private void OnRoomChanged(MRUKRoom room)
        {
            ChangedRoom = room;
            Changed?.Invoke();
        }
    }
}
