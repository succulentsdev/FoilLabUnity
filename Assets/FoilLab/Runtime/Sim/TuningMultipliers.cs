// TuningMultipliers.cs — the live-tuning layer (PHYSICS_REFACTOR_PLAN.md §6, D3): multipliers and offsets on a class's baseline
// from BoatClasses.Create. The absolute physics lives in the class data; a tuning only nudges it, so the all-defaults tuning
// leaves the sim bit-identical (golden parity) and one tuning survives a class change. ApplyTo rebuilds from the class baseline
// every time, so applying twice never compounds. No UnityEngine here: BoatTuningPreset (the asset) maps its fields onto this.
namespace FoilLab.Sim
{
    public sealed class TuningMultipliers
    {
        // balance
        public double CgOffsetX, CgOffsetY, TotalMass = 1;
        // sail
        public double SailClMax = 1, SailDrag = 1, SailInducedK = 1, MainCeOffsetX, MainCeOffsetY, HeelCrewLever = 1;
        // helm
        public double HelmGain = 1, HelmDamping = 1;
        // foil ride-height controller
        public double RideKp = 1, RideKd = 1, RideKi = 1, RideTargetOffset;
        // hydro
        public double HeaveDamping = 1, WaterplaneStiffness = 1;
        // Realism model
        public double Inertia = 1, AddedMass = 1, AddedSurge = 1, AddedHeave = 1, AddedSway = 1, AddedRoll = 1, AddedPitch = 1, AddedYaw = 1;
        public double Residuary = 1, FormFactor = 1, Surf = 1, PlaneWet = 1;
        public double SailFillWeight = 0.5, SailFillStart = 0.6;   // see RealismParams; defaults are the class's own
        public double SheetSeconds;   // see RealismParams.SheetSeconds
        public double SailFillTau;   // seconds added to the class's sail-fill lag (0 = off)
        public double SailLift = 1, LiftLag = 1, Shear = 1, StallHyst = 1, Flatten = 1, RigLeadOffset;
        public double CrewReaction = 1;
        // small-cat realistic mode (all defaults neutral so existing assets stay bit-identical)
        public bool SmallCatRealisticMode = false;
        public double DryBoatMassOverride = 0, CrewMassOverride = 0;
        public double SmallCatSquatDelta = 0, SmallCatDampingDelta = 0, SmallCatReserveBuoyancyDelta = 0;
        // sea
        public double WaveAmplitude = 1;

        public void ApplyTo(BoatParams boat, WaveModel waves)
        {
            var b = BoatClasses.Create(boat.Id);
            boat.Crew.CgBoatX = b.Crew.CgBoatX + CgOffsetX;
            boat.Crew.CgBoatY = b.Crew.CgBoatY + CgOffsetY;
            // the whole boat scales together (crew, cant arms, inertias), so she keeps the class's radii of gyration
            boat.Mass.Total = b.Mass.Total * TotalMass;
            boat.Mass.Crew = b.Mass.Crew * TotalMass;
            boat.Mass.Ghost = b.Mass.Ghost * TotalMass;
            boat.Mass.GhostMax = b.Mass.GhostMax * TotalMass;
            boat.Mass.Iroll = b.Mass.Iroll * TotalMass;
            boat.Mass.Ipitch = b.Mass.Ipitch * TotalMass;
            if (b.Mass.Iyaw.HasValue) boat.Mass.Iyaw = b.Mass.Iyaw.Value * TotalMass;

            var p = b.Rig.Polar ?? SailPolar.Soft();
            boat.Rig.Polar = new SailPolar { ClMax = p.ClMax * SailClMax, AlphaPeak = p.AlphaPeak, Cd0 = p.Cd0 * SailDrag, KInduced = p.KInduced * SailInducedK, LuffAlpha = p.LuffAlpha };
            if (SailClMax == 1 && SailDrag == 1 && SailInducedK == 1) boat.Rig.Polar = b.Rig.Polar;   // keep the class's own (possibly null) polar
            boat.Rig.MainCE = new V3(b.Rig.MainCE.x + MainCeOffsetX, b.Rig.MainCE.y + MainCeOffsetY, b.Rig.MainCE.z);
            boat.Crew.LeverTramp = b.Crew.LeverTramp * HeelCrewLever;
            boat.Crew.LeverHike = b.Crew.LeverHike * HeelCrewLever;
            boat.Crew.LeverTrapeze = b.Crew.LeverTrapeze * HeelCrewLever;

            var h = boat.Hydro; var bh = b.Hydro;
            h.HelmKpsi = bh.HelmKpsi * HelmGain; h.HelmFF = bh.HelmFF * HelmGain; h.HelmKd = bh.HelmKd * HelmDamping;
            h.BuoyDamp = bh.BuoyDamp * HeaveDamping;
            if (bh.BuoyZeta.HasValue) h.BuoyZeta = bh.BuoyZeta.Value * HeaveDamping;
            boat.Hull.WaterplaneStiffness = b.Hull.WaterplaneStiffness * WaterplaneStiffness;

            if (b.Foil != null && (b.Foil.RideCtl != null || b.Foil.Cant != null))
            {
                boat.Foil = b.Foil.ShallowCopy();   // b is a fresh baseline: its RideCtl / Cant objects are ours to change
                if (b.Foil.RideCtl != null)
                {
                    var r = boat.Foil.RideCtl = b.Foil.RideCtl.Clone();
                    r.Kp *= RideKp; r.Kd *= RideKd; r.Ki *= RideKi; r.Target += RideTargetOffset;
                }
                if (b.Foil.Cant != null) b.Foil.Cant.ArmMass *= TotalMass;
            }

            // Realism: the class's absolute data (b.Realism) times the tuning
            var R = boat.Realism = b.Realism.Clone(); var bR = b.Realism;
            R.InertiaK = bR.InertiaK * Inertia;
            R.AddedMassK = bR.AddedMassK * AddedMass;
            R.AddedSurgeK = bR.AddedSurgeK * AddedSurge; R.AddedHeaveK = bR.AddedHeaveK * AddedHeave; R.AddedSwayK = bR.AddedSwayK * AddedSway;
            R.AddedRollK = bR.AddedRollK * AddedRoll; R.AddedPitchK = bR.AddedPitchK * AddedPitch; R.AddedYawK = bR.AddedYawK * AddedYaw;
            R.HeaveZeta = bR.HeaveZeta * HeaveDamping;
            R.ResidK = bR.ResidK * Residuary;
            R.FormK = (1 + bR.FormK) * FormFactor - 1;
            R.SurfK = bR.SurfK * Surf;
            R.PlaneWetPow = bR.PlaneWetPow * PlaneWet;
            R.SailClK = bR.SailClK * SailLift;
            R.LiftLagChords = bR.LiftLagChords * LiftLag;
            R.SailFillTau = bR.SailFillTau + SailFillTau; R.SheetSeconds = bR.SheetSeconds + SheetSeconds; R.SailFillWeight = SailFillWeight; R.SailFillStart = SailFillStart;
            R.ShearAlpha = bR.ShearAlpha * Shear;
            R.StallHystDeg = bR.StallHystDeg * StallHyst;
            R.FlatK = bR.FlatK * Flatten;
            R.RigLeadX = bR.RigLeadX + RigLeadOffset;
            R.CrewTau = bR.CrewTau * CrewReaction;

            if ((SmallCatRealisticMode || SmallCatBuoyancy.AlwaysRealistic(boat.Id)) && SmallCatBuoyancy.IsSmallCat(boat.Id))
            {
                double? dryOv = DryBoatMassOverride > 0 ? DryBoatMassOverride * TotalMass : (double?)null;
                double? crewOv = CrewMassOverride > 0 ? CrewMassOverride * TotalMass : (double?)null;
                SmallCatBuoyancy.ApplyTo(boat, dryOv, crewOv, SmallCatSquatDelta, SmallCatDampingDelta, SmallCatReserveBuoyancyDelta);
                R.HeaveZeta *= HeaveDamping;
            }
            else if (DryBoatMassOverride > 0 || CrewMassOverride > 0)
            {
                double dry = DryBoatMassOverride > 0 ? DryBoatMassOverride * TotalMass : b.Mass.DryMass * TotalMass;
                double crew = CrewMassOverride > 0 ? CrewMassOverride * TotalMass : b.Mass.Crew * TotalMass;
                boat.Mass.SetMassSplit(dry, crew);
            }

            waves?.SetAmpScale(WaveAmplitude);
        }
    }
}
