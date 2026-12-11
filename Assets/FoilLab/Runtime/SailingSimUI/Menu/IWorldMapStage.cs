// IWorldMapStage.cs - the venue tab's world chart (foil-lab worldMap.js): a tilted Mercator chart rendered off screen,
// plus the card's small turning terrain model. Views are (cx, cy, w) in the site's Mercator world units (1000 × 1000,
// y down); the menu places its pins with ToPixel, so the chart and the overlay always agree.
using UnityEngine;

namespace SailingSim.UI
{
    public interface IWorldMapStage
    {
        Texture ChartTexture { get; }
        Texture ModelTexture { get; }
        bool Visible { get; set; }
        /// <summary>Chart and model render sizes in screen pixels.</summary>
        void SetViewport(int width, int height);
        void SetModelViewport(int width, int height);
        /// <summary>The chart's view now: centre and width in Mercator units.</summary>
        void SetView(Vector3 view);
        /// <summary>A Mercator point in chart pixels (top-left origin) at the current view, or (-1e4, -1e4) behind the camera.</summary>
        Vector2 ToPixel(Vector2 mercator);
        /// <summary>The card's model: a place's height map, or none. True if that place has one.</summary>
        bool ShowModel(string id);
        /// <summary>Kilometres across a place's model (0: none).</summary>
        float ModelSpanKm(string id);
        /// <summary>The highest ground in a place's model, metres (0: none).</summary>
        float ModelPeakM(string id);
    }
}
