// AiSkill.cs — the three AI tiers. Strictly human-like parameters (no speed boosts, no rail-following, same physics and same
// trim table / sheet rate as the player's Full-assist trimmers): how well the sheets are trimmed, how precisely the tack and
// gybe are timed, how close to the gun the line is hit, and how long a gust takes to be noticed.
namespace FoilLab.Sim
{
    public enum AiSkill { Club = 0, Pro = 1, GrandPrix = 2 }

    public sealed class AiSkillProfile
    {
        public string Name;
        public double TrimErrorPct;        // slow wander of both sheets around the ideal (percent of travel)
        public double TrimLagSec;          // the sail trimmer works from the wind angle this many seconds ago
        public double AngleErrorDeg;       // steady offset from the best upwind / downwind angle (lazy helming)
        public double LaylineStandoffM;    // extra distance sailed past a layline before the tack / gybe (overstand)
        public double ManeuverJitterSec;   // random delay (+/-) added to when a planned tack / gybe actually starts
        public double MinTackGapSec;       // no routine tack sooner than this after the last one
        public double StartMarginSec;      // aims to cross the line this long after the gun
        public double StartJitterSec;      // 1-sigma of that aim
        public double GustReactionSec;     // delay before a puff is noticed (eased / bear away reaction)
        public double TurnRateScale;       // fraction of the boat's agile turn rate used in tacks and gybes
        public double AdaptStepDeg;        // step of the online VMG-angle hill climb (0 = never adapts)
        public double TackAvoidProb;       // chance a port-tack boat tacks (rather than ducks) to keep clear
        public double SeparationScale;     // multiplier on the keep-clear distance (anxious sailors give more room)

        public static readonly AiSkillProfile Club = new AiSkillProfile
        {
            Name = "Club", TrimErrorPct = 7, TrimLagSec = 1.6, AngleErrorDeg = 3.5, LaylineStandoffM = 38, ManeuverJitterSec = 2.0, MinTackGapSec = 22,
            StartMarginSec = 5.5, StartJitterSec = 3.0, GustReactionSec = 3.2, TurnRateScale = 0.7, AdaptStepDeg = 0, TackAvoidProb = 0.1, SeparationScale = 1.4,
        };
        public static readonly AiSkillProfile Pro = new AiSkillProfile
        {
            Name = "Pro", TrimErrorPct = 3.5, TrimLagSec = 0.7, AngleErrorDeg = 1.6, LaylineStandoffM = 14, ManeuverJitterSec = 0.9, MinTackGapSec = 15,
            StartMarginSec = 2.2, StartJitterSec = 1.2, GustReactionSec = 1.3, TurnRateScale = 0.9, AdaptStepDeg = 1.5, TackAvoidProb = 0.4, SeparationScale = 1.1,
        };
        public static readonly AiSkillProfile GrandPrix = new AiSkillProfile
        {
            Name = "Grand Prix", TrimErrorPct = 1.2, TrimLagSec = 0.25, AngleErrorDeg = 0.5, LaylineStandoffM = 4, ManeuverJitterSec = 0.25, MinTackGapSec = 10,
            StartMarginSec = 0.8, StartJitterSec = 0.4, GustReactionSec = 0.4, TurnRateScale = 1.0, AdaptStepDeg = 2.0, TackAvoidProb = 0.7, SeparationScale = 0.9,
        };

        public static AiSkillProfile For(AiSkill s) => s == AiSkill.Club ? Club : s == AiSkill.Pro ? Pro : GrandPrix;
    }

    /// <summary>Starting-point angles per class (measured with the sim's own Full-assist trim, 13 kt); the AI refines them online.</summary>
    public static class AiPolar
    {
        public static void Prior(string id, double twsKt, out double up, out double dn)
        {
            double upLight, upPower, dnLight, dnPower, powerKt;
            switch (id)
            {
                case "ilca": upLight = 50; upPower = 50; dnLight = 152; dnPower = 152; powerKt = 99; break;
                case "nacra17": upLight = 44; upPower = 44; dnLight = 166; dnPower = 138; powerKt = 17; break;
                case "49er": upLight = 46; upPower = 44; dnLight = 168; dnPower = 126; powerKt = 11; break;
                case "skiff18": upLight = 45; upPower = 46; dnLight = 168; dnPower = 126; powerKt = 11; break;
                case "imoca": upLight = 52; upPower = 55; dnLight = 166; dnPower = 134; powerKt = 16; break;
                case "ac75": upLight = 40; upPower = 42; dnLight = 140; dnPower = 120; powerKt = 16; break;
                case "ac50": upLight = 40; upPower = 50; dnLight = 136; dnPower = 128; powerKt = 10; break;
                case "ac72": upLight = 40; upPower = 50; dnLight = 140; dnPower = 126; powerKt = 10; break;
                case "ac40": upLight = 42; upPower = 44; dnLight = 138; dnPower = 118; powerKt = 12; break;
                case "f50": upLight = 42; upPower = 46; dnLight = 168; dnPower = 126; powerKt = 12; break;
                case "jclass": upLight = 42; upPower = 42; dnLight = 165; dnPower = 165; powerKt = 99; break;
                case "gitana17": upLight = 45; upPower = 44; dnLight = 140; dnPower = 118; powerKt = 10; break;
                case "moth": upLight = 44; upPower = 42; dnLight = 150; dnPower = 135; powerKt = 8; break;   // foils from ~8 kt of wind: high, fast angles downwind
                case "persico69f": upLight = 46; upPower = 46; dnLight = 168; dnPower = 118; powerKt = 12; break;
                default: upLight = 45; upPower = 45; dnLight = 166; dnPower = 166; powerKt = 99; break;   // hobie, hobie16, corsairF27
            }
            double k = RaceMath.Clamp((twsKt - (powerKt - 2)) / 4, 0, 1);
            up = RaceMath.Lerp(upLight, upPower, k); dn = RaceMath.Lerp(dnLight, dnPower, k);
        }
    }
}
