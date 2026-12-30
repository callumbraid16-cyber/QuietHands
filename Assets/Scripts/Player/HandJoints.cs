using UnityEngine;

namespace QuietHands
{
    /// <summary>Written by Tools/models/hands.py: where the right hand's fingers bend, from the knuckle to the tip.</summary>
    public static class HandJoints
    {
        /// <summary>Index, middle, ring, little finger, thumb.</summary>
        public static readonly Vector3[][] Fingers =
        {
            new[] { new Vector3(-0.0420f, 0.0020f, 0.0460f), new Vector3(-0.0480f, 0.0020f, 0.0813f), new Vector3(-0.0526f, -0.0030f, 0.1082f), new Vector3(-0.0563f, -0.0090f, 0.1300f) },
            new[] { new Vector3(-0.0145f, 0.0020f, 0.0460f), new Vector3(-0.0166f, 0.0020f, 0.0855f), new Vector3(-0.0181f, -0.0030f, 0.1156f), new Vector3(-0.0194f, -0.0090f, 0.1400f) },
            new[] { new Vector3(0.0135f, 0.0020f, 0.0460f), new Vector3(0.0154f, 0.0020f, 0.0830f), new Vector3(0.0169f, -0.0030f, 0.1111f), new Vector3(0.0181f, -0.0090f, 0.1340f) },
            new[] { new Vector3(0.0405f, 0.0020f, 0.0460f), new Vector3(0.0463f, 0.0020f, 0.0762f), new Vector3(0.0507f, -0.0030f, 0.0993f), new Vector3(0.0543f, -0.0090f, 0.1180f) },
            new[] { new Vector3(-0.0500f, -0.0060f, -0.0160f), new Vector3(-0.0740f, -0.0120f, 0.0100f), new Vector3(-0.0890f, -0.0160f, 0.0340f), new Vector3(-0.0970f, -0.0180f, 0.0540f) },
        };

        public static readonly float[] Thickness = { 0.0128f, 0.0128f, 0.0128f, 0.0128f, 0.0165f };
    }
}
