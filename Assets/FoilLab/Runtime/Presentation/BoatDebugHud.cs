// BoatDebugHud.cs — optional toggleable validation overlay (F3). Shows the active map profile, speed, leeway, apparent wind,
// lift / drag figures, and draws CoM / sail CoE markers plus drive and side-force rays in the Game view (Debug.Draw).
// Self-installs; hidden until toggled.
using System.Text;
using FoilLab.Sim;
using UnityEngine;
#if FOILLAB_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FoilLab
{
    public sealed class BoatDebugHud : MonoBehaviour
    {
        public bool visible;
        [SerializeField] SimRunner runner;
        [SerializeField] MapEnvironmentController env;
        [SerializeField] float arrowScale = 0.002f;   // metres per newton

        readonly StringBuilder _sb = new StringBuilder(512);
        GUIStyle _style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (FindFirstObjectByType<BoatDebugHud>() == null && FindFirstObjectByType<SimRunner>() != null)
                new GameObject("BoatDebugHud").AddComponent<BoatDebugHud>();
        }

        void Start()
        {
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            if (env == null) env = FindFirstObjectByType<MapEnvironmentController>();
        }

        void Update()
        {
#if FOILLAB_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame) visible = !visible;
#endif
            if (!visible || runner == null || runner.Sim == null) return;
            var o = runner.Sim.Out; var b = runner.Sim.Boat;
            runner.GetInterpolatedPose(out var pos, out var rot);
            var com = pos + rot * SimToUnity.Point(runner.Sim.St.CgB);
            var coe = pos + rot * SimToUnity.Point(b.Rig.MainCE);
            Mark(com, Color.yellow); Mark(coe, Color.cyan);
            Debug.DrawRay(coe, rot * new Vector3((float)o.Drive, 0, 0) * arrowScale, Color.green);                       // drive (along boat x)
            Debug.DrawRay(coe, rot * new Vector3(0, 0, -(float)o.SideF) * arrowScale, Color.red);                        // side force
            Debug.DrawRay(com, Vector3.up * (float)o.LiftVert * arrowScale, Color.white);                                // foil lift
            Debug.DrawRay(com, rot * Vector3.back * (float)(o.FoilDrag + o.WaveDrag) * arrowScale, Color.magenta);       // hydro drag
        }

        static void Mark(Vector3 p, Color c) { Debug.DrawRay(p - Vector3.up * .15f, Vector3.up * .3f, c); Debug.DrawRay(p - Vector3.right * .15f, Vector3.right * .3f, c); }

        void OnGUI()
        {
            if (!visible || runner == null || runner.Sim == null) return;
            var o = runner.Sim.Out;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = false };
            _sb.Clear()
               .Append("Map profile: ").Append(env != null && env.Active != null ? env.Active.name + " (" + env.Active.archetype + ")" : "none").Append('\n')
               .Append("Speed ").Append(o.SpeedKt.ToString("0.0")).Append(" kt   leeway ").Append(o.LeewayDeg.ToString("0.0")).Append("°\n")
               .Append("Apparent wind ").Append((o.Aws / SimMath.KT).ToString("0.0")).Append(" kt @ ").Append((o.Awa * SimMath.R2D).ToString("0")).Append("°  (true ").Append(o.WindKt.ToString("0.0")).Append(" kt)\n")
               .Append("Drive ").Append(o.Drive.ToString("0")).Append(" N  side ").Append(o.SideF.ToString("0")).Append(" N\n")
               .Append("Foil lift ").Append(o.LiftVert.ToString("0")).Append(" N  foil drag ").Append(o.FoilDrag.ToString("0")).Append(" N  wave drag ").Append(o.WaveDrag.ToString("0")).Append(" N\n")
               .Append("Ride ").Append((o.Ride * 100).ToString("0")).Append(" cm   flight ").Append(o.Flight.ToString("0.00")).Append('\n')
               .Append("Yellow = CoM   Cyan = sail CoE   F3 toggles");
            GUI.Box(new Rect(12, 12, 460, 150), GUIContent.none);
            GUI.Label(new Rect(20, 16, 450, 146), _sb.ToString(), _style);
        }
    }
}
