# Curves+ for Pinta 3.1+

**Curves+** is an advanced adjustment add-in for [Pinta 3.1+](https://www.pinta-project.com), inspired by pyrochild's classic Paint.NET [*Curves+*](https://github.com/bsneeze/pdn-curvesplus) plugin and expanded with modern perceptual color spaces, dual-view histograms, and cross-format preset support.

## Installing
1. Open Pinta (3.1.0 or newer).
2. Go to **Add-ins -> Add-in Manager...**
3. Click **Install from file...** and select [`CurvesPlus.1.0.0.mpack`](../../releases/download/Release/CurvesPlus.1.0.0.mpack).
4. Launch from **Adjustments -> Curves+...** (`Ctrl+Alt+M`).

It registers under **Adjustments -> Curves+...** (shortcut: `Ctrl+Alt+M`).

## Features

### 9 Color & Conversion Modes
- **Luminosity** — adjusts tonal brightness without hue shifts.
- **RGB** — independent Red, Green, and Blue curves.
- **HSV** — Hue, Saturation, and Value curves (with full-spectrum hue visualization).
- **HSL** — Hue, Saturation, and Lightness curves.
- **CMYK** — Cyan, Magenta, Yellow, and Key (Black) subtractive ink curves.
- **CIELAB (`L*a*b*`)** — D65 perceptual lightness (`L*`) and opponent chroma axes (`a*`, `b*` with neutral midpoint at `128`).
- **Oklab** — modern perceptually uniform lightness (`L`) and opponent chroma axes (`a`, `b` with neutral midpoint at `128`).
- **Alpha** — straight-alpha transparency curve (safely unpremultiplying/re-premultiplying Cairo surfaces).
- **Advanced Cross-Channel Mapping** — map any of the 21 supported input channels to any output channel using:
  - **Replace** (classic Curves+ direct replacement: `Out = Curve[In]`),
  - **Offset** (`y = 128` neutral additive shift), or
  - **Scale** (`y = 128` neutral 1.0x multiplier for selective grading such as *Hue -> Saturation*).

### Interactive GTK4 Curve Editor
- **Draw Modes**: **Spline** (natural cubic spline), **Linear** (piecewise segments), and **Pencil** (gap-free freehand drawing with **Smooth** binomial filtering and Ramer-Douglas-Peucker simplification when returning to Spline/Linear).
- **Resizable Graph & Axis Color Ramps**: input and output channel gradient bars along the bottom and left edges (including checkerboard alpha and full rainbow hue ramps).
- **Dual Histogram Underlay**: live post-curve **Output** histogram overlaid on a faint **Input** reference shadow, scoped to the active selection (or active layer if none), with **Out + In / Output / Input / Off** view options and robust percentile scaling so background spikes never flatten midtones.
- **Precision Editing**: multi-channel toggles, numeric **X / Y** spinbuttons for the selected control point, live pointer coordinates, and **Reset** / cancel-rollback support.

### Presets & File Compatibility
- **16 Built-in Presets**: includes classic Paint.NET Curves+ presets (*Black & White*, *Darken*, *Desaturate*, *Fade*, *Flip Hue*, *High Contrast*, *Hot*, *Increase Contrast*, *Invert*, *Invert Luminosity*, *Lighten*, *Negative*) plus perceptual/advanced presets (*Lab Color Boost*, *Oklab S-Curve*, *Luminosity to Alpha*, *Selective Red Pop*).
- **User Preset Library**: save and delete custom presets in `~/.config/Pinta/CurvesPlus/Presets`.
- **File Import & Export**:
  - **Paint.NET Curves+ `.xml`** — native round-trip read/write compatible with classic Curves+ tutorial XML files.
  - **Photoshop `.acv`** — binary v1 & v4 curve import (including Master + RGB composition).
  - **GIMP Curves** — both legacy `# GIMP Curves File` and modern GIMP 2.8/2.10+ `(GimpCurvesConfig ...)` files.

## Building from Source

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- `Mono.Addins.UtilTool` (`dotnet tool install --global Mono.Addins.UtilTool`)
- `unzip`
- [Pinta](https://github.com/PintaProject/Pinta) submodule in repository during build.

### Build, Test & Package
```bash
git clone --recurse-submodules https://github.com/Developer-Incoming/Pinta-CurvesPlus.git
cd Curves+
./build.sh
```

`./build.sh` compiles `CurvesPlus.sln` in `Release` configuration, runs the xUnit test suite (`CurvesPlus.Tests`), and packs `CurvesPlus.1.0.0.mpack` in the repository root.
