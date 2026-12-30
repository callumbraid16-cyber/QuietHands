using System;
using UnityEngine;

namespace QuietHands
{
    /// <summary>Comfort and accessibility choices, remembered on the headset.</summary>
    public static class GameSettings
    {
        public static event Action Changed;

        public static float Vignette { get => Get("vignette", .5f); set => Set("vignette", value); }
        public static float Brightness { get => Mathf.Lerp(.6f, 1.8f, BrightnessSlider); }
        public static float BrightnessSlider { get => Get("brightness", .33f); set => Set("brightness", value); }
        public static float ScareVolume { get => Get("scareVolume", .8f); set => Set("scareVolume", value); }
        public static float VoiceVolume { get => Get("voiceVolume", 1f); set => Set("voiceVolume", value); }
        public static bool ReducedFlashing { get => Get("calmLights", 0) > .5f; set => Set("calmLights", value ? 1 : 0); }
        public static bool MicrophoneOn { get => Get("microphone", 1) > .5f; set => Set("microphone", value ? 1 : 0); }

        static readonly System.Collections.Generic.Dictionary<string, float> cache = new System.Collections.Generic.Dictionary<string, float>();

        static float Get(string key, float start)
        {
            if (!cache.TryGetValue(key, out var v)) cache[key] = v = PlayerPrefs.GetFloat("qh." + key, start);
            return v;
        }

        static void Set(string key, float value)
        {
            cache[key] = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat("qh." + key, cache[key]);
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { cache.Clear(); Changed = null; }
    }
}
