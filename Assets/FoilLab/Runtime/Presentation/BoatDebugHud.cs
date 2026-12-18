// BoatDebugHud.cs — optional toggleable validation overlay (F3). Shows the active map profile, speed, leeway, apparent wind,
// lift / drag figures, and draws CoM / sail CoE markers plus drive and side-force rays in the Game view (Debug.Draw).
// Under PhysicsModel.Realism it adds the regime, righting arm, CE–CLR balance, rudder stall, added-mass ratios and integrator
// health. The text is rebuilt at 5 Hz with allocation-free number formatting, so the HUD does not churn the GC.
// The sea panel under it hot-swaps the sea state (Map / Lake / Bay / Ocean, with that regime's water look) and scrubs the true
// wind 0–30 kt, with the wave heights the sim is riding. Self-installs; hidden until toggled.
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

        readonly StringBuilder _sb = new StringBuilder(1024);
        GUIStyle _style;
        string _text = "";
        float _nextText;
        static readonly string[] RegimeName = { "displacement", "semi-planing", "planing", "foiling" };
        static readonly string[] SeaButtons = { "Map", "Lake", "Bay", "Ocean" };
        const float SeaPanelH = 74;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD   // debug overlay: release players get no IMGUI cost and no F3 hotkey
            if (FindFirstObjectByType<BoatDebugHud>() == null && FindFirstObjectByType<SimRunner>() != null)
                new GameObject("BoatDebugHud").AddComponent<BoatDebugHud>();
#endif
        }

        void Awake() => useGUILayout = false;   // OnGUI draws with GUI.* only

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
            if (o.Model == PhysicsModel.Realism && o.ClrX != 0)
                Mark(pos + rot * SimToUnity.Point(new V3(runner.Sim.St.CgB.x + o.ClrX, 0, 0)), Color.blue);                // CLR at the waterline
            Debug.DrawRay(coe, rot * new Vector3((float)o.Drive, 0, 0) * arrowScale, Color.green);                       // drive (along boat x)
            Debug.DrawRay(coe, rot * new Vector3(0, 0, -(float)o.SideF) * arrowScale, Color.red);                        // side force
            Debug.DrawRay(com, Vector3.up * (float)o.LiftVert * arrowScale, Color.white);                                // foil lift
            Debug.DrawRay(com, rot * Vector3.back * (float)(o.FoilDrag + o.WaveDrag) * arrowScale, Color.magenta);       // hydro drag
        }

        static void Mark(Vector3 p, Color c) { Debug.DrawRay(p - Vector3.up * .15f, Vector3.up * .3f, c); Debug.DrawRay(p - Vector3.right * .15f, Vector3.right * .3f, c); }

        void OnGUI()
        {
            if (SailingSim.UI.UiVisibility.Hidden) return;
            if (!visible || runner == null || runner.Sim == null) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = false };
            if (Time.unscaledTime >= _nextText) { _nextText = Time.unscaledTime + 0.2f; _text = Build(runner.Sim); BuildSea(); }
            bool rz = runner.Sim.Out.Model == PhysicsModel.Realism;
            float h = rz ? 262 : 150;
            GUI.Box(new Rect(12, 12, 480, h), GUIContent.none);
            GUI.Label(new Rect(20, 16, 470, h - 4), _text, _style);
            SeaPanel(12, 16 + h);
        }

        // Sea state: regime switch (null = the map's own) and a true-wind scrub, straight into the sim's controls
        void SeaPanel(float x, float y)
        {
            GUI.Box(new Rect(x, y, 480, SeaPanelH), GUIContent.none);
            int cur = env == null || !env.RegimeOverride.HasValue ? 0 : 1 + (int)env.RegimeOverride.Value;
            int pick = GUI.Toolbar(new Rect(x + 8, y + 6, 300, 22), cur, SeaButtons);
            if (pick != cur && env != null) env.SetRegimeOverride(pick == 0 ? (SeaRegime?)null : (SeaRegime)(pick - 1));
            var ctl = runner.Sim.Ctl;
            GUI.Label(new Rect(x + 8, y + 34, 90, 20), "Wind (kt)", _style);
            float tws = GUI.HorizontalSlider(new Rect(x + 90, y + 40, 300, 16), (float)ctl.Tws, 0f, 30f);
            tws = Mathf.Round(tws * 2f) / 2f;
            if (Mathf.Abs(tws - (float)ctl.Tws) > 0.01f)
            {
                runner.Sim.SetControls(new ControlPatch { Tws = tws });
                if (runner.Settings != null) runner.Settings.controls.Tws = tws;   // so the live-controls sync keeps it
            }
            GUI.Label(new Rect(x + 398, y + 34, 80, 20), _seaText, _style);
            GUI.Label(new Rect(x + 8, y + 54, 470, 20), _seaLine, _style);
        }

        string _seaText = "", _seaLine = "";

        void BuildSea()
        {
            var sb = _sb.Clear();
            F(runner.Sim.Ctl.Tws, 1); _seaText = sb.ToString();
            sb.Clear();
            var w = runner.Waves;
            if (w == null) { _seaLine = "No waves"; return; }
            if (w.Spectrum == WaveSpectrum.Sea)
            {
                var f = w.Sea;
                sb.Append(env != null && env.Look != null ? env.Look.seaRegime.ToString() : "Lake").Append(": Hs "); F(f.HsTotal, 2);
                sb.Append(" m  (wind sea "); F(f.HsWind, 2); sb.Append(", swell "); F(f.HsSwell, 2); sb.Append(")  ");
                sb.Append(f.Displaced).Append(" ridden + ").Append(f.Count - f.Displaced).Append(" detail waves");
            }
            else { sb.Append(w.Spectrum.ToString()).Append(": Hs "); F(w.Hs(), 2); sb.Append(" m"); }
            _seaLine = sb.ToString();
        }

        string Build(FoilSim sim)
        {
            var o = sim.Out; var b = sim.Boat; var sb = _sb.Clear();
            sb.Append("Map profile: ");
            if (env != null && env.Active != null) sb.Append(env.Active.name).Append(" (").Append(env.Active.archetype.ToString()).Append(')'); else sb.Append("none");
            sb.Append("   model ").Append(o.Model == PhysicsModel.Realism ? "Realism" : "Legacy").Append('\n');
            sb.Append("Speed "); F(o.SpeedKt, 1); sb.Append(" kt   leeway "); F(o.LeewayDeg, 1); sb.Append("°   heel "); F(-o.Roll * o.CrewSide * SimMath.R2D, 1); sb.Append("°\n");
            sb.Append("Apparent wind "); F(o.Aws / SimMath.KT, 1); sb.Append(" kt @ "); F(o.Awa * SimMath.R2D, 0); sb.Append("°  (true "); F(o.WindKt, 1); sb.Append(" kt)\n");
            sb.Append("Drive "); F(o.Drive, 0); sb.Append(" N  side "); F(o.SideF, 0); sb.Append(" N\n");
            sb.Append("Foil lift "); F(o.LiftVert, 0); sb.Append(" N  foil drag "); F(o.FoilDrag, 0); sb.Append(" N  wave drag "); F(o.WaveDrag, 0); sb.Append(" N\n");
            sb.Append("Ride "); F(o.Ride * 100, 0); sb.Append(" cm   flight "); F(o.Flight, 2); sb.Append('\n');
            if (o.Model == PhysicsModel.Realism)
            {
                sb.Append("Regime ").Append(RegimeName[Mathf.Clamp(o.Regime, 0, 3)]).Append("   Fr "); F(o.Fr, 2); sb.Append("   GZ "); F(o.Gz, 2); sb.Append(" m\n");
                double off = o.CeX - o.ClrX, lwl = b.Hull.Length;
                sb.Append("CE–CLR "); F(off, 2); sb.Append(" m ("); F(100 * off / lwl, 1); sb.Append("% LWL)   CE height "); F(o.CeHeight, 1); sb.Append(" m\n");
                sb.Append("Rudder "); F(o.RudderDeg, 1); sb.Append('°'); if (o.RudderStall) sb.Append("  STALL"); sb.Append('\n');
                double m = b.Mass.Total;
                sb.Append("Added mass / m: sway "); F(o.AddedSway / m, 2); sb.Append("  heave "); F(o.AddedHeave / m, 2); sb.Append('\n');
                sb.Append("Hull drag: resid "); F(o.ResidDrag, 0); sb.Append(" N  friction "); F(o.FrictionDrag, 0); sb.Append(" N  wet "); F(o.WetArea, 1); sb.Append(" m²\n");
                sb.Append("Substeps ").Append(o.Substeps).Append("   clamp hits ").Append(o.ClampHits); if (o.Capsized) sb.Append("   CAPSIZED"); sb.Append('\n');
            }
            sb.Append("Yellow = CoM   Cyan = sail CoE").Append(o.Model == PhysicsModel.Realism ? "   Blue = CLR" : "").Append("   F3 toggles");
            return sb.ToString();
        }

        /// <summary>Append a fixed-point number without the boxing / string churn of double.ToString.</summary>
        void F(double v, int dp)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) { _sb.Append('?'); return; }
            long scale = dp == 0 ? 1 : dp == 1 ? 10 : 100;
            long n = (long)System.Math.Round(System.Math.Abs(v) * scale);
            if (v < 0 && n != 0) _sb.Append('-');
            _sb.Append(n / scale);
            if (dp > 0) { _sb.Append('.'); long f = n % scale; if (dp == 2 && f < 10) _sb.Append('0'); _sb.Append(f); }
        }
    }
}
