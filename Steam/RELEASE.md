# Foil Lab — Steam release checklist

## Build
- In Unity: **FoilLab ▸ Release ▸ Build Windows (x64)** (or `-executeMethod FoilLab.FoilLabBuild.BuildWindowsCI`, add `-steam` for the Steamworks build). Output: `Builds/Windows/`.
- Release settings (company, product "Foil Lab", version, icon, borderless fullscreen, single instance) are applied by `FoilLabBuild.ApplyReleaseSettings`. Bump `FoilLabBuild.Version` per release.
- Scripting backend is Mono (the IL2CPP Windows module is not installed). Install it from Unity Hub if you want IL2CPP.

## Steamworks (needs your partner account — not done)
1. Create the app; note the **App ID** and the Windows **Depot ID**.
2. Put them in `Steam/app_build.vdf`, `Steam/depot_build_win64.vdf`, and `FoilLabSteam.AppId` (`Assets/FoilLab/Runtime/Steam/FoilLabSteam.cs`; it is 480, Valve's test app, until then).
3. Install Steamworks.NET (Package Manager ▸ Add from git URL: `https://github.com/rlabrecque/Steamworks.NET.git?path=/com.rlabrecque.steamworks.net`), then build with **Build Windows (x64, Steam)**.
4. Create achievements with these API names: `FIRST_FLIGHT`, `FOIL_20KT`, `SPEED_35KT`, `FIRST_CAPSIZE`, `NEW_WATERS`. Upload `Steam/rich_presence_english.vdf` under Rich Presence localization.
5. Upload: `steamcmd +login <builder> +run_app_build <abs path>\Steam\app_build.vdf +quit`.
6. Launch options: `FoilLab.exe`, OS Windows 64-bit.

## Store page (yours to make)
- Capsule art (header 920×430, small 462×174, main 1232×706, vertical 748×896, library hero 3840×1240, logo), 5+ screenshots (1920×1080), a trailer, short and long descriptions, tags (Simulation, Sailing, Physics, Relaxing).
- Content description: no mature content. Controller support: **Partial** (gamepad steers and opens the menu; menus are mouse/keyboard-first).
- System requirements: measure on a low-end GPU with Graphics = Lite.

## Known gaps before 1.0
- Fantasy Voyages is shown as "Coming soon" (the fantasy maps are not wired into the scene yet).
- No Mac/Linux build. Unity Personal shows the "Made with Unity" splash.
- Audio is synthesised at runtime (ProceduralAudio). Real recorded loops can be assigned on a BoatAudio component in the scene.
