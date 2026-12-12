// RaceSetup.cs — builds the boats of a race (shared by the game and the headless tests). Pure C#.
using System;

namespace FoilLab.Sim
{
    public static class RaceSetup
    {
        /// <summary>Pre-start pose of boat i of n: spread along the line in the box, alternate tacks on a beam reach.</summary>
        public static void StartPose(RaceCourse c, int i, int n, out double x, out double z, out int side)
        {
            double spread = Math.Min(c.LineLength * 0.7, 55.0 * (n - 1));
            x = c.CenterX + (n > 1 ? (i / (double)(n - 1) - 0.5) * spread : 0);
            z = c.LineZ - 58 - 12 * (i % 3); side = (i & 1) == 0 ? 1 : -1;
        }

        /// <summary>The player's boat joins the race: reset her sim to her pre-start pose (a beam reach, the same sheets as the trimmers).</summary>
        public static void PlacePlayer(FoilSim sim, RaceCourse c, int i, int n)
        {
            StartPose(c, i, n, out double x, out double z, out int side);
            RaceMath.Trim(90, out double m, out double j);
            double t = sim.St.T;
            sim.Reset(new ResetOptions { Controls = new ControlPatch { Twa = 90, MainSheet = m, JibSheet = j }, U0 = 3, Px = x, Pz = z, TackSide = side });
            sim.St.T = t;
        }

        /// <summary>An AI boat: its own FoilSim of the player's class with the player's controls (wind, foil, assist), real physics.</summary>
        public static RaceBoat MakeAi(RaceDirector dir, int index, int total, string boatClass, SimControls playerCtl, IWaveField waves,
            AiSkill skill, uint seed, double simTime, Action<FoilSim> tune = null)
        {
            var c = playerCtl.Clone(); c.Helm = HelmMode.Twa; c.Twa = 90; c.AutoRake = true; c.Rudder = 0; c.CrewMode = CrewMode.Hike;
            var sim = new FoilSim(boatClass, c, waves);
            tune?.Invoke(sim);   // BoatTuningPreset.ApplyTo etc.: the same tuning the player has
            StartPose(dir.Course, index, total, out double x, out double z, out int side);
            RaceMath.Trim(90, out double m, out double j);
            sim.Reset(new ResetOptions { Controls = new ControlPatch { Twa = 90, MainSheet = m, JibSheet = j, AutoRake = true, CrewMode = CrewMode.Hike }, U0 = 3, Px = x, Pz = z, TackSide = side });
            sim.St.T = simTime;
            var b = new RaceBoat("AI " + index, index, false, sim, dir.Course.Stages);
            b.Ai = new AiSailorController(b, dir, skill, seed);
            dir.Add(b);
            return b;
        }
    }

    /// <summary>A whole race with no renderer: AI boats (and optionally a player-like scripted boat) on a course, for tests and tuning.</summary>
    public sealed class HeadlessRace
    {
        public RaceDirector Dir = new RaceDirector();
        public int Nans; public double MaxIronsSeconds; public int CapsizeResets;
        double[] _irons;

        public static HeadlessRace Create(string boatClass, int nAi, AiSkill[] skills, double tws, RaceCourse course, double preStart = 30, double gust = 0, double shift = 0, uint seed = 7)
        {
            var h = new HeadlessRace(); h.Dir.Course = course;
            var ctl = new SimControls { Tws = tws, Gust = gust, Shift = shift, WindSeed = 3 };
            for (int i = 0; i < nAi; i++) RaceSetup.MakeAi(h.Dir, i, nAi, boatClass, ctl, null, skills[i % skills.Length], seed + (uint)i * 101u, 0);
            h._irons = new double[nAi];
            h.Dir.Begin(preStart);
            return h;
        }

        /// <summary>Runs until every boat has finished or maxSeconds of race clock pass. Returns true when all finished.</summary>
        public bool Run(double maxSeconds)
        {
            double H = RaceDirector.H;
            while (Dir.Clock < maxSeconds && Dir.Phase != RacePhase.Finished)
            {
                Dir.Tick(H);
                for (int i = 0; i < Dir.Count; i++)
                {
                    var b = Dir.Boats[i]; var o = b.Sim.Out;
                    double s = o.Px + o.Pz + o.U + o.Heading + o.Roll + o.Pitch + o.SpeedKt;
                    if (double.IsNaN(s) || double.IsInfinity(s)) Nans++;
                    if (b.Ai != null)
                    {
                        if (b.Ai.Mode == AiMode.Recover) { _irons[i] += H; if (_irons[i] > MaxIronsSeconds) MaxIronsSeconds = _irons[i]; } else _irons[i] = 0;
                    }
                }
            }
            for (int i = 0; i < Dir.Count; i++) if (Dir.Boats[i].Ai != null) CapsizeResets += Dir.Boats[i].Ai.Capsizes;
            return Dir.Phase == RacePhase.Finished && AllFinished();
        }
        public bool AllFinished() { for (int i = 0; i < Dir.Count; i++) if (!Dir.Boats[i].Finished(Dir.Course)) return false; return true; }
    }
}
