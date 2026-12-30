using TMPro;
using UnityEngine;

namespace QuietHands
{
    /// <summary>Shows the next goal in front of the player for a few seconds. It stays still in the world, which is easier on the eyes.</summary>
    public class ObjectiveHint : MonoBehaviour
    {
        public static ObjectiveHint Instance { get; private set; }

        const float Seconds = 6;
        TextMeshPro text;
        RoundManager round;
        float until, began = -1, showAt;
        string summary = "";
        const string BestKey = "qh.bestEscape";

        public string Shown => Time.time < until ? text.text : "";

        void Awake()
        {
            Instance = this;
            text = new GameObject("Hint").AddComponent<TextMeshPro>();
            text.transform.SetParent(transform, false);
            text.rectTransform.sizeDelta = new Vector2(1.5f, .5f);
            text.fontSize = .62f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.clear;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        static string Words(Phase p, int fuses)
        {
            switch (p)
            {
                case Phase.FindFuses: return fuses == 0 ? "Find 3 fuses. Bring them to the generator room.\nOne is always down the lift, in the wards or the nest." : fuses + " of 3 fuses fitted";
                case Phase.StartGenerator: return "All fuses fitted. Pull the generator lever.";
                case Phase.FindKeycard: return "Power is back, and it is faster now. Find the keycard.";
                case Phase.Escape: return "The lower level is open. Reach the lift together.";
                case Phase.Won: return "You escaped.";
                case Phase.Lost: return "Nobody escaped.";
                default: return "";
            }
        }

        static string Clock(float s) => (int)s / 60 + ":" + ((int)s % 60).ToString("00");

        /// <summary>Sums up the round. It is shown back in the lobby, because the screen is dark when everyone is caught.</summary>
        void Follow(Phase now)
        {
            if (now == Phase.FindFuses) { began = Time.time; summary = ""; }
            if (began >= 0 && now == Phase.Won)
            {
                var took = Time.time - began;
                var best = PlayerPrefs.GetFloat(BestKey, 0);
                var record = best <= 0 || took < best;
                if (record) { PlayerPrefs.SetFloat(BestKey, took); PlayerPrefs.Save(); }
                summary = "You escaped in " + Clock(took) + (record ? ".\nYour best time yet!" : ".\nYour best is " + Clock(best) + ".");
            }
            if (began >= 0 && now == Phase.Lost)
                summary = "Nobody escaped.\nYou lasted " + Clock(Time.time - began) + (round.Powered ? " and got the power back." : " and fitted " + round.Fuses.Value + " of 3 fuses.");
            if (now == Phase.Lobby && summary != "") { began = -1; showAt = Time.time + 1; }
            Show(Words(now, 0));
        }

        public void Say(string words) => Show(words);
        /// <summary>Says it a little later, once the player has been moved to where they should read it.</summary>
        public void SayAt(string words, float delay) { later = words; laterAt = Time.time + delay; }
        string later = "";
        float laterAt;

        void Show(string words)
        {
            var cam = Camera.main;
            if (words == "" || cam == null) return;
            var ahead = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            if (ahead.sqrMagnitude < .1f) ahead = cam.transform.up;
            var gap = 1.4f;
            for (; gap > .5f; gap -= .1f)
            {
                var size = gap / 1.4f;
                if (!Physics.CheckBox(cam.transform.position + ahead * gap + Vector3.up * .12f, new Vector3(.76f * size, .24f * size, .03f), Quaternion.LookRotation(ahead), ~0, QueryTriggerInteraction.Ignore) && !Physics.Raycast(cam.transform.position, ahead, gap, ~0, QueryTriggerInteraction.Ignore)) break;
            }
            text.transform.localScale = Vector3.one * (gap / 1.4f);
            text.transform.position = cam.transform.position + ahead * gap + Vector3.up * .12f;
            text.transform.rotation = Quaternion.LookRotation(ahead);
            text.text = words;
            until = Time.time + Seconds;
        }

        void Update()
        {
            if (round == null)
            {
                round = RoundManager.Instance;
                if (round == null) return;
                round.Changed += Follow;
                round.Fuses.OnValueChanged += (was, n) => { if (n > was && n < 3) Show(Words(Phase.FindFuses, n)); };
            }
            if (showAt > 0 && Time.time > showAt) { showAt = 0; Show(summary); summary = ""; }
            if (later != "" && Time.time > laterAt) { Show(later); later = ""; }
            // Nothing to read while the monster is in your face; the message waits.
            var scaring = PlayerView.Instance != null && PlayerView.Instance.Scaring;
            if (scaring && until > Time.time) until += Time.deltaTime;
            var left = until - Time.time;
            text.color = new Color(.9f, .87f, .75f, Mathf.Clamp01(Mathf.Min(left, (Seconds - left) * 2)));
            text.enabled = left > 0 && !scaring;
        }
    }
}
