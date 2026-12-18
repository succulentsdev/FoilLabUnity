namespace SailingSim.UI
{
    /// <summary>Global "hide all UI" switch for clean recording. SiteHud owns it (Hide UI button, H key); every IMGUI overlay returns early while Hidden.</summary>
    public static class UiVisibility
    {
        public static bool Hidden;
    }
}
