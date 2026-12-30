using UnityEngine;

namespace QuietHands
{
    /// <summary>Turns a monster's head on top of its animation: it follows people, tilts to listen, and twitches.</summary>
    public class MonsterHead
    {
        readonly Transform bone, body;
        Quaternion turn = Quaternion.identity, wrote, animated;
        float twitchAt = 4, twitchEnd, tiltNow;
        Vector3 jolt;

        public MonsterHead(Transform bone, Transform body) { this.bone = bone; this.body = body; }

        public void Move(Vector3? at, float tilt, float reach)
        {
            // An animator that skips a frame leaves the last turn in place, and turning it again would wind the neck up.
            if (bone.localRotation != wrote) animated = bone.localRotation;
            bone.localRotation = animated;

            var want = Quaternion.identity;
            if (at.HasValue)
            {
                var gap = at.Value - bone.position;
                if (gap.sqrMagnitude > .04f)
                {
                    want = Quaternion.LookRotation(gap, body.up) * Quaternion.Inverse(body.rotation);
                    want = Quaternion.RotateTowards(Quaternion.identity, want, reach);
                }
            }
            turn = Quaternion.Slerp(turn, want, 1 - Mathf.Exp(-6 * Time.deltaTime));
            tiltNow = Mathf.Lerp(tiltNow, tilt, 1 - Mathf.Exp(-3 * Time.deltaTime));
            if (Time.time > twitchAt)
            {
                jolt = new Vector3(Random.Range(-10f, 10f), Random.Range(-16f, 16f), Random.Range(-20f, 20f));
                twitchEnd = Time.time + Random.Range(.08f, .3f);
                twitchAt = Time.time + Random.Range(1.5f, 7f);
            }
            var shake = Time.time < twitchEnd ? Quaternion.Euler(jolt * Mathf.Sin(Time.time * 60)) : Quaternion.identity;
            bone.rotation = turn * Quaternion.AngleAxis(tiltNow, body.forward) * shake * bone.rotation;
            wrote = bone.localRotation;
        }

        /// <summary>The nearest player in range, for it to stare at.</summary>
        public static Vector3? Nearest(Vector3 from, float range)
        {
            Vector3? best = null;
            foreach (var p in PlayerAvatar.All)
            {
                if (p.Caught.Value) continue;
                var d = Vector3.Distance(p.HeadAt, from);
                if (d < range) { range = d; best = p.HeadAt; }
            }
            return best;
        }
    }
}
