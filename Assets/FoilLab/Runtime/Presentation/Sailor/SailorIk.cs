// SailorIk.cs — allocation-free math for the procedural sailor (SailorRigController): framerate-independent damping, an analytic
// two-bone IK solve, and stance blending. Pure functions over Unity vector types so EditMode tests can pin them down.
using UnityEngine;

namespace FoilLab
{
    public enum SailorStance { Seated = 0, Hiking = 1, Trapeze = 2 }

    public static class SailorIk
    {
        /// <summary>Fraction of the remaining gap to close this frame: 1 - exp(-k·dt), framerate independent.</summary>
        public static float DampT(float k, float dt) => 1f - Mathf.Exp(-Mathf.Max(0f, k) * Mathf.Max(0f, dt));

        public static float Damp(float current, float target, float k, float dt) => current + (target - current) * DampT(k, dt);
        public static Vector3 Damp(Vector3 current, Vector3 target, float k, float dt) => current + (target - current) * DampT(k, dt);

        /// <summary>Middle joint (knee / elbow) for a two-bone chain from root to target with the given segment lengths, bent
        /// toward pole. The reach is clamped to just short of full extension (and just past full fold) so the solve never flips.</summary>
        public static Vector3 SolveMid(Vector3 root, Vector3 target, float upperLen, float lowerLen, Vector3 pole)
        {
            Vector3 d = target - root;
            float len = d.magnitude;
            Vector3 dir = len > 1e-5f ? d / len : Vector3.down;
            float reach = Mathf.Clamp(len, Mathf.Abs(upperLen - lowerLen) + 1e-3f, upperLen + lowerLen - 1e-3f);
            float cosA = Mathf.Clamp((upperLen * upperLen + reach * reach - lowerLen * lowerLen) / (2f * upperLen * reach), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 bend = Vector3.ProjectOnPlane(pole - root, dir);
            if (bend.sqrMagnitude < 1e-8f) bend = Vector3.ProjectOnPlane(Vector3.forward, dir);
            if (bend.sqrMagnitude < 1e-8f) bend = Vector3.ProjectOnPlane(Vector3.right, dir);
            bend.Normalize();
            return root + dir * (upperLen * cosA) + bend * (upperLen * sinA);
        }

        /// <summary>Two-bone IK on live transforms: swings upper so its child sits on the solved middle joint, then swings lower so
        /// end lands on target (or as close as the chain reaches). Minimal-arc swings keep the rest pose's twist. No allocation.</summary>
        public static void SolveChain(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole, float weight = 1f)
        {
            if (weight <= 0f) return;
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float lu = Vector3.Distance(a, b), ll = Vector3.Distance(b, c);
            if (lu < 1e-4f || ll < 1e-4f) return;
            Vector3 mid = SolveMid(a, target, lu, ll, pole);
            Quaternion q1 = Quaternion.FromToRotation(b - a, mid - a);
            upper.rotation = Quaternion.Slerp(Quaternion.identity, q1, weight) * upper.rotation;
            b = lower.position; c = end.position;
            Quaternion q2 = Quaternion.FromToRotation(c - b, target - b);
            lower.rotation = Quaternion.Slerp(Quaternion.identity, q2, weight) * lower.rotation;
        }

        /// <summary>Target weights (seated, hiking, trapeze) for a stance; Crossing folds hiking/trapeze back toward seated.</summary>
        public static Vector3 StanceTarget(SailorStance s) =>
            s == SailorStance.Trapeze ? new Vector3(0, 0, 1) : s == SailorStance.Hiking ? new Vector3(0, 1, 0) : new Vector3(1, 0, 0);

        /// <summary>Damps blend weights toward a stance and renormalises so they always sum to 1.</summary>
        public static Vector3 BlendStance(Vector3 w, SailorStance s, float k, float dt)
        {
            w = Damp(w, StanceTarget(s), k, dt);
            float sum = w.x + w.y + w.z;
            return sum > 1e-5f ? w / sum : StanceTarget(s);
        }

        /// <summary>Crossing progress → duck amount (0 at either rail, 1 mid-trampoline under the boom), smooth at the ends.</summary>
        public static float Duck(float lateralFrom, float lateralTo, float lateralNow)
        {
            float span = lateralTo - lateralFrom;
            if (Mathf.Abs(span) < 1e-4f) return 0f;
            float t = Mathf.Clamp01((lateralNow - lateralFrom) / span);
            return Mathf.Sin(t * Mathf.PI);
        }

        /// <summary>Hand on a pivoting stick (tiller extension): the grip sits stickLen from the pivot, along the line to where the
        /// hand would naturally rest. Returns the grip; the stick then aims from pivot to grip.</summary>
        public static Vector3 StickGrip(Vector3 pivot, Vector3 naturalHand, float stickLen)
        {
            Vector3 d = naturalHand - pivot;
            float m = d.magnitude;
            return m > 1e-5f ? pivot + d * (stickLen / m) : pivot + Vector3.forward * stickLen;
        }
    }
}
