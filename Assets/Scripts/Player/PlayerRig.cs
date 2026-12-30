using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace QuietHands
{
    /// <summary>The local player's headset, controllers and body. Not networked: PlayerAvatar shares its pose.</summary>
    [RequireComponent(typeof(ApeLocomotion))]
    public class PlayerRig : MonoBehaviour
    {
        public static PlayerRig Instance { get; private set; }

        public Transform head, leftHand, rightHand, torso;
        public Light torch;

        public ApeLocomotion Move { get; private set; }
        public bool HasHeadset { get; private set; }
        public bool LeftGrip { get; private set; }
        public bool RightGrip { get; private set; }
        /// <summary>Test robots set these to stand in for a real player.</summary>
        [System.NonSerialized] public bool robot, robotLeftGrip, robotRightGrip, robotLeftTrigger, robotRightTrigger;
        public bool LeftTrigger { get; private set; }
        public bool RightTrigger { get; private set; }
        /// <summary>Set by tests to pose the fingers. Otherwise a robot's hand is open, or closed when it grips.</summary>
        [System.NonSerialized] public FingerPose? robotLeftFingers, robotRightFingers;

        FingerPose leftFingers, rightFingers;
        InputAction leftTrigger, rightTrigger, leftIndex, rightIndex, leftThumb, rightThumb;

        InputAction headPos, headRot, leftPos, leftRot, rightPos, rightRot, leftGrip, rightGrip, torchButton;
        static readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();

        void Awake()
        {
            Instance = this;
            Move = GetComponent<ApeLocomotion>();
            headPos = Make("<XRHMD>/centerEyePosition");
            headRot = Make("<XRHMD>/centerEyeRotation");
            leftPos = Make("<XRController>{LeftHand}/devicePosition");
            leftRot = Make("<XRController>{LeftHand}/deviceRotation");
            rightPos = Make("<XRController>{RightHand}/devicePosition");
            rightRot = Make("<XRController>{RightHand}/deviceRotation");
            leftGrip = Make("<XRController>{LeftHand}/grip");
            rightGrip = Make("<XRController>{RightHand}/grip");
            leftTrigger = Make("<XRController>{LeftHand}/trigger");
            rightTrigger = Make("<XRController>{RightHand}/trigger");
            leftIndex = Make("<XRController>{LeftHand}/triggerTouched");
            rightIndex = Make("<XRController>{RightHand}/triggerTouched");
            leftThumb = Thumb("{LeftHand}");
            rightThumb = Thumb("{RightHand}");
            torchButton = Make("<XRController>{RightHand}/primaryButton");
            torchButton.performed += _ => ToggleTorch();
            Move.Slapped += (left, at, speed, surface) =>
            {
                if (speed > .25f) SoundDirector.Slap(at, speed, SoundDirector.MaterialOf(surface, at));
                if (speed > .5f && PlayerAvatar.Local != null) PlayerAvatar.Local.SlapServerRpc(at, speed, SoundDirector.MaterialOf(surface, at));
                Buzz(left, Mathf.Clamp01(speed / 5f), .05f);
            };
        }

        static InputAction Make(string binding)
        {
            var a = new InputAction(binding: binding);
            a.Enable();
            return a;
        }

        /// <summary>The thumb is down when it rests on any of these.</summary>
        static InputAction Thumb(string hand)
        {
            var a = new InputAction();
            foreach (var part in new[] { "thumbstickTouched", "primaryTouched", "secondaryTouched", "thumbrestTouched" }) a.AddBinding("<XRController>" + hand + "/" + part);
            a.Enable();
            return a;
        }

        /// <summary>How bent this hand's fingers are now.</summary>
        public FingerPose Fingers(bool left) => left ? leftFingers : rightFingers;

        FingerPose Feel(bool left)
        {
            if (robot) return (left ? robotLeftFingers : robotRightFingers) ?? ((left ? robotLeftGrip : robotRightGrip) ? new FingerPose(1, 1, 1) : new FingerPose(.05f, .05f, .05f));
            InputAction trigger = left ? leftTrigger : rightTrigger, index = left ? leftIndex : rightIndex, thumb = left ? leftThumb : rightThumb, grip = left ? leftGrip : rightGrip;
            var pull = trigger.ReadValue<float>();
            // Lift a finger off its button to straighten it. A controller that cannot feel touches keeps a relaxed hand.
            var on = pull > .02f || index.controls.Count == 0 || index.ReadValue<float>() > .5f;
            var down = thumb.controls.Count == 0 || thumb.ReadValue<float>() > .5f;
            return new FingerPose(on ? Mathf.Lerp(.25f, 1, pull) : .02f, Mathf.Lerp(.10f, 1, grip.ReadValue<float>()), down ? .75f : 0);
        }

        // The controller's own directions follow its handle: forward runs from the little finger to the thumb, and
        // sideways goes through the palm. These turn the ape's hand to lie where the real one does.
        static readonly Quaternion LeftHold = Quaternion.LookRotation(Vector3.down, Vector3.left), RightHold = Quaternion.LookRotation(Vector3.down, Vector3.right);

        public Quaternion HandTurn(bool left)
        {
            var hand = left ? leftHand : rightHand;
            return HasHeadset ? hand.rotation * (left ? LeftHold : RightHold) : hand.rotation;
        }

        /// <summary>What this hand presses buttons with: the fingertip when pointing, or else the palm.</summary>
        public Vector3 TouchPoint(bool left)
        {
            var at = (left ? Move.left : Move.right).position;
            var f = Fingers(left);
            if (f.Index > .2f || f.Grip < .5f) return at;
            var tip = ApeFingers.Tip(f, 0);
            if (left) tip.x = -tip.x;
            return at + HandTurn(left) * tip;
        }

        /// <summary>A spectator has no body, so that it neither bumps into things nor blocks its own view.</summary>
        public void Solid(bool on) { foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = on; }

        void OnEnable() => Application.onBeforeRender += Track;
        void OnDisable() => Application.onBeforeRender -= Track;

        void Start()
        {
            SubsystemManager.GetInstances(subsystems);
            foreach (var s in subsystems) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
        }

        void OnDestroy()
        {
            foreach (var a in new[] { headPos, headRot, leftPos, leftRot, rightPos, rightRot, leftGrip, rightGrip, torchButton, leftTrigger, rightTrigger, leftIndex, rightIndex, leftThumb, rightThumb }) a?.Dispose();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            Track();
            LeftGrip = robot ? robotLeftGrip : leftGrip.ReadValue<float>() > .55f;
            RightGrip = robot ? robotRightGrip : rightGrip.ReadValue<float>() > .55f;
            LeftTrigger = robot ? robotLeftTrigger : leftTrigger.ReadValue<float>() > .6f;
            RightTrigger = robot ? robotRightTrigger : rightTrigger.ReadValue<float>() > .6f;
            var k = 1 - Mathf.Exp(-28 * Time.deltaTime);
            leftFingers = FingerPose.Ease(leftFingers, Feel(true), k);
            rightFingers = FingerPose.Ease(rightFingers, Feel(false), k);
        }

        void FixedUpdate() => torso.position = head.position + Vector3.down * .33f;

        void Track()
        {
            if (robot || headPos == null || headPos.activeControl == null && !HasHeadset) { HasHeadset = !robot && headPos != null && headPos.controls.Count > 0; if (!HasHeadset) return; }
            head.localPosition = headPos.ReadValue<Vector3>();
            head.localRotation = Safe(headRot.ReadValue<Quaternion>());
            leftHand.localPosition = leftPos.ReadValue<Vector3>();
            leftHand.localRotation = Safe(leftRot.ReadValue<Quaternion>());
            rightHand.localPosition = rightPos.ReadValue<Vector3>();
            rightHand.localRotation = Safe(rightRot.ReadValue<Quaternion>());
        }

        static Quaternion Safe(Quaternion q) => q.x == 0 && q.y == 0 && q.z == 0 && q.w == 0 ? Quaternion.identity : q;

        public void ToggleTorch() { if (torch != null) torch.enabled = !torch.enabled; }

        public static void Buzz(bool left, float strength, float seconds)
        {
            var device = InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
            if (device.isValid) device.SendHapticImpulse(0, strength, seconds);
        }
    }
}
