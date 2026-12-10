// IShowroom.cs - what the main menu needs from whatever shows the boat behind it: the built-in 3D stage
// (BoatShowroomController) or the live game scene (LiveBoatShowroom in the FoilLab bridge).
namespace SailingSim.UI
{
    public interface IShowroom
    {
        void ShowBoat(BoatProfileSO boat, int direction, bool instant);
        void ApplyConditions(SailingConditions c);
        void ApplyVenue(VenueProfileSO v);
        void SetFraming(float target, float seconds = 0.7f);
        /// <summary>False when the host scene owns the sun (the time-of-day slider is then hidden).</summary>
        bool SupportsTimeOfDay { get; }
    }
}
