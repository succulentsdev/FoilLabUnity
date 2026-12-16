using UnityEditor;

namespace FoilLab.EditorTools
{
    /// <summary>The sailing look-dev capture under a menu title automation can address (the LookDev entries differ only inside parentheses).</summary>
    public static class WaterLookCapture
    {
        [MenuItem("FoilLab/LookDev/Water look capture")]
        public static void Run() => LookDevSailingCapture.Capture();
    }
}
