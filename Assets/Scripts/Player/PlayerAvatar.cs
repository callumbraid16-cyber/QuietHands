using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace QuietHands
{
    public struct ApePose : INetworkSerializable, IEquatable<ApePose>
    {
        public Vector3 Head, Left, Right;
        public Quaternion HeadRot, LeftRot, RightRot;
        public byte Grips;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Head);
            s.SerializeValue(ref Left);
            s.SerializeValue(ref Right);
            s.SerializeValue(ref HeadRot);
            s.SerializeValue(ref LeftRot);
            s.SerializeValue(ref RightRot);
            s.SerializeValue(ref Grips);
        }

        public bool Equals(ApePose o) => Head == o.Head && Left == o.Left && Right == o.Right && HeadRot == o.HeadRot && LeftRot == o.LeftRot && RightRot == o.RightRot && Grips == o.Grips;
    }

    /// <summary>One player's ape, as everybody sees it.</summary>
    public class PlayerAvatar : NetworkBehaviour
    {
        public static PlayerAvatar Local { get; private set; }
        public static readonly List<PlayerAvatar> All = new List<PlayerAvatar>();

        public Transform head, torso, leftHand, rightHand, leftUpper, rightUpper, leftFore, rightFore;
        public Renderer[] tinted;
        public GameObject[] hiddenFromSelf, hats;

        readonly NetworkVariable<ApePose> pose = new NetworkVariable<ApePose>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<bool> Caught = new NetworkVariable<bool>();
        readonly NetworkVariable<byte> colour = new NetworkVariable<byte>();

        readonly NetworkVariable<byte> hat = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        bool disguised;

        public event Action JumpScared;
        public int Hat => hat.Value;
        public bool Disguised => disguised;

        /// <summary>Owner only. 0 is no hat.</summary>
        public void WearHat(int number) { if (IsSpawned && IsOwner && hat.Value != number) hat.Value = (byte)number; }

        /// <summary>Hides the ape while the monster is drawn in its place.</summary>
        public void Disguise(bool on) { disguised = on; Show(!Caught.Value); }

        void ShowHat() { for (var i = 0; i < hats.Length; i++) hats[i].SetActive(hat.Value == i + 1); }

        static readonly Color[] Colours =
        {
            new Color(1, 1, 1), new Color(1.5f, .75f, .5f), new Color(.6f, .8f, 1.3f), new Color(.7f, 1.2f, .7f),
            new Color(1.4f, 1.2f, .6f), new Color(1.1f, .65f, 1.2f), new Color(.45f, .45f, .5f), new Color(1.5f, 1.45f, 1.4f)
        };

        public Vector3 HeadAt => pose.Value.Head;
        public Vector3 HandAt(bool left) => left ? pose.Value.Left : pose.Value.Right;
        public Quaternion HandTurn(bool left) => left ? pose.Value.LeftRot : pose.Value.RightRot;
        public bool Grip(bool left) => (pose.Value.Grips & (left ? 1 : 2)) != 0;
        public Transform Hand(bool left) => left ? leftHand : rightHand;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { All.Clear(); Local = null; }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer) colour.Value = FreeColour();
            colour.OnValueChanged += (_, __) => Tint();
            Tint();
            Caught.OnValueChanged += (_, caught) => Show(!caught);
            Show(!Caught.Value);
            hat.OnValueChanged += (_, __) => ShowHat();
            ShowHat();
            if (!IsOwner) return;
            WearHat(Wallet.Worn);
            Local = this;
            foreach (var o in hiddenFromSelf) o.SetActive(false);
            SharePose();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (Local == this) Local = null;
        }

        public int ColourIndex => colour.Value;

        /// <summary>The first colour nobody else in the room has.</summary>
        byte FreeColour()
        {
            for (byte c = 0; c < Colours.Length; c++) if (!All.Exists(p => p != this && p.colour.Value == c)) return c;
            return 0;
        }

        void Tint()
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in tinted)
                for (var i = 0; i < r.sharedMaterials.Length; i++)
                {
                    r.GetPropertyBlock(block, i);
                    block.SetColor("_BaseColor", r.sharedMaterials[i].GetColor("_BaseColor") * Colours[colour.Value]);
                    r.SetPropertyBlock(block, i);
                }
        }

        void Show(bool visible)
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible && !disguised;
        }

        void SharePose()
        {
            var rig = PlayerRig.Instance;
            if (rig == null) return;
            pose.Value = new ApePose
            {
                Head = rig.head.position, HeadRot = rig.head.rotation,
                Left = rig.Move.left.position, LeftRot = rig.leftHand.rotation,
                Right = rig.Move.right.position, RightRot = rig.rightHand.rotation,
                Grips = (byte)((rig.LeftGrip ? 1 : 0) | (rig.RightGrip ? 2 : 0))
            };
        }

        void LateUpdate()
        {
            if (!IsSpawned) return;
            if (IsOwner) SharePose();
            var p = pose.Value;
            if (p.HeadRot.x == 0 && p.HeadRot.w == 0 && p.HeadRot.y == 0 && p.HeadRot.z == 0) return;
            var k = IsOwner || (head.position - p.Head).sqrMagnitude > 9 ? 1 : 1 - Mathf.Exp(-18 * Time.deltaTime);
            Ease(head, p.Head, p.HeadRot, k);
            Ease(leftHand, p.Left, p.LeftRot, k);
            Ease(rightHand, p.Right, p.RightRot, k);

            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude > .01f) torso.rotation = Quaternion.Slerp(torso.rotation, Quaternion.LookRotation(forward), IsOwner ? 1 : k * .5f);
            torso.position = head.position + Vector3.down * .165f - torso.forward * .05f;
            Arm(torso, leftUpper, leftFore, leftHand, -1);
            Arm(torso, rightUpper, rightFore, rightHand, 1);
        }

        static void Ease(Transform t, Vector3 p, Quaternion r, float k)
        {
            t.position = Vector3.Lerp(t.position, p, k);
            t.rotation = Quaternion.Slerp(t.rotation, r, k);
        }

        /// <summary>Bends the elbow so that two fixed-length limb pieces meet the hand.</summary>
        public static void Arm(Transform torso, Transform upper, Transform fore, Transform hand, int side)
        {
            const float a = .52f, b = .55f;
            var shoulder = torso.TransformPoint(new Vector3(side * .20f, -.08f, 0));
            var wrist = hand.position;
            var line = wrist - shoulder;
            var d = Mathf.Max(.05f, line.magnitude);
            var reach = Mathf.Min(d, (a + b) * .999f);
            var along = (a * a - b * b + reach * reach) / (2 * reach);
            var out2 = Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            var pole = Vector3.ProjectOnPlane(torso.right * side * .8f - torso.forward * .5f + Vector3.down * .3f, line / d).normalized;
            var elbow = shoulder + line / d * (along * d / reach) + pole * out2;
            Limb(upper, shoulder, elbow);
            Limb(fore, elbow, wrist);
        }

        static void Limb(Transform t, Vector3 from, Vector3 to)
        {
            t.position = from;
            var line = to - from;
            t.rotation = Quaternion.FromToRotation(Vector3.up, line);
            t.localScale = new Vector3(1, line.magnitude, 1);
        }

        [ServerRpc]
        public void MakeNoiseServerRpc(Vector3 at, float radius)
        {
            if (Caught.Value || (at - HeadAt).sqrMagnitude > 9) return;
            Noise.Emit(at, Mathf.Clamp(radius, 0, 20), this);
        }

        /// <summary>A hand hit something: the monster may hear it, and so does everyone else.</summary>
        [ServerRpc]
        public void SlapServerRpc(Vector3 at, float speed, string material)
        {
            if (Caught.Value || (at - HeadAt).sqrMagnitude > 9) return;
            speed = Mathf.Clamp(speed, 0, 8);
            var radius = Noise.SlapRadius(speed);
            if (radius > 0) Noise.Emit(at, radius, this);
            SlapClientRpc(at, speed, material);
        }

        [ClientRpc]
        void SlapClientRpc(Vector3 at, float speed, string material)
        {
            if (!IsOwner && (material == "water" || material == "metal" || material == "concrete")) SoundDirector.Slap(at, speed, material);
        }

        /// <summary>Host only: the monster has this player.</summary>
        public void Catch(bool byCrawler = false)
        {
            if (!IsServer || Caught.Value) return;
            Caught.Value = true;
            JumpScareClientRpc(byCrawler);
        }

        [ClientRpc]
        void JumpScareClientRpc(bool byCrawler) { ByCrawler = byCrawler; JumpScared?.Invoke(); }
        /// <summary>Which of the two monsters got this player last.</summary>
        public bool ByCrawler { get; private set; }

        [ClientRpc]
        public void TeleportClientRpc(Vector3 feet, float yaw)
        {
            if (IsOwner && PlayerRig.Instance != null) PlayerRig.Instance.Move.Teleport(feet, yaw);
        }
    }
}
