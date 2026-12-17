using UnityEngine;

namespace Schizophasia
{
    [DisallowMultipleComponent]
    public sealed class SettingsService : MonoBehaviour
    {
        private const string Prefix = "Schizophasia.Settings.";
        private float originalListenerVolume;
        private bool dirty;

        public float Master { get; private set; }
        public float Ambience { get; private set; }
        public float HorrorVolume { get; private set; }
        public float PuzzleVolume { get; private set; }
        public float HorrorIntensity { get; private set; }
        public bool Insects { get; private set; }
        public bool VisualEffects { get; private set; }
        public bool Haptics { get; private set; }
        public bool LeftHanded { get; private set; }
        public float JournalHeight { get; private set; }

        private void Awake()
        {
            originalListenerVolume = AudioListener.volume;
            Master = ReadFloat(nameof(Master), 0.85f);
            Ambience = ReadFloat(nameof(Ambience), 0.70f);
            HorrorVolume = ReadFloat(nameof(HorrorVolume), 0.50f);
            PuzzleVolume = ReadFloat(nameof(PuzzleVolume), 0.85f);
            HorrorIntensity = ReadFloat(nameof(HorrorIntensity), 0.50f);
            Insects = ReadBool(nameof(Insects), true);
            VisualEffects = ReadBool(nameof(VisualEffects), true);
            Haptics = ReadBool(nameof(Haptics), true);
            LeftHanded = ReadBool(nameof(LeftHanded), false);
            JournalHeight = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + nameof(JournalHeight), 0f), -0.22f, 0.22f);
            AudioListener.volume = Master;
        }

        public void SetMaster(float value)
        {
            Master = WriteFloat(nameof(Master), value);
            AudioListener.volume = Master;
        }
        public void SetAmbience(float value) => Ambience = WriteFloat(nameof(Ambience), value);
        public void SetHorrorVolume(float value) => HorrorVolume = WriteFloat(nameof(HorrorVolume), value);
        public void SetPuzzleVolume(float value) => PuzzleVolume = WriteFloat(nameof(PuzzleVolume), value);
        public void SetHorrorIntensity(float value) => HorrorIntensity = WriteFloat(nameof(HorrorIntensity), value);
        public void SetInsects(bool value) => Insects = WriteBool(nameof(Insects), value);
        public void SetVisualEffects(bool value) => VisualEffects = WriteBool(nameof(VisualEffects), value);
        public void SetHaptics(bool value) => Haptics = WriteBool(nameof(Haptics), value);
        public void SetLeftHanded(bool value) => LeftHanded = WriteBool(nameof(LeftHanded), value);

        public void SetJournalHeight(float value)
        {
            JournalHeight = Mathf.Clamp(value, -0.22f, 0.22f);
            PlayerPrefs.SetFloat(Prefix + nameof(JournalHeight), JournalHeight);
            dirty = true;
        }

        public void Flush()
        {
            if (!dirty)
                return;
            PlayerPrefs.Save();
            dirty = false;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
                Flush();
        }

        private void OnDestroy()
        {
            Flush();
            AudioListener.volume = originalListenerVolume;
        }

        private static float ReadFloat(string key, float fallback) =>
            Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + key, fallback));

        private static bool ReadBool(string key, bool fallback) =>
            PlayerPrefs.GetInt(Prefix + key, fallback ? 1 : 0) != 0;

        private float WriteFloat(string key, float value)
        {
            value = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(Prefix + key, value);
            dirty = true;
            return value;
        }

        private bool WriteBool(string key, bool value)
        {
            PlayerPrefs.SetInt(Prefix + key, value ? 1 : 0);
            dirty = true;
            return value;
        }
    }
}
