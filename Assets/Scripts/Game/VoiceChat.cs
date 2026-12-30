using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace QuietHands
{
    /// <summary>4 bits per sample speech compression (IMA ADPCM). Each packet stands alone, so a lost one does no lasting harm.</summary>
    public static class VoiceCodec
    {
        static readonly int[] Steps =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
            876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
        };
        static readonly int[] Shift = { -1, -1, -1, -1, 2, 4, 6, 8 };

        public static byte[] Encode(float[] samples, ref int index)
        {
            var data = new byte[3 + samples.Length / 2];
            var guess = Clip((int)(samples[0] * 32767));
            data[0] = (byte)guess;
            data[1] = (byte)(guess >> 8);
            data[2] = (byte)index;
            for (var i = 0; i < samples.Length; i++)
            {
                var step = Steps[index];
                var diff = Clip((int)(samples[i] * 32767)) - guess;
                var code = 0;
                if (diff < 0) { code = 8; diff = -diff; }
                if (diff >= step) { code |= 4; diff -= step; }
                if (diff >= step >> 1) { code |= 2; diff -= step >> 1; }
                if (diff >= step >> 2) code |= 1;
                Next(code, ref guess, ref index);
                data[3 + i / 2] |= (byte)(i % 2 == 0 ? code : code << 4);
            }
            return data;
        }

        public static float[] Decode(byte[] data)
        {
            var samples = new float[(data.Length - 3) * 2];
            int guess = (short)(data[0] | data[1] << 8);
            var index = Mathf.Clamp(data[2], 0, 88);
            for (var i = 0; i < samples.Length; i++)
            {
                Next(i % 2 == 0 ? data[3 + i / 2] & 15 : data[3 + i / 2] >> 4, ref guess, ref index);
                samples[i] = guess / 32768f;
            }
            return samples;
        }

        static void Next(int code, ref int guess, ref int index)
        {
            var step = Steps[index];
            var d = step >> 3;
            if ((code & 4) != 0) d += step;
            if ((code & 2) != 0) d += step >> 1;
            if ((code & 1) != 0) d += step >> 2;
            guess = Clip((code & 8) != 0 ? guess - d : guess + d);
            index = Mathf.Clamp(index + Shift[code & 7], 0, 88);
        }

        static int Clip(int v) => Mathf.Clamp(v, -32768, 32767);

        public static float Loudness(float[] s)
        {
            var sum = 0f;
            foreach (var v in s) sum += v * v;
            return Mathf.Sqrt(sum / s.Length);
        }
    }

    /// <summary>
    /// Speech between players, coming from each ape's mouth. The host also judges how far each voice carries to the monster.
    /// Caught players can only be heard by other caught players.
    /// </summary>
    public class VoiceChat : MonoBehaviour
    {
        public static VoiceChat Instance { get; private set; }

        public const int Rate = 16000, Frame = 640;
        const string Message = "qh.voice";
        const float Threshold = .010f;

        class Speaker
        {
            public AudioSource Source;
            public AudioClip Clip;
            public int Write;
            public float LastHeard = -9;
            public bool Started;
        }

        readonly Dictionary<ulong, Speaker> speakers = new Dictionary<ulong, Speaker>();
        readonly HashSet<ulong> muted = new HashSet<ulong>();
        readonly Dictionary<ulong, float> lastNoise = new Dictionary<ulong, float>();
        readonly float[] frame = new float[Frame];
        AudioClip mic;
#if UNITY_ANDROID && !UNITY_EDITOR
        static bool asked;
#endif
        string device;
        int read, codecIndex;
        float talkUntil, retryAt;
        bool registered;

        /// <summary>How loud you are now, 0 to 1, for the meter on the menu.</summary>
        public float MyLevel { get; private set; }
        public int FramesHeard { get; private set; }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            StopMic();
            var net = NetworkManager.Singleton;
            if (registered && net != null && net.CustomMessagingManager != null) net.CustomMessagingManager.UnregisterNamedMessageHandler(Message);
            if (Instance == this) Instance = null;
        }

        public bool IsMuted(ulong id) => muted.Contains(id);
        public void SetMuted(ulong id, bool on) { if (on) muted.Add(id); else muted.Remove(id); }
        public bool IsTalking(ulong id) => speakers.TryGetValue(id, out var s) && Time.unscaledTime - s.LastHeard < .3f;

        void Update()
        {
            var net = NetworkManager.Singleton;
            if (net == null || !net.IsListening || !net.IsConnectedClient && !net.IsServer) return;
            if (!registered && net.CustomMessagingManager != null)
            {
                net.CustomMessagingManager.RegisterNamedMessageHandler(Message, Receive);
                registered = true;
            }
            foreach (var pair in speakers.ToArray())
            {
                var s = pair.Value;
                var from = PlayerAvatar.All.FirstOrDefault(p => p.OwnerClientId == pair.Key);
                if (from == null) { Destroy(s.Source.gameObject); Destroy(s.Clip); speakers.Remove(pair.Key); continue; }
                s.Source.transform.position = from.head.position;
                s.Source.spatialBlend = from.Caught.Value ? 0 : 1;
                s.Source.volume = GameSettings.VoiceVolume;
                if (s.Started && Time.unscaledTime - s.LastHeard > .35f)
                {
                    s.Source.Stop();
                    s.Clip.SetData(new float[Rate], 0);
                    s.Started = false;
                }
            }
            if (GameSettings.MicrophoneOn) Listen(); else { StopMic(); MyLevel = 0; }
        }

        void StopMic()
        {
            if (mic == null) return;
            Microphone.End(device);
            mic = null;
        }

        void Listen()
        {
            if (mic == null)
            {
                if (Time.unscaledTime < retryAt || GameSession.SkipHeadset) return;
                retryAt = Time.unscaledTime + 3;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
                {
                    // Ask once. Someone who says no should not be asked again every few seconds.
                    if (!asked) Permission.RequestUserPermission(Permission.Microphone);
                    asked = true;
                    return;
                }
#endif
                if (Microphone.devices.Length == 0) return;
                device = Microphone.devices[0];
                mic = Microphone.Start(device, true, 1, Rate);
                read = 0;
                return;
            }
            // The headset stops the microphone when it is taken off, so start it again.
            if (!Microphone.IsRecording(device)) { StopMic(); return; }
            var at = Microphone.GetPosition(device);
            while (mic != null && (at - read + mic.samples) % mic.samples >= Frame)
            {
                mic.GetData(frame, read);
                read = (read + Frame) % mic.samples;
                Speak(frame);
            }
        }

        /// <summary>Sends one 40 ms piece of speech. Also used by tests, which have no microphone.</summary>
        public void Speak(float[] samples)
        {
            var net = NetworkManager.Singleton;
            var level = VoiceCodec.Loudness(samples);
            MyLevel = Mathf.Lerp(MyLevel, Mathf.Clamp01(level * 6), .4f);
            if (level > Threshold) talkUntil = Time.unscaledTime + .25f;
            if (Time.unscaledTime > talkUntil || net == null) return;
            var data = VoiceCodec.Encode(samples, ref codecIndex);
            if (net.IsServer) HostHeard(net.LocalClientId, data);
            else Send(net.LocalClientId, data, new[] { NetworkManager.ServerClientId });
        }

        static void Send(ulong speaker, byte[] data, IReadOnlyList<ulong> to)
        {
            if (to.Count == 0) return;
            using var w = new FastBufferWriter(data.Length + 16, Allocator.Temp);
            w.WriteValueSafe(speaker);
            w.WriteValueSafe((ushort)data.Length);
            w.WriteBytesSafe(data);
            // Guests may only use the single-receiver form, so everyone does.
            foreach (var id in to) NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(Message, id, w, NetworkDelivery.Unreliable);
        }

        void Receive(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong speaker);
            r.ReadValueSafe(out ushort length);
            if (length != 3 + Frame / 2) return;
            var data = new byte[length];
            r.ReadBytesSafe(ref data, length);
            // The host trusts who the message came from, never who it claims to be from.
            if (NetworkManager.Singleton.IsServer) HostHeard(sender, data);
            else if (sender == NetworkManager.ServerClientId) PlayBack(speaker, VoiceCodec.Decode(data));
        }

        void HostHeard(ulong speaker, byte[] data)
        {
            var from = PlayerAvatar.All.FirstOrDefault(p => p.OwnerClientId == speaker);
            if (from == null) return;
            var samples = VoiceCodec.Decode(data);
            var me = NetworkManager.Singleton.LocalClientId;
            Send(speaker, data, PlayerAvatar.All.Where(p => p.OwnerClientId != speaker && p.OwnerClientId != me && (!from.Caught.Value || p.Caught.Value)).Select(p => p.OwnerClientId).ToList());
            if (speaker != me && (!from.Caught.Value || PlayerAvatar.Local != null && PlayerAvatar.Local.Caught.Value)) PlayBack(speaker, samples);

            if (from.Caught.Value) return;
            lastNoise.TryGetValue(speaker, out var last);
            if (Time.time - last < .25f) return;
            var radius = Noise.VoiceRadius(VoiceCodec.Loudness(samples));
            if (radius < 1) return;
            lastNoise[speaker] = Time.time;
            Noise.Emit(from.HeadAt, radius, from);
        }

        void PlayBack(ulong speaker, float[] samples)
        {
            FramesHeard++;
            if (muted.Contains(speaker)) return;
            if (!speakers.TryGetValue(speaker, out var s))
            {
                var source = new GameObject("Voice " + speaker).AddComponent<AudioSource>();
                source.transform.SetParent(transform);
                source.spatialBlend = 1;
                source.minDistance = 1;
                source.maxDistance = 20;
                source.dopplerLevel = 0;
                source.loop = true;
                source.playOnAwake = false;
                var clip = AudioClip.Create("Voice", Rate, 1, Rate, false);
                source.clip = clip;
                speakers[speaker] = s = new Speaker { Source = source, Clip = clip };
            }
            // Keep about 100 ms in hand, to hide uneven arrival. If playback catches up or falls far behind, start again.
            var ahead = (s.Write - s.Source.timeSamples + Rate) % Rate;
            if (!s.Started || ahead > Rate / 2)
            {
                s.Clip.SetData(new float[Rate], 0);
                s.Source.Stop();
                s.Source.timeSamples = 0;
                s.Write = Rate / 10;
                s.Source.Play();
                s.Started = true;
            }
            s.Clip.SetData(samples, s.Write);
            s.Write = (s.Write + samples.Length) % Rate;
            s.LastHeard = Time.unscaledTime;
        }
    }
}
