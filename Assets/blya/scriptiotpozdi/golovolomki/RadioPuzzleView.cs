using System;
using UnityEngine;
using UnityEngine.UI;

namespace Schizophasia
{
    public sealed class RadioPuzzleView : PrototypePuzzleView
    {
        [SerializeField] private Button[] keys;
        [SerializeField] private Image[] input;
        [SerializeField] private Image signal;
        [SerializeField] private Button replay;
        [SerializeField] private Button undo;
        [SerializeField] private Button clear;
        [SerializeField] private Color[] colors;
        [SerializeField, Min(.15f)] private float signalSeconds = .65f;
        [SerializeField, Min(.05f)] private float gapSeconds = .25f;

        [SerializeField] private AudioClip[] signals;
        private AudioSource speaker;
        private SettingsService settings;
        private static RadioPuzzleView playing;
        public static bool PlayingSample => playing && playing.isActiveAndEnabled && playing.Busy;

        private RadioPuzzleDefinition definition;
        private RadioAnswer playerInput;
        private int sampleIndex;
        private float timeLeft;
        private bool gap;
        private bool started;

        public event Action<int> SignalShown;
        protected override string Title => "Радиоприёмник";
        protected override string Answer => playerInput?.Code();
        protected override bool Busy => timeLeft > 0;

        protected override void Initialize(PuzzleDefinition data)
        {
            settings = FindFirstObjectByType<SettingsService>();
            if (!speaker)
            {
                speaker = gameObject.AddComponent<AudioSource>();
                speaker.playOnAwake = false;
                speaker.dopplerLevel = 0;
            }
            definition = (RadioPuzzleDefinition)data;
            playerInput = new RadioAnswer(definition);
            for (int i = 0; i < keys.Length; i++)
                keys[i].targetGraphic.color = colors[definition.Buttons[i]];
        }

        public void PlaySample()
        {
            if (!CanEdit || Busy)
                return;
            sampleIndex = 0;
            started = true;
            ShowSignal();
        }

        public void SelectColor(int key)
        {
            if (!CanEdit || Busy || !started)
                return;
            if (playerInput.Complete) return;
            playerInput.AddButton(key);
            PlayTone(definition.Buttons[key]);
            Changed();
        }

        protected override void OnIncorrectAnswer()
        {
            playerInput.Clear();
        }

        public void Undo()
        {
            if (!CanEdit || Busy)
                return;
            playerInput.Undo();
            Changed();
        }

        public void Clear()
        {
            if (!CanEdit || Busy)
                return;
            playerInput.Clear();
            Changed();
        }

        private void PlayTone(int color)
        {
            if (!speaker || !settings || signals == null || color < 0 || color >= signals.Length) return;
            speaker.clip = signals[color];
            speaker.volume = settings.PuzzleVolume;
            speaker.Play();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!Busy) return;
            playing = this;
            if (!gap) PlayTone(definition.Sample[sampleIndex]);
        }

        protected override void OnDisable()
        {
            if (playing == this) playing = null;
            if (speaker) speaker.Stop();
            base.OnDisable();
        }

        private void Update()
        {
            if (!Busy || !CanUse)
                return;
            timeLeft -= Time.unscaledDeltaTime;
            if (timeLeft > 0)
                return;
            if (!gap)
            {
                gap = true;
                timeLeft = gapSeconds;
                Refresh();
            }
            else if (++sampleIndex < definition.Sample.Count)
                ShowSignal();
            else
            {
                if (playing == this) playing = null;
                Refresh();
            }
        }

        private void ShowSignal()
        {
            gap = false;
            timeLeft = signalSeconds;
            playing = this;
            PlayTone(definition.Sample[sampleIndex]);
            SignalShown?.Invoke(definition.Sample[sampleIndex]);
            Changed();
        }

        protected override void RefreshControls()
        {
            bool editing = CanEdit && !Busy && started;
            replay.interactable = CanEdit && !Busy;
            undo.interactable = clear.interactable = editing && playerInput.Values.Count > 0;
            signal.gameObject.SetActive(Busy && !gap);
            if (Busy && !gap)
                signal.color = colors[definition.Sample[sampleIndex]];
            foreach (Button key in keys)
                key.interactable = editing && !playerInput.Complete;
            for (int i = 0; i < input.Length; i++)
            {
                input[i].gameObject.SetActive(i < definition.Sample.Count);
                input[i].color = i < playerInput.Values.Count
                    ? colors[playerInput.Values[i]] : new Color(.2f, .22f, .25f);
            }
        }
    }
}
