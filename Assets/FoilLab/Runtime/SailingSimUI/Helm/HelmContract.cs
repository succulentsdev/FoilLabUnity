// HelmContract.cs - the data and the seam between the Helm UI (SailingSim.UI, knows nothing of the sim) and the game
// (SailingSim.UI.Bridge implements IHelmBackend). Screens get everything through IHelmBackend; no screen talks to FoilLab.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SailingSim.UI.Helm
{
    public enum BoatGroup { Flagship = 0, BeachCats = 1, Multihulls = 2, FoilingCup = 3, SkiffsMonohulls = 4, Offshore = 5 }
    public enum TimeOfDayPick { Sunrise = 0, Midday = 1, Sunset = 2 }
    public enum SeaStatePick { CalmGlass = 0, Breeze15 = 1, Strong25 = 2, Custom = 3 }
    public enum HelmCameraShot { Home, BoatHero, Venue, Off }

    /// <summary>One boat in the selector. Stats are 0..1, derived by the bridge from the sim's class parameters, fleet-relative.</summary>
    public sealed class HelmBoat
    {
        public string Id, Name, ClassTag, Handling, Blurb;
        public BoatGroup Group; public bool Featured;      // Featured: pinned at the top (Hobie 16, F-27 MAHANA, AC75 / F50)
        public float TopSpeedKt, LengthM; public int Crew; public bool Foils;
        public float Difficulty01;                           // 0 easy .. 1 expert (badge)
        public float Speed01, Stability01, Lift01, Response01;
        public string[] Liveries = Array.Empty<string>();   // names; empty = no livery toggle
        public Color[] LiveryColors = Array.Empty<Color>();
    }

    public sealed class HelmVenue
    {
        public string Id, Name, Location, WaterType;          // WaterType: "Harbour", "Alpine lake", "Open bay", "Open ocean"...
        public string ChartFile;                              // StreamingAssets/menu file for the thumbnail (e.g. chart-v-sandiego.png), may be null
        public bool Available, Featured;
        public float DefaultWindKt, DefaultWaveM;
        public string[] Spawns = Array.Empty<string>();       // starting routes / spawn points shown as pills; index 0 = default
    }

    /// <summary>Everything a launch needs. Kept by the backend so it survives screen switches.</summary>
    public struct HelmLaunch
    {
        public int Boat, Venue, Spawn, Livery;
        public TimeOfDayPick Time; public SeaStatePick Sea; public float CustomWindKt;
    }

    public interface IHelmBackend
    {
        IReadOnlyList<HelmBoat> Boats { get; }
        IReadOnlyList<HelmVenue> Venues { get; }
        HelmLaunch Pick { get; set; }                         // setting it persists the picks (PlayerPrefs, same keys as the old menu)

        /// <summary>Show this boat on the water behind the menu (live swap, debounced by the backend).</summary>
        void PreviewBoat(int index);
        void PreviewLivery(int index);
        /// <summary>Apply time of day / wind / sea to the live scene behind the menu, where cheap.</summary>
        void PreviewConditions(HelmLaunch pick);
        void SetCameraShot(HelmCameraShot shot);
        void Launch(HelmLaunch pick);
        void Quit();

        // settings
        IReadOnlyList<string> GraphicsTiers { get; }
        int GraphicsTier { get; set; }
        float MasterVolume { get; set; }
        bool InvertSteer { get; set; }
    }

    /// <summary>A full-screen menu page. Built once into root (stretched to the canvas); shown/hidden by HelmMenu.</summary>
    public interface IHelmScreen
    {
        string Title { get; }
        void Build(RectTransform root, IHelmBackend backend, HelmTheme theme, IHelmNavigator nav);
        void OnShow();
        void OnHide();
    }

    public enum HelmPage { Home = 0, Boats = 1, Venues = 2, Conditions = 3, Settings = 4 }

    /// <summary>Optional: a screen serving more than one page (the venue screen serves Venues and Conditions) is told which,
    /// right before OnShow.</summary>
    public interface IHelmPageAware { void OnPage(HelmPage page); }

    public interface IHelmNavigator
    {
        void Go(HelmPage page);
        void Back();
        void Launch();                                        // fade out, then backend.Launch(backend.Pick)
    }
}
