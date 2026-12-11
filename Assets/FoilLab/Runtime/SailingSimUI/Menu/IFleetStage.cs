// IFleetStage.cs - the menu's 3D boat carousel (foil-lab boatCarousel.js): every boat at true scale in one row, ordered
// as the menu's boat list, rendered off screen into a texture the menu shows. The menu owns the input (drag, wheel,
// keys, taps) and tells the stage where to look; null keeps the flat card carousel.
using UnityEngine;

namespace SailingSim.UI
{
    /// <summary>One boat of the row: class id, name, subtitle, length overall and beam (m). The row runs in list order.</summary>
    public struct FleetEntry { public string Id, Name, Sub; public float Loa, Beam; }

    public interface IFleetStage
    {
        /// <summary>The rendered row (null until the first frame).</summary>
        Texture Texture { get; }
        /// <summary>Render size in UI pixels; the stage renders each frame while Visible.</summary>
        void SetViewport(int width, int height);
        bool Visible { get; set; }
        /// <summary>Where the camera looks: a boat index, fractional while dragging. Instant snaps there.</summary>
        void LookAt(float index, bool instant);
        /// <summary>The boat under a point of the texture (0..1 uv), or -1.</summary>
        int Pick(Vector2 uv);
        /// <summary>The boat whose index the camera is nearest (the caption's).</summary>
        float Position { get; }
    }
}
