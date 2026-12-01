using System;
using System.Collections.Generic;
using SpectacularAI.DepthAI;
using UnityEngine;

namespace ARML.SkeletonTracking
{
    /// <summary>Simple body movements recognised from the skeleton. Left and right are the person's own.</summary>
    public enum SkeletonMovement
    {
        LeftArmRaised,
        RightArmRaised,
        BothArmsRaised,
        LeftLegRaised,
        RightLegRaised
    }

    /// <summary>A movement that started or ended</summary>
    public readonly struct SkeletonMovementChange
    {
        public readonly SkeletonMovement Movement;
        public readonly bool Started;

        public SkeletonMovementChange(SkeletonMovement movement, bool started)
        {
            Movement = movement;
            Started = started;
        }

        public override string ToString()
        {
            return Movement + (Started ? " started" : " ended");
        }
    }

    /// <summary>
    /// Thresholds of the movements, as fractions of the torso length (shoulders to hips), measured along the body's
    /// "up" direction so that a tilted lantern does not matter. Each movement starts above the "enter" value and ends
    /// below the "exit" value (hysteresis).
    /// </summary>
    [Serializable]
    public class SkeletonMovementSettings
    {
        [Tooltip("Arm raised: the wrist this far above its shoulder")]
        public float armRaisedEnter = 0.15f;
        public float armRaisedExit = 0.05f;

        [Tooltip("Leg raised: the knee this far above the other knee")]
        public float legRaisedEnter = 0.25f;
        public float legRaisedExit = 0.12f;

        [Tooltip("A movement starts or ends after this many results in a row agree"), Range(1, 10)]
        public int confirmResults = 2;
    }

    /// <summary>
    /// Recognises arm and leg raises from skeleton joints in image pixels. A rule needs all its joints visible:
    /// otherwise the movement counts as "not raised", so it can end but never start (e.g. legs out of the image).
    /// </summary>
    public sealed class SkeletonMovementDetector
    {
        private static readonly SkeletonMovement[] Basic =
        {
            SkeletonMovement.LeftArmRaised, SkeletonMovement.RightArmRaised,
            SkeletonMovement.LeftLegRaised, SkeletonMovement.RightLegRaised
        };

        private readonly SkeletonMovementSettings _settings;
        private readonly bool[] _active = new bool[Enum.GetValues(typeof(SkeletonMovement)).Length];
        private readonly int[] _disagree = new int[Enum.GetValues(typeof(SkeletonMovement)).Length];
        private readonly List<SkeletonMovementChange> _changes = new List<SkeletonMovementChange>();

        public SkeletonMovementDetector(SkeletonMovementSettings settings)
        {
            _settings = settings ?? new SkeletonMovementSettings();
        }

        /// <summary>Number of times a leg raise started (for marching, legs up and down)</summary>
        public int LegLifts { get; private set; }

        public bool IsActive(SkeletonMovement movement)
        {
            return _active[(int)movement];
        }

        /// <summary>Forgets all movements (no change events)</summary>
        public void Reset()
        {
            Array.Clear(_active, 0, _active.Length);
            Array.Clear(_disagree, 0, _disagree.Length);
        }

        /// <summary>
        /// One skeleton result: joint positions in image pixels (y down) and visibility, indexed by SkeletonJoint.
        /// Returns the movements that started or ended with this result (valid until the next call).
        /// </summary>
        public IReadOnlyList<SkeletonMovementChange> Update(Vector2[] pixelPositions, bool[] visible)
        {
            _changes.Clear();
            bool bodyKnown = TryGetBodyFrame(pixelPositions, visible, out Vector2 up, out float torso);
            foreach (SkeletonMovement movement in Basic)
            {
                bool raw = bodyKnown && IsRaised(movement, pixelPositions, visible, up, torso);
                Confirm(movement, raw);
            }

            bool both = _active[(int)SkeletonMovement.LeftArmRaised] && _active[(int)SkeletonMovement.RightArmRaised];
            if (both != _active[(int)SkeletonMovement.BothArmsRaised])
            {
                _active[(int)SkeletonMovement.BothArmsRaised] = both;
                _changes.Add(new SkeletonMovementChange(SkeletonMovement.BothArmsRaised, both));
            }
            return _changes;
        }

        // Body "up" (hip midpoint -> shoulder midpoint) and the torso length in pixels
        private static bool TryGetBodyFrame(Vector2[] p, bool[] v, out Vector2 up, out float torso)
        {
            up = Vector2.zero;
            torso = 0f;
            if (!Visible(v, SkeletonJoint.LeftShoulder, SkeletonJoint.RightShoulder, SkeletonJoint.LeftHip, SkeletonJoint.RightHip))
            {
                return false;
            }
            Vector2 shoulders = (At(p, SkeletonJoint.LeftShoulder) + At(p, SkeletonJoint.RightShoulder)) * 0.5f;
            Vector2 hips = (At(p, SkeletonJoint.LeftHip) + At(p, SkeletonJoint.RightHip)) * 0.5f;
            Vector2 axis = shoulders - hips;
            torso = axis.magnitude;
            if (torso < 1e-3f) return false;
            up = axis / torso;
            return true;
        }

        private bool IsRaised(SkeletonMovement movement, Vector2[] p, bool[] v, Vector2 up, float torso)
        {
            bool active = _active[(int)movement];
            switch (movement)
            {
                case SkeletonMovement.LeftArmRaised:
                    return Above(p, v, SkeletonJoint.LeftWrist, SkeletonJoint.LeftShoulder, up, torso,
                        active ? _settings.armRaisedExit : _settings.armRaisedEnter);
                case SkeletonMovement.RightArmRaised:
                    return Above(p, v, SkeletonJoint.RightWrist, SkeletonJoint.RightShoulder, up, torso,
                        active ? _settings.armRaisedExit : _settings.armRaisedEnter);
                case SkeletonMovement.LeftLegRaised:
                    return Above(p, v, SkeletonJoint.LeftKnee, SkeletonJoint.RightKnee, up, torso,
                        active ? _settings.legRaisedExit : _settings.legRaisedEnter);
                case SkeletonMovement.RightLegRaised:
                    return Above(p, v, SkeletonJoint.RightKnee, SkeletonJoint.LeftKnee, up, torso,
                        active ? _settings.legRaisedExit : _settings.legRaisedEnter);
                default:
                    return false;
            }
        }

        // joint is more than threshold torso lengths above the reference joint, along the body's up direction
        private static bool Above(Vector2[] p, bool[] v, SkeletonJoint joint, SkeletonJoint reference, Vector2 up,
            float torso, float threshold)
        {
            if (!Visible(v, joint, reference)) return false;
            return Vector2.Dot(At(p, joint) - At(p, reference), up) / torso > threshold;
        }

        private void Confirm(SkeletonMovement movement, bool raw)
        {
            int i = (int)movement;
            if (raw == _active[i])
            {
                _disagree[i] = 0;
                return;
            }
            if (++_disagree[i] < Mathf.Max(1, _settings.confirmResults)) return;
            _disagree[i] = 0;
            _active[i] = raw;
            _changes.Add(new SkeletonMovementChange(movement, raw));
            if (raw && (movement == SkeletonMovement.LeftLegRaised || movement == SkeletonMovement.RightLegRaised))
            {
                LegLifts++;
            }
        }

        private static Vector2 At(Vector2[] p, SkeletonJoint joint)
        {
            return p[(int)joint];
        }

        private static bool Visible(bool[] v, params SkeletonJoint[] joints)
        {
            foreach (SkeletonJoint joint in joints)
            {
                if (!v[(int)joint]) return false;
            }
            return true;
        }
    }
}
