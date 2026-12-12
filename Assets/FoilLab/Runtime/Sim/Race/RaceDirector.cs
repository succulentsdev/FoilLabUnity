// RaceDirector.cs — the race: countdown, the gun, OCS, mark roundings, finish, standings. Pure C#, allocation-free per tick.
// The host calls Tick(dt) once per fixed step AFTER the player's sim has stepped: the director runs each AI sailor, steps each AI
// sim, then updates every boat's race state from its sim pose.
using System;

namespace FoilLab.Sim
{
    public enum RacePhase { Idle, PreStart, Racing, Finished }
    public enum RaceFormat { Match1v1, Fleet1v3 }

    /// <summary>What just happened (the host turns these into toasts / audio; read Cue / Event after Tick).</summary>
    public enum RaceEventKind { None, Cue, Gun, Ocs, OcsCleared, Started, MarkRounded, GatePassed, Finished, MarkTouched }

    public sealed class RaceDirector
    {
        public const double H = 1.0 / FoilSim.Hz;
        public RaceCourse Course;
        public RaceBoat[] Boats = new RaceBoat[4]; public int Count;
        public RacePhase Phase = RacePhase.Idle;
        public double Clock;                          // s; negative until the gun
        public double PreStartSeconds = 60;
        public double ShoreSafe = 40;                 // m of clearance the AI keeps
        public Func<double, double, double> Clearance;   // distance to land / hazards, m (null = open water)
        public RaceBoat Player;

        // events (a small ring; the host drains it with TryEvent, no allocation)
        public struct Evt { public RaceEventKind Kind; public int Boat, Arg; }
        readonly Evt[] _ev = new Evt[64]; int _evHead, _evTail;
        public bool TryEvent(out Evt e) { if (_evTail == _evHead) { e = default; return false; } e = _ev[_evTail]; _evTail = (_evTail + 1) % _ev.Length; return true; }
        void Push(RaceEventKind k, int boat, int arg = 0) { _ev[_evHead] = new Evt { Kind = k, Boat = boat, Arg = arg }; _evHead = (_evHead + 1) % _ev.Length; if (_evHead == _evTail) _evTail = (_evTail + 1) % _ev.Length; }
        int _lastCue = int.MaxValue; bool _gun;
        public double FinishedAt = double.NaN;        // clock when the race was ruled over

        public RaceBoat Add(RaceBoat b) { if (Count == Boats.Length) Array.Resize(ref Boats, Count * 2); Boats[Count++] = b; if (b.IsPlayer) Player = b; return b; }

        public void Begin(double preStartSeconds)
        {
            PreStartSeconds = preStartSeconds; Clock = -preStartSeconds; Phase = RacePhase.PreStart; _lastCue = int.MaxValue; _gun = false; FinishedAt = double.NaN;
            _evHead = _evTail = 0;
            for (int i = 0; i < Count; i++) { var b = Boats[i]; b.Refresh(); b.PrevX = b.X; b.PrevZ = b.Z; b.HavePrev = true; b.PrevQuad = Quad(b.X, b.Z); }
            Rank();
        }

        static readonly int[] CueSecs = { 60, 30, 20, 10, 5, 4, 3, 2, 1 };

        /// <summary>One fixed step: AI sailors think, AI sims step, then the race updates. dt = 1 / 120.</summary>
        public void Tick(double dt)
        {
            if (Phase == RacePhase.Idle) return;
            for (int i = 0; i < Count; i++) { var b = Boats[i]; if (b.Ai != null) { b.Ai.Update(dt); b.Sim.Step(dt); } }
            Clock += dt;
            for (int i = 0; i < Count; i++) Update(Boats[i], dt);
            if (Phase == RacePhase.PreStart)
            {
                int s = (int)Math.Ceiling(-Clock - 1e-9);
                if (s > 0 && s < _lastCue) for (int k = 0; k < CueSecs.Length; k++) if (CueSecs[k] == s) { _lastCue = s; Push(RaceEventKind.Cue, -1, s); break; }
                if (Clock >= 0) Gun();
            }
            if ((_tickN++ & 7) == 0) Rank();
            if (Phase == RacePhase.Racing)
            {
                bool all = true; for (int i = 0; i < Count; i++) if (!Boats[i].Finished(Course)) all = false;
                bool playerDone = Player != null && Player.Finished(Course);
                if (all || (playerDone && Clock - Player.FinishTime > 8)) { Phase = RacePhase.Finished; FinishedAt = Clock; Rank(); }
            }
        }
        int _tickN;

        void Gun()
        {
            _gun = true; Phase = RacePhase.Racing; Push(RaceEventKind.Gun, -1);
            for (int i = 0; i < Count; i++)
            {
                var b = Boats[i];
                if (b.Z > Course.LineZ) { b.Start = StartStatus.Ocs; Push(RaceEventKind.Ocs, i); }
            }
        }

        static int Quad(double x, double z, double mx, double mz) { bool above = z >= mz, right = x >= mx; return !above && !right ? 0 : above && !right ? 1 : above ? 2 : 3; }
        int Quad(double x, double z) => Quad(x, z, Course.MarkX, Course.MarkZ);

        void Update(RaceBoat b, double dt)
        {
            b.Refresh(); var C = Course; int idx = IndexOf(b);
            double px = b.PrevX, pz = b.PrevZ, x = b.X, z = b.Z;
            b.OverEarly = Clock < 0 && z > C.LineZ;
            bool crossUp = pz < C.LineZ && z >= C.LineZ, crossDown = pz >= C.LineZ && z < C.LineZ;
            double xc = crossUp || crossDown ? px + (x - px) * (C.LineZ - pz) / (z - pz) : 0;
            bool inLine = (crossUp || crossDown) && xc >= C.CommX && xc <= C.PinX;

            if (b.Start == StartStatus.Ocs)
            {
                if (z < C.LineZ - 2 && Clock >= 0) { b.Start = StartStatus.PreStart; Push(RaceEventKind.OcsCleared, idx); }
            }
            else if (b.Start == StartStatus.PreStart)
            {
                if (Clock >= 0 && crossUp && inLine)
                {
                    b.Start = StartStatus.Started; b.StartTime = Clock; b.Stage = 0; b.Progress = 0; b.PrevQuad = Quad(x, z); Push(RaceEventKind.Started, idx);
                }
            }
            else if (b.Stage <= C.FinishStage)
            {
                int st = b.Stage;
                if (st == C.FinishStage)
                {
                    if (crossUp && inLine) { b.StageTimes[st] = Clock; b.FinishTime = Clock; b.Stage = st + 1; Push(RaceEventKind.Finished, idx); }
                }
                else if ((st & 1) == 0)
                {
                    int q = Quad(x, z), pq = b.PrevQuad;
                    if (b.Progress == 0) { if (q == 1 && pq == 0) b.Progress = 1; }
                    else if (b.Progress == 1) { if (q == 2 && pq == 1) b.Progress = 2; else if (q == 0) b.Progress = 0; }
                    else if (b.Progress == 2) { if (q == 3 && pq == 2) { b.StageTimes[st] = Clock; b.Stage = st + 1; b.Progress = 0; Push(RaceEventKind.MarkRounded, idx, st); } else if (q == 1) b.Progress = 1; }
                    b.PrevQuad = q;
                    double dx = x - C.MarkX, dz = z - C.MarkZ;
                    if (dx * dx + dz * dz < C.MarkRadius * C.MarkRadius) { b.MarkTouches++; Push(RaceEventKind.MarkTouched, idx); }
                }
                else
                {
                    bool down = pz >= C.GateZ && z < C.GateZ;
                    if (down)
                    {
                        double gx = px + (x - px) * (C.GateZ - pz) / (z - pz);
                        if (gx >= C.GateX0 && gx <= C.GateX1) { b.StageTimes[st] = Clock; b.Stage = st + 1; b.PrevQuad = Quad(x, z); b.Progress = 0; Push(RaceEventKind.GatePassed, idx, st); }
                    }
                }
            }
            b.PrevX = x; b.PrevZ = z; b.HavePrev = true;
        }

        int IndexOf(RaceBoat b) { for (int i = 0; i < Count; i++) if (Boats[i] == b) return i; return -1; }

        /// <summary>Places: finished boats by finish time, then by stage reached, then by distance to go.</summary>
        public void Rank()
        {
            var C = Course; if (C == null) return;
            for (int i = 0; i < Count; i++) { var b = Boats[i]; b.DistToGo = b.Finished(C) ? 0 : C.DistanceToGo(b.X, b.Z, b.Start == StartStatus.Started ? b.Stage : 0); }
            for (int i = 0; i < Count; i++)
            {
                int place = 1; var a = Boats[i];
                for (int j = 0; j < Count; j++) if (j != i && Ahead(Boats[j], a)) place++;
                a.Place = place;
            }
            RaceBoat lead = null; for (int i = 0; i < Count; i++) if (Boats[i].Place == 1) lead = Boats[i];
            for (int i = 0; i < Count; i++)
            {
                var b = Boats[i];
                if (lead == null || b == lead) { b.GapSec = 0; continue; }
                if (b.Finished(C) && lead.Finished(C)) b.GapSec = b.FinishTime - lead.FinishTime;
                else b.GapSec = Math.Max(0, (b.DistToGo - lead.DistToGo) / Math.Max(2.0, 0.7 * Math.Max(b.Speed, 1.0)));
            }
        }

        bool Ahead(RaceBoat a, RaceBoat b)   // is a ahead of b?
        {
            var C = Course; bool fa = a.Finished(C), fb = b.Finished(C);
            if (fa != fb) return fa;
            if (fa) return a.FinishTime < b.FinishTime || (a.FinishTime == b.FinishTime && a.Index < b.Index);
            int sa = a.Start == StartStatus.Started ? a.Stage : -1, sb = b.Start == StartStatus.Started ? b.Stage : -1;
            if (sa != sb) return sa > sb;
            if (sa >= 0 && (sa & 1) == 0 && a.Progress != b.Progress) return a.Progress > b.Progress;
            if (Math.Abs(a.DistToGo - b.DistToGo) > 1e-6) return a.DistToGo < b.DistToGo;
            return a.Index < b.Index;
        }

        /// <summary>Heading / distance to a boat's next target (the HUD): metres and the compass-free bearing relative to the boat's bow, degrees.</summary>
        public void NextTarget(RaceBoat b, out double dist, out double relBearingDeg, out int stage)
        {
            stage = b.NavStage < 0 ? Course.FinishStage + (b.Start == StartStatus.Started ? 0 : 0) : b.NavStage;
            double tx, tz;
            if (b.NavStage < 0) { tx = Course.CenterX; tz = Course.LineZ; stage = -1; } else Course.StageTarget(b.NavStage, out tx, out tz);
            double rx = tx - b.X, rz = tz - b.Z; dist = Math.Sqrt(rx * rx + rz * rz);
            double brg = Math.Atan2(-rz, rx);    // heading convention: psi points along (cos psi, -sin psi)
            relBearingDeg = RaceMath.WrapPi(brg - b.Psi) * RaceMath.R2D;
        }
    }
}
