# Third-party notices

## Sierra Water

Source: https://patch.gg/rehan/sierra-water (commit f154e61, v1.2.0). Code under the MIT License.

Adapted: the chine spray sheet in `src/chine.js` (release rows on a fixed clock, ballistic sheet, torn-fragment shading).
FoilLab files: `Assets/FoilLab/Runtime/Presentation/ChineSpray.cs`, `ChineSprayView.cs`, `Assets/FoilLab/Shaders/ChineSpray.shader`.
Modifications: rewritten in C# and HLSL for HDRP; launch speeds come from FoilLab's hull sections instead of the
original single-hull plank geometry; texture lookups replaced by procedural noise; the motor-boat prop strip was dropped.

```
MIT License

Copyright (c) 2026 Rehan and Sierra Water contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
