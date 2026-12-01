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
    /// below the "exit" value (hysteresis). Defaults from a cued recording on the ARML (2026-12-01, one person, 2-3 m):
    /// wrists hang at about -0.9 below the shoulders and reach about 0 when the arm is raised sideways (more when
    /// raised overhead); knees are -0.86 .. -0.56 below their hip when standing and about -0.1 when lifted.
    /// </summary>
    [Serializable]
    public class SkeletonMovementSettings
    {
        [Tooltip("Arm raised: the wrist above this height relative to its shoulder (0 = shoulder height, about -0.9 " +
            "hanging). The default counts an arm raised sideways to shoulder height or higher.")]
        public float armRaisedEnter = -0.35f;
        public float armRaisedExit = -0.55f;

        [Tooltip("Leg raised: the knee above this height relative to its own hip (0 = hip height, about -0.7 standing)")]
        public float legRaisedEnter = -0.35f;
        public float legRaisedExit = -0.45f;

        [Tooltip("A movement starts or ends after this many results in a row agree"), Range(1, 10)]
        public int confirmResults = 2;

        [Tooltip("A movement whose joints are briefly not visible keeps its state for this many results (about 0.5 s at " +
            "15 results/s), then counts as ended. Under white projection the knees drop below the confidence threshold " +
            "for a few results at a time."), Range(0, 30)]
        public int hiddenHoldResults = 8;
    }

    /// <summary>
    /// Recognises arm and leg raises from skeleton joints in image pixels: a wrist relative to its shoulder, a knee
    /// relative to its own hip (not the other knee, which the raised leg often hides). A rule needs all its joints visible
    /// to start. When they disappear briefly the movement keeps its state (hiddenHoldResults); when they stay hidden
    /// longer it counts as "not raised", so it can end but never start (e.g. legs out of the image).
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
        private readonly int[] _hiddenFor = new int[Enum.GetValues(typeof(SkeletonMovement)).Length];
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
            Array.Clear(_hiddenFor, 0, _hiddenFor.Length);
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
                int i = (int)movement;
                if (bodyKnown && TryMeasure(movement, pixelPositions, visible, up, torso, out bool raised))
                {
                    _hiddenFor[i] = 0;
                    Confirm(movement, raised);
                }
                else if (_hiddenFor[i] < _settings.hiddenHoldResults)
                {
                    // joints briefly not visible: keep the state
                    _hiddenFor[i]++;
                }
                else
                {
                    // hidden for too long: not raised (it can end, never start)
                    Confirm(movement, false);
                }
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

        // False when the rule's joints are not visible; otherwise whether the movement's joint is raised
        private bool TryMeasure(SkeletonMovement movement, Vector2[] p, bool[] v, Vector2 up, float torso, out bool raised)
        {
            bool active = _active[(int)movement];
            bool arm = movement == SkeletonMovement.LeftArmRaised || movement == SkeletonMovement.RightArmRaised;
            SkeletonJoint joint, reference;
            switch (movement)
            {
                case SkeletonMovement.LeftArmRaised: joint = SkeletonJoint.LeftWrist; reference = SkeletonJoint.LeftShoulder; break;
                case SkeletonMovement.RightArmRaised: joint = SkeletonJoint.RightWrist; reference = SkeletonJoint.RightShoulder; break;
                case SkeletonMovement.LeftLegRaised: joint = SkeletonJoint.LeftKnee; reference = SkeletonJoint.LeftHip; break;
                case SkeletonMovement.RightLegRaised: joint = SkeletonJoint.RightKnee; reference = SkeletonJoint.RightHip; break;
                default: raised = false; return false;
            }
            raised = false;
            if (!Visible(v, joint, reference)) return false;
            float threshold = arm
                ? (active ? _settings.armRaisedExit : _settings.armRaisedEnter)
                : (active ? _settings.legRaisedExit : _settings.legRaisedEnter);
            // joint higher than threshold torso lengths relative to the reference, along the body's up direction
            raised = Vector2.Dot(At(p, joint) - At(p, reference), up) / torso > threshold;
            return true;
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
