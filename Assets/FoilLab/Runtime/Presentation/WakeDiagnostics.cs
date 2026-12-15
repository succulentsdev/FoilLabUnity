// WakeDiagnostics.cs — switches for taking the hull wake apart (EnvironmentView's Wake Diagnostics). Every gain starts at 1, which
// changes nothing; each scales one source on its own, so a comparison changes one thing at a time. None of them touches foam,
// bubbles, spray or the foil sources. The log (Logs/wake.log in the editor) writes per-hull emitter numbers and the wide wake's
// height from one GPU snapshot. Reference: the hull wake handoff's isolation passes, Docs/HDRP_WAKE.md.
using System;
using UnityEngine;

namespace FoilLab
{
    [Serializable]
    public sealed class WakeDiagnostics
    {
        [Tooltip("BowMound's mound and trough height forcing in the wide wake (not its foam). 1 = no change, 0 = off.")]
        [Range(0f, 3f)] public float bowMound = 1f;
        [Tooltip("The hull flanks' outward push (AcrossAccel) in the wide wake, alone. Stamp widths and foam stay. 1 = no change.")]
        [Range(0f, 3f)] public float acrossAccel = 1f;
        [Tooltip("The local hull water's own hull forcing (its foam source stays). 1 = no change, 0 = no new local waves.")]
        [Range(0f, 3f)] public float localSource = 1f;
        [Tooltip("How much of the local hull water's height and slope the water shows in place of the wide wake. 1 = no change, " +
                 "0 = the wide wake alone, above 1 = the local signal scaled up.")]
        [Range(0f, 3f)] public float localComposite = 1f;
        [Tooltip("Bring back the older local/wide composition for a before-and-after look: the local hull water added on top of the " +
                 "wide wake everywhere, the wide wake cut only along the bow run. Off = one field per place (LocalWideHandover).")]
        public bool oldLocalOverlap;
        [Tooltip("Height of the analytic ridge attached to the bow (FL_Bow). 1 = no change, 0 = flat.")]
        [Range(0f, 3f)] public float attachedRidge = 1f;
        [Tooltip("The wide wake height the boat's own hydrostatics read back. 1 = no change, 0 = the boat ignores its wake.")]
        [Range(0f, 3f)] public float physicsFeedback = 1f;
        [Tooltip("Write per-hull wake numbers to Logs/wake.log (editor) every interval below.")]
        public bool log;
        [Tooltip("Seconds of sim time between log entries.")]
        [Range(0.1f, 5f)] public float logEvery = 0.5f;

        public bool Neutral => bowMound == 1f && acrossAccel == 1f && localSource == 1f && localComposite == 1f &&
                               attachedRidge == 1f && physicsFeedback == 1f && !oldLocalOverlap;

        public string Describe() =>
            $"bowMound={bowMound:0.##} acrossAccel={acrossAccel:0.##} localSource={localSource:0.##} localComposite={localComposite:0.##} " +
            $"attachedRidge={attachedRidge:0.##} physicsFeedback={physicsFeedback:0.##}" + (oldLocalOverlap ? " oldLocalOverlap" : "");
    }
}
