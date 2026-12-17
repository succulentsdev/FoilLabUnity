# OfflineCheck: compile checks without the Unity editor

Uses Unity's own Roslyn (`DotNetSdkRoslyn\csc.dll`) and `D3DCompiler_47.dll`. Nothing is written under Assets/; outputs go to `%TEMP%\offlinecheck\`.

## C#
```
powershell -File Tools\OfflineCheck\check-cs.ps1 -Project FoilLab.Runtime
```
`-Project`: FoilLab.Sim | FoilLab.Runtime | FoilLab.Editor | FoilLab.Tests.EditMode | Assembly-CSharp (any root csproj).
Reads the Unity-generated `<Project>.csproj` (Compile, Reference/HintPath, ProjectReference, DefineConstants, LangVersion, AllowUnsafeBlocks, NoWarn),
compiles ProjectReferences first, then the target with `-nostdlib` (the csproj lists netstandard 2.1 refs explicitly). Prints errors and exits 1 on error.
New files Unity has not listed in a csproj yet: `-ExtraFiles <Project>=<path>[,<Project>=<path>...]`, e.g.
```
powershell -File Tools\OfflineCheck\check-cs.ps1 -Project FoilLab.Tests.EditMode -ExtraFiles "FoilLab.Sim=Assets\FoilLab\Runtime\Sim\Waves\WakeSpectralReference.cs,FoilLab.Tests.EditMode=Assets\FoilLab\Tests\EditMode\WakeSpectralReferenceTests.cs"
```
Each file is added to its project wherever that project is built (as the target or as a dependency); a file already listed is not doubled.
Limits: Roslyn analyzers/source generators are not run; warnings are mostly suppressed.

## Running tests and math checks without Unity
```
powershell -File Tools\OfflineCheck\run-tests.ps1 -Tests Assets\FoilLab\Tests\EditMode\WakeSpectralReferenceTests.cs [-Filter Name]
powershell -File Tools\OfflineCheck\check-wakemath.ps1 [-Only fft,mode,footprint,static,kelvin,hobie,bounded,hold,laws] [-Quick]
```
- `run-tests.ps1` compiles pure-C# NUnit test files (FoilLab.Sim only: no UnityEngine, no SetUp or fixtures) with `NUnitLite.cs`
  against Unity's own nunit.framework.dll and runs every `[Test]` / `[TestCase]`. About 15 s for the wake reference tests.
- `check-wakemath.ps1` runs `WakeMathCheck.cs`: the long numeric checks of the spectral wake's CPU reference (1024 grid, Kelvin angle and
  wavelength, the Hobie at 5 / 9 / 16 kt, 120 s stability, frame-rate independence). About 15 minutes in full on a busy machine.
Both build FoilLab.Sim first (with WakeSpectralReference.cs passed as an extra file until Unity regenerates the csproj).

## HLSL
```
powershell -File Tools\OfflineCheck\check-hlsl.ps1 -File <path> [-Entry main] [-Target ps_5_0] [-Defines A=1,B] [-Prelude f] [-O0]
```
- `.compute`: every `#pragma kernel X [DEFS]` is compiled as `cs_5_0` with DEFS defined (e.g. StepWithBudget gets LOCAL_FLUID_BUDGET).
- Other files: one entry (default `main`, `ps_5_0`).
- `#include "x"` is inlined recursively (from the includer's dir, project root, Shaders/Include, Shaders, Resources). Errors report real file/line via `#line`.
- `#include "Packages/..."` is dropped unless `stubs\<basename>` exists. `unity_stubs.hlsl` (default prelude) defines TEXTURE2D/SAMPLER/SAMPLE_TEXTURE2D(_LOD)/real/PI etc.
- `harness_wake.hlsl` includes FoilLabWake.hlsl + FoilLabKelvin.hlsl and calls FL_Kelvin, FL_WakeEvalDir, FL_HullFroth. Add any new wake include/entry call there.
  Dump the inlined source with env `HLSLCHECK_DUMP=<file>`.
- The tool is built on first use from `HlslCheck.cs` into `%TEMP%\offlinecheck\hlsl`.

Limits: this is plain D3D fxc, not Unity's pipeline: no `#pragma multi_compile`, no HDRP macros beyond the stubs, no .shader (ShaderLab) parsing: put the HLSL in an include or harness. A pass proves syntax/type correctness, not look.
