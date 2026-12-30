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
        [System.NonSerialized] public bool robot, robotLeftGrip, robotRightGrip;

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

        void OnEnable() => Application.onBeforeRender += Track;
        void OnDisable() => Application.onBeforeRender -= Track;

        void Start()
        {
            SubsystemManager.GetInstances(subsystems);
            foreach (var s in subsystems) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
        }

        void OnDestroy()
        {
            foreach (var a in new[] { headPos, headRot, leftPos, leftRot, rightPos, rightRot, leftGrip, rightGrip, torchButton }) a?.Dispose();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            Track();
            LeftGrip = robot ? robotLeftGrip : leftGrip.ReadValue<float>() > .55f;
            RightGrip = robot ? robotRightGrip : rightGrip.ReadValue<float>() > .55f;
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
