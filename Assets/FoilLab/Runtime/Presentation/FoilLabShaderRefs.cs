// FoilLabShaderRefs.cs — keeps every FoilLab shader in player builds. Views create materials with Shader.Find("FoilLab/…"),
// and a build strips any shader nothing references; this asset (Resources/FoilLabShaderRefs, filled by FoilLabBuild)
// is that reference.
using UnityEngine;

namespace FoilLab
{
    public sealed class FoilLabShaderRefs : ScriptableObject
    {
        public Shader[] shaders;
    }
}
