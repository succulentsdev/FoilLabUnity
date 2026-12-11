// IFleetStage.cs - the menu's 3D boat carousel (foil-lab boatCarousel.js): every boat at true scale in one row, ordered
// as the menu's boat list, rendered off screen into a texture the menu shows. The menu owns the input (drag, wheel,
// keys, taps) and tells the stage where to look; null keeps the flat card carousel.
using UnityEngine;

namespace SailingSim.UI
{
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
        /// <summary>Texture pixels per boat at the current framing, for converting a drag into an index change.</summary>
        float PixelsPerBoat { get; }
    }
}
