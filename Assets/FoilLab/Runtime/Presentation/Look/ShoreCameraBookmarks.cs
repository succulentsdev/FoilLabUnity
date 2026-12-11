// ShoreCameraBookmarks.cs — fixed camera views toward the shore, for comparing the VisualPresets looks (F7) from the same
// spots: F10 steps through the current venue's views, Shift+F10 back, Ctrl+F10 returns the camera to the game rig.
// San Diego Bay ("sandiego") and Coeur d'Alene ("cda") have four views each, on the water at eye level (3 m), a low drone
// (8–25 m) and a high drone (120 m), each aimed at a lat / lon on the shore. Positions go through the venue's GeoFrame
// (GeoFrame.ToWeb, world scale 0.7) and SimToUnity, so they land where the map draws those places. A view never sits
// below the ground: the camera is lifted to 2 m over the terrain DEM where it has one, and the aim point sits its height
// over the ground or the water.
// While a view is on, this component places Camera.main every LateUpdate after CameraRig (50) and before EnvironmentView
// (100), which reads the camera; CameraRig keeps running underneath, so turning the view off hands straight back to it.
// Installed by VisualPresets.
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(60)]
    public sealed class ShoreCameraBookmarks : MonoBehaviour
    {
        public struct View
        {
            public string Name;
            public double Lat, Lon; public float Height;              // the camera, metres above the water
            public double AimLat, AimLon; public float AimHeight;     // the aim point, metres above the ground or water there
            public float Fov;
            public View(string name, double lat, double lon, float h, double aimLat, double aimLon, float aimH, float fov = 50f)
            { Name = name; Lat = lat; Lon = lon; Height = h; AimLat = aimLat; AimLon = aimLon; AimHeight = aimH; Fov = fov; }
        }

        static readonly View[] SanDiego =
        {
            new View("Downtown skyline from the bay, eye level", 32.7060, -117.1780, 3f, 32.7157, -117.1611, 40f),
            new View("Coronado Bridge from the ferry lane, low drone", 32.6990, -117.1660, 25f, 32.6897, -117.1527, 30f),
            new View("Shelter Island and Point Loma, high drone", 32.7195, -117.2000, 120f, 32.7080, -117.2350, 20f, 55f),
            new View("Point Loma cliffs from the channel, low", 32.6800, -117.2320, 8f, 32.6721, -117.2412, 30f),
        };

        static readonly View[] CoeurDAlene =
        {
            new View("The resort and City Beach, eye level", 47.6660, -116.7900, 3f, 47.6740, -116.7830, 20f),
            new View("Tubbs Hill, low drone", 47.6620, -116.7950, 25f, 47.6690, -116.7760, 40f),
            new View("City shoreline, high drone", 47.6550, -116.8050, 120f, 47.6745, -116.7950, 0f, 55f),
            new View("River mouth and the west shore, low", 47.6680, -116.8040, 8f, 47.6765, -116.8050, 10f),
        };

        public static View[] ViewsFor(string lake) => lake == "sandiego" ? SanDiego : lake == "cda" ? CoeurDAlene : null;

        /// <summary>The view in force for the current venue, or -1 for the game camera.</summary>
        public int Current { get; private set; } = -1;

        string _lake;
        Camera _cam; float _fov0; bool _fovSaved;
        TerrainView _terrain;
        string _toast; float _toastUntil; GUIStyle _guiStyle;

        static string Lake => string.IsNullOrEmpty(FoilLabLaunch.Lake) ? "cda" : FoilLabLaunch.Lake;

        void LateUpdate()
        {
            if (_lake != Lake) { _lake = Lake; if (Current >= 0) Release(); }   // a new venue: back to the game camera
            Keys();
            if (Current < 0) return;
            var views = ViewsFor(_lake);
            var gf = GeoFrame.For(_lake);
            if (views == null || gf == null || Current >= views.Length) { Release(); return; }
            if (_cam == null || !_cam.isActiveAndEnabled) { _cam = Camera.main; _fovSaved = false; }
            if (_cam == null) return;
            if (!_fovSaved) { _fov0 = _cam.fieldOfView; _fovSaved = true; }

            var v = views[Current];
            var f = gf.Value;
            Vector2 p = f.ToWeb(v.Lat, v.Lon), a = f.ToWeb(v.AimLat, v.AimLon);
            float y = Mathf.Max(v.Height, Ground(p) + 2f);
            float ay = Mathf.Max(Ground(a), 0f) + v.AimHeight;
            Vector3 pos = SimToUnity.Point(p.x, y, p.y), aim = SimToUnity.Point(a.x, ay, a.y);
            Vector3 d = aim - pos;
            if (d.sqrMagnitude < 1f) d = Vector3.forward;
            _cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(d, Vector3.up));
            _cam.fieldOfView = v.Fov;
        }

        // the terrain DEM's height at a web-frame point (0 where the map has no DEM)
        float Ground(Vector2 web)
        {
            if (_terrain == null && (Time.frameCount & 31) == 0) _terrain = FindFirstObjectByType<TerrainView>();
            var q = _terrain != null ? _terrain.Queries : null;
            return q != null ? (float)q.HeightAt(web.x, web.y) : 0f;
        }

        void Keys()
        {
#if FOILLAB_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !kb.f10Key.wasPressedThisFrame) return;
            var views = ViewsFor(_lake);
            if (kb.ctrlKey.isPressed || views == null)
            {
                Release();
                Toast(views == null ? "Shore views: only San Diego and Coeur d'Alene have them" : "Shore view off: game camera");
                return;
            }
            int n = views.Length;
            Current = kb.shiftKey.isPressed ? (Current <= 0 ? n - 1 : Current - 1) : (Current + 1) % n;
            Toast($"Shore view {Current + 1}/{n}: {views[Current].Name} (Ctrl+F10: game camera)");
#endif
        }

        void Release()
        {
            Current = -1;
            if (_cam != null && _fovSaved) _cam.fieldOfView = _fov0;
            _fovSaved = false;
        }

        void Toast(string s) { _toast = s; _toastUntil = Time.unscaledTime + 3f; Debug.Log("[FoilLab] " + s); }

        void OnGUI()
        {
            if (string.IsNullOrEmpty(_toast) || Time.unscaledTime > _toastUntil) return;
            if (_guiStyle == null) _guiStyle = new GUIStyle(GUI.skin.box) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            GUI.Box(new Rect(Screen.width * 0.5f - 280f, 80f, 560f, 30f), _toast, _guiStyle);
        }
    }
}
