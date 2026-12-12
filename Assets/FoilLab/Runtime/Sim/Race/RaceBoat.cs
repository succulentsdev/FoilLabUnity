// RaceBoat.cs — one boat in a race (the player's or an AI's): its sim, its race state (start status, next stage, rounding progress,
// times) and the per-tick values the AI and the HUD read. Pure C#.
using System;

namespace FoilLab.Sim
{
    public enum StartStatus { PreStart, Ocs, Started }

    public sealed class RaceBoat
    {
        public readonly string Name; public readonly int Index; public readonly bool IsPlayer;
        public readonly FoilSim Sim;
        public AiSailorController Ai;                // null for the player
        public readonly double Length;               // hull length, m

        // race state
        public StartStatus Start = StartStatus.PreStart;
        public int Stage;                            // next stage to complete (RaceCourse numbering); > FinishStage = finished
        public int Progress, PrevQuad;               // windward-mark rounding: 0..3 steps done, the quadrant last tick
        public double StartTime = double.NaN, FinishTime = double.NaN;   // race clock (s)
        public readonly double[] StageTimes;         // clock at which each stage was completed (NaN = not yet)
        public int Place = 1;
        public double DistToGo, GapSec;
        public int MarkTouches;
        public bool OverEarly;                       // currently above the line before the gun (the HUD warns; OCS is judged at the gun)

        // kinematics (m/s, the sim frame), refreshed by the director every tick
        public double X, Z, Psi, Vx, Vz, Speed;
        public double PrevX, PrevZ; public bool HavePrev;

        public bool Finished(RaceCourse c) => Stage > c.FinishStage;

        public RaceBoat(string name, int index, bool isPlayer, FoilSim sim, int stages)
        {
            Name = name; Index = index; IsPlayer = isPlayer; Sim = sim; StageTimes = new double[stages + 1];
            for (int i = 0; i < StageTimes.Length; i++) StageTimes[i] = double.NaN;
            Length = Math.Max(3.5, sim.Boat.Hull.Length);
            Stage = -1; PrevQuad = 0;
            Refresh();
        }

        /// <summary>Pose and ground velocity from the sim (the same expressions the integrator uses to move the boat).</summary>
        public void Refresh()
        {
            var st = Sim.St; double c = Math.Cos(st.Psi), s = Math.Sin(st.Psi);
            X = st.Px; Z = st.Pz; Psi = st.Psi;
            Vx = st.U * c + st.W * s; Vz = -st.U * s + st.W * c; Speed = Math.Sqrt(Vx * Vx + Vz * Vz);
        }

        /// <summary>Stage -1 = before the start (the line is the target).</summary>
        public int NavStage => Start == StartStatus.Started ? Stage : -1;
    }
}
