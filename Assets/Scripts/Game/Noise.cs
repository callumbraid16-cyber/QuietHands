using System;
using UnityEngine;

namespace QuietHands
{
    /// <summary>Everything the monster can hear passes through here, on the host only.</summary>
    public static class Noise
    {
        public static event Action<Vector3, float, PlayerAvatar> Made;

        /// <param name="radius">How far away it can be heard with nothing in the way, in metres.</param>
        public static void Emit(Vector3 at, float radius, PlayerAvatar source) => Made?.Invoke(at, radius, source);

        /// <summary>Gentle touches are nearly silent. A full-force slap carries across several rooms.</summary>
        public static float SlapRadius(float speed) => speed < .7f ? 0 : Mathf.Clamp((speed - .4f) * 4.2f, 0, 18);

        /// <summary>Whispering is safe, talking carries through a room and shouting carries much further.</summary>
        public static float VoiceRadius(float level) => level < .02f ? 0 : Mathf.Clamp(Mathf.Sqrt(level) * 24f, 0, 20);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Made = null;
    }
}
