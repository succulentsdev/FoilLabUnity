// DeckWalkModel.cs — first-person walking on a boat's deck, entirely in the boat's own frame. The boat's motion (heel, pitch,
// heave, 30 kt of boat speed) never enters this model: the walker's position is boat-local, so the deck can't slide out from
// under them and nothing jitters with physics rate. Snappy (Minecraft-like) ground control, a short jump, crouch, sprint,
// rails at the deck edges, step-ups onto coachroofs and cockpit seats, and a drop into cockpits and pods.
// Zero allocation per step. Sim frame: +x bow, +y up, +z starboard; Yaw 0 looks at the bow, positive toward starboard.
using System;

namespace FoilLab.Sim
{
    public struct DeckWalkInput
    {
        public double Forward, Strafe;      // −1..1 each (W/S, D/A); strafe + is to the walker's right
        public bool Sprint, Crouch, Jump;
        public double LookYaw, LookPitch;   // degrees to turn this step (mouse); pitch + looks up
    }

    public sealed class DeckWalkModel
    {
        public DeckLayout Layout;
        public double X, Y, Z, Vx, Vy, Vz;
        public double Yaw, Pitch;           // degrees
        public bool Grounded = true, Crouched;
        public double CrouchT;              // 0 standing .. 1 crouched (eased)
        public double ViewY;                // Y eased over step-ups and snaps, so the eye glides up a step
        public int Respawns;

        public double WalkSpeed = 4.3, SprintSpeed = 6.5, CrouchSpeed = 1.8;  // m/s
        public double GroundAccel = 55, AirAccel = 10;                         // m/s² toward the wished velocity
        public double Gravity = 20, JumpHeight = 0.65;
        public double EyeStand = 1.62, EyeCrouch = 1.05, Radius = 0.25;
        public double SnapDown = 0.3, MantleUp = 0.6, StepEase = 0.09, MaxSubstep = 1.0 / 120;   // MantleUp: a ledge you haul yourself onto mid-jump

        public DeckWalkModel(DeckLayout layout) { Layout = layout; Reset(layout.SpawnX, layout.SpawnZ, 0); }

        public double EyeHeight => EyeStand + (EyeCrouch - EyeStand) * CrouchT;
        public double EyeY => ViewY + EyeHeight;

        public void Reset(double x, double z, double yaw)
        {
            X = x; Z = z; Vx = Vy = Vz = 0; Yaw = yaw; Pitch = 0; Grounded = true;
            Y = Layout.FloorUnder(x, z, Radius, out double f) ? f : 0; ViewY = Y;
        }

        /// <summary>Unit look direction, boat frame.</summary>
        public void Look(out double dx, out double dy, out double dz)
        {
            double y = Yaw * Math.PI / 180, p = Pitch * Math.PI / 180, c = Math.Cos(p);
            dx = Math.Cos(y) * c; dy = Math.Sin(p); dz = Math.Sin(y) * c;
        }

        public void Step(in DeckWalkInput i, double dt)
        {
            if (!(dt > 0)) return;
            Yaw = Wrap(Yaw + i.LookYaw);
            Pitch = Math.Max(-85, Math.Min(85, Pitch + i.LookPitch));
            Crouched = i.Crouch;
            CrouchT = Approach(CrouchT, Crouched ? 1 : 0, dt / 0.12);
            bool jump = i.Jump;
            int n = Math.Max(1, (int)Math.Ceiling(dt / MaxSubstep));
            double h = dt / n;
            for (int k = 0; k < n; k++) { SubStep(i, h, jump); jump = false; }
            ViewY = Grounded ? Approach(ViewY, Y, Math.Max(Math.Abs(ViewY - Y), 0.02) * dt / StepEase) : Y;
        }

        void SubStep(in DeckWalkInput i, double dt, bool jump)
        {
            // wished velocity in the deck plane
            double f = Clamp(i.Forward, -1, 1), s = Clamp(i.Strafe, -1, 1), m = Math.Sqrt(f * f + s * s);
            if (m > 1) { f /= m; s /= m; }
            double yr = Yaw * Math.PI / 180, cy = Math.Cos(yr), sy = Math.Sin(yr);
            double speed = Crouched ? CrouchSpeed : i.Sprint && f > 0 ? SprintSpeed : WalkSpeed;
            double wx = (f * cy - s * sy) * speed, wz = (f * sy + s * cy) * speed;
            double a = (Grounded ? GroundAccel : AirAccel) * dt;
            double ex = wx - Vx, ez = wz - Vz, e = Math.Sqrt(ex * ex + ez * ez);
            if (e > a) { ex *= a / e; ez *= a / e; }
            Vx += ex; Vz += ez;

            if (jump && Grounded && !Crouched) { Vy = Math.Sqrt(2 * Gravity * JumpHeight); Grounded = false; }

            // horizontal: one axis at a time, so a rail or a coachroof side slides you along it
            double nx = X + Vx * dt;
            if (CanStand(nx, Z)) X = nx; else Vx = 0;
            double nz = Z + Vz * dt;
            if (CanStand(X, nz)) Z = nz; else Vz = 0;

            if (!Layout.FloorUnder(X, Z, Radius, out double floor)) { Respawn(); return; }
            if (Grounded)
            {
                if (floor >= Y) Y = floor;                        // step up
                else if (Y - floor <= SnapDown) Y = floor;        // follow the deck down a slope or small step
                else { Grounded = false; Vy = 0; }                // walked off into a cockpit or pod
            }
            if (!Grounded)
            {
                Vy -= Gravity * dt; Y += Vy * dt;
                if (Y <= floor) { Y = floor; Vy = 0; Grounded = true; }
            }
        }

        /// <summary>Can the walker's centre be at (x, z) from where they are now: on the deck, inside the rails, and either no higher
        /// than a step above their feet on the ground, or a mantle above them mid-jump (climbing out of a pod).</summary>
        public bool CanStand(double x, double z)
        {
            if (!Layout.Inside(x, z)) return false;
            if (!Layout.FloorUnder(x, z, Radius, out double f)) return false;
            return f <= Y + (Grounded ? Layout.StepUp : MantleUp);
        }

        void Respawn()
        {
            Respawns++;
            Reset(Layout.SpawnX, Layout.SpawnZ, Yaw);
        }

        static double Approach(double v, double t, double d) => v < t ? Math.Min(t, v + d) : Math.Max(t, v - d);
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
        static double Wrap(double d) { d %= 360; return d > 180 ? d - 360 : d <= -180 ? d + 360 : d; }
    }
}
