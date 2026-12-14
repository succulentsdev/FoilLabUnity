// HdriSkyLibrary.cs — the asset (Resources/FoilLabHdriSky) listing the HDRI sky presets; built by FoilLab > Sky > Build HDRI Library.
using UnityEngine;

namespace FoilLab
{
    [CreateAssetMenu(menuName = "FoilLab/HDRI Sky Library")]
    public sealed class HdriSkyLibrary : ScriptableObject
    {
        public HdriSkyPreset[] presets = new HdriSkyPreset[0];
    }
}
