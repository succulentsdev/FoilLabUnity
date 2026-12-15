// LensDropletsPass.cs — the single fullscreen custom pass behind LensDropletsController (BeforePostProcess, so bloom catches the glints).
// Skipped entirely while LensDroplets.Active is false (no droplet alive, toggled off, or not the Helm view).
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    [System.Serializable]
    sealed class LensDropletsPass : CustomPass
    {
        static readonly int DropsId = Shader.PropertyToID("_LdDrops"), ResId = Shader.PropertyToID("_LdRes"), GlintId = Shader.PropertyToID("_LdGlint");
        Material _m; RTHandle _copy;

        protected override void Setup(ScriptableRenderContext ctx, CommandBuffer cmd) => _m = FoilLabCustomPasses.Mat("Hidden/FoilLab/LensDroplets");

        protected override void Execute(CustomPassContext ctx)
        {
            if (_m == null || !LensDroplets.Active || ctx.hdCamera.camera != LensDroplets.ViewCamera) return;
            int w = ctx.hdCamera.actualWidth, h = ctx.hdCamera.actualHeight;
            _copy = FoilLabCustomPasses.Fixed(_copy, w, h, GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Bilinear, "droplets.scene");
            _m.SetVectorArray(DropsId, LensDroplets.Drops);
            _m.SetVector(ResId, new Vector4(w, h, 0, 0));
            _m.SetFloat(GlintId, LensDroplets.Glint);
            Blitter.BlitCameraTexture(ctx.cmd, ctx.cameraColorBuffer, _copy);
            Blitter.BlitCameraTexture(ctx.cmd, _copy, ctx.cameraColorBuffer, _m, 0);
        }

        protected override void Cleanup() { CoreUtils.Destroy(_m); _copy?.Release(); }
    }
}
