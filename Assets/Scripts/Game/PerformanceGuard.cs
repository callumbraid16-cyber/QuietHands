using UnityEngine;
using UnityEngine.XR;

namespace QuietHands
{
    /// <summary>
    /// Keeps the headset smooth. If frames stay late for about ten seconds, it gives up a little sharpness,
    /// then the torch's shadows, then a little more sharpness. It never goes back up during a session, so the picture does not keep changing.
    /// </summary>
    public class PerformanceGuard : MonoBehaviour
    {
        public const int Lowest = 3;
        const float Window = 5;

        public static int Level { get; private set; }

        float time, settleUntil;
        int frames, slowWindows;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Level = 0;
            if (!Application.isMobilePlatform) return;
            DontDestroyOnLoad(new GameObject("PerformanceGuard").AddComponent<PerformanceGuard>().gameObject);
        }

        void Start() => settleUntil = Time.unscaledTime + 10;

        /// <summary>True if this many frames in this time is clearly below the headset's own rate.</summary>
        public static bool TooSlow(int frames, float seconds, float refresh) => frames / seconds < refresh * .93f;

        void Update()
        {
            var rig = PlayerRig.Instance;
            // Each change of game reloads the player, so the torch has to be told again.
            if (Level >= 2 && rig != null && rig.torch != null && rig.torch.shadows != LightShadows.None) rig.torch.shadows = LightShadows.None;

            // Loading and taking the headset off are not signs of a heavy scene.
            if (GameSession.Instance == null || GameSession.Instance.Busy || Time.unscaledDeltaTime > .25f) settleUntil = Time.unscaledTime + 6;
            if (Level >= Lowest || Time.unscaledTime < settleUntil) { time = 0; frames = 0; slowWindows = 0; return; }

            time += Time.unscaledDeltaTime;
            frames++;
            if (time < Window) return;
            var refresh = XRDevice.refreshRate > 1 ? XRDevice.refreshRate : 72;
            slowWindows = TooSlow(frames, time, refresh) ? slowWindows + 1 : 0;
            time = 0;
            frames = 0;
            if (slowWindows < 2) return;

            slowWindows = 0;
            Level++;
            settleUntil = Time.unscaledTime + 3;
            if (Level != 2) XRSettings.eyeTextureResolutionScale = Level == 1 ? .9f : .8f;
            Debug.Log("[QH] Lowered quality to step " + Level + " to stay smooth");
        }
    }
}
