using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Pinta.Core;
using Pinta.Effects.CurvesPlus.Core;
using Pinta.Effects.CurvesPlus.Presets;
using Xunit;

namespace Pinta.Effects.CurvesPlus.Tests;

public sealed class CurvesPlusPixelOpTests
{
	[Fact]
	public void Identity_Curves_Across_All_Modes_Preserve_Pixels_Exactly ()
	{
		ColorBgra[] source =
		[
			ColorSpaceConverter.Premultiply (255, 0, 0, 255),
			ColorSpaceConverter.Premultiply (30, 145, 220, 255),
			ColorSpaceConverter.Premultiply (128, 128, 128, 180),
			ColorSpaceConverter.Premultiply (0, 0, 0, 0),
		];
		ColorBgra[] dest = new ColorBgra[source.Length];

		foreach (ChannelMode mode in ChannelMetadata.AllModes) {
			foreach (AdvancedBlendMode blend in Enum.GetValues<AdvancedBlendMode> ()) {
				if (mode != ChannelMode.Advanced && blend != AdvancedBlendMode.Replace)
					continue;

				SortedList<int, int>[] defaults = CurveEvaluator.CreateDefaultCurves (mode, blend);
				CurvesPlusPixelOp op = new (mode, defaults, CurveDrawMode.Spline, Channel.L, Channel.L, blend);
				Assert.True (op.IsAllIdentity, $"Expected identity for {mode}/{blend}");

				op.Apply (dest, source);
				Assert.Equal (source, dest);
			}
		}
	}

	[Fact]
	public void Alpha_Curve_Preserves_Cairo_Premultiplied_Invariant ()
	{
		SortedList<int, int>[] fade = [new () { { 0, 0 }, { 255, 128 } }];
		CurvesPlusPixelOp op = new (ChannelMode.A, fade, CurveDrawMode.Linear);

		ColorBgra input = ColorSpaceConverter.Premultiply (240, 120, 60, 255);
		ColorBgra output = op.Apply (input);

		Assert.Equal (128, output.A);
		Assert.True (output.R <= output.A);
		Assert.True (output.G <= output.A);
		Assert.True (output.B <= output.A);

		ColorSpaceConverter.Unpremultiply (output, out byte r, out byte g, out byte b, out _);
		Assert.InRange (Math.Abs (r - 240), 0, 2);
		Assert.InRange (Math.Abs (g - 120), 0, 2);
		Assert.InRange (Math.Abs (b - 60), 0, 2);
	}

	[Fact]
	public void Lab_Color_Boost_Increases_Chroma_While_Keeping_Neutral_Gray_Neutral ()
	{
		SortedList<int, int>[] boost =
		[
			CurveEvaluator.CreateDefaultCurve (),
			new () { { 0, 0 }, { 32, 0 }, { 128, 128 }, { 224, 255 }, { 255, 255 } },
			new () { { 0, 0 }, { 32, 0 }, { 128, 128 }, { 224, 255 }, { 255, 255 } },
		];
		CurvesPlusPixelOp op = new (ChannelMode.Lab, boost, CurveDrawMode.Spline);

		ColorBgra gray = ColorSpaceConverter.Premultiply (128, 128, 128, 255);
		ColorBgra grayOut = op.Apply (gray);
		Assert.Equal (grayOut.R, grayOut.G);
		Assert.Equal (grayOut.G, grayOut.B);

		ColorBgra mutedRed = ColorSpaceConverter.Premultiply (170, 110, 110, 255);
		ColorBgra vividRed = op.Apply (mutedRed);
		Assert.True (vividRed.R - vividRed.G > mutedRed.R - mutedRed.G);
	}

	[Fact]
	public void Advanced_Replace_Offset_And_Scale_Work_As_Specified ()
	{
		// Replace Luminosity -> Alpha
		SortedList<int, int>[] lToA = [new () { { 0, 0 }, { 255, 255 } }];
		CurvesPlusPixelOp replaceOp = new (ChannelMode.Advanced, lToA, CurveDrawMode.Linear, Channel.L, Channel.A, AdvancedBlendMode.Replace);
		ColorBgra dark = ColorSpaceConverter.Premultiply (20, 20, 20, 255);
		ColorBgra darkOut = replaceOp.Apply (dark);
		Assert.Equal (20, darkOut.A);

		// Offset Hue -> Saturation (+64 at y=192)
		SortedList<int, int>[] offsetSat = [new () { { 0, 192 }, { 255, 192 } }];
		CurvesPlusPixelOp offsetOp = new (ChannelMode.Advanced, offsetSat, CurveDrawMode.Linear, Channel.H, Channel.S, AdvancedBlendMode.Offset);
		ColorBgra pastelRed = ColorSpaceConverter.Premultiply (200, 140, 140, 255);
		ColorBgra boosted = offsetOp.Apply (pastelRed);
		ColorSpaceConverter.RgbToHsv (pastelRed.R, pastelRed.G, pastelRed.B, out _, out byte sBefore, out _);
		ColorSpaceConverter.RgbToHsv (boosted.R, boosted.G, boosted.B, out _, out byte sAfter, out _);
		Assert.InRange (sAfter - sBefore, 60, 68);

		// Scale Hue -> Saturation (0.5x at y=64)
		SortedList<int, int>[] scaleSat = [new () { { 0, 64 }, { 255, 64 } }];
		CurvesPlusPixelOp scaleOp = new (ChannelMode.Advanced, scaleSat, CurveDrawMode.Linear, Channel.H, Channel.S, AdvancedBlendMode.Scale);
		ColorBgra muted = scaleOp.Apply (pastelRed);
		ColorSpaceConverter.RgbToHsv (muted.R, muted.G, muted.B, out _, out byte sScaled, out _);
		Assert.InRange (Math.Abs (sScaled - sBefore / 2), 0, 3);
	}

	[Fact]
	public void Histogram_Capture_And_Transform_Conserve_Total_Pixel_Count ()
	{
		ColorBgra[] pixels =
		[
			ColorSpaceConverter.Premultiply (20, 40, 60, 255),
			ColorSpaceConverter.Premultiply (100, 140, 180, 255),
			ColorSpaceConverter.Premultiply (220, 200, 160, 255),
			ColorSpaceConverter.Premultiply (10, 250, 100, 255),
		];
		HistogramSnapshot snapshot = HistogramSnapshot.CaptureFromSpan (pixels, 2, new RectangleI (0, 0, 2, 2));
		long[][] inputHist = snapshot.ComputeInputHistogram (ChannelMode.Rgb);

		Assert.Equal (4, inputHist[0].Sum ());
		Assert.Equal (4, inputHist[1].Sum ());
		Assert.Equal (4, inputHist[2].Sum ());

		SortedList<int, int>[] invert =
		[
			new () { { 0, 255 }, { 255, 0 } },
			new () { { 0, 255 }, { 255, 0 } },
			new () { { 0, 255 }, { 255, 0 } },
		];
		CurvesPlusPixelOp op = new (ChannelMode.Rgb, invert, CurveDrawMode.Linear);
		long[][] outputHist = op.TransformHistogram (inputHist, snapshot.SamplePixels);

		Assert.Equal (4, outputHist[0].Sum ());
		Assert.Equal (1, outputHist[0][235]); // 255 - 20
		Assert.Equal (1, outputHist[0][35]);  // 255 - 220
	}

	[Fact]
	public void All_BuiltIn_Presets_Render_Without_Error_And_Maintain_Premultiplied_Invariants ()
	{
		PresetManager manager = new (Path.Combine (Path.GetTempPath (), "curvesplus-test-" + Guid.NewGuid ().ToString ("N")));
		IReadOnlyList<CurvesPlusPreset> builtIns = manager.LoadBuiltInPresets ();

		ColorBgra[] source =
		[
			ColorSpaceConverter.Premultiply (20, 40, 60, 255),
			ColorSpaceConverter.Premultiply (220, 90, 40, 255),
			ColorSpaceConverter.Premultiply (128, 128, 128, 128),
			ColorSpaceConverter.Premultiply (0, 0, 0, 0),
		];
		ColorBgra[] dest = new ColorBgra[source.Length];

		CurvesPlusData data = new ();
		foreach (CurvesPlusPreset preset in builtIns) {
			data.ApplyPreset (preset);
			CurvesPlusData cloned = data.Clone ();
			CurvesPlusPixelOp op = cloned.BuildPixelOp ();

			op.Apply (dest, source);
			foreach (ColorBgra px in dest) {
				Assert.True (px.R <= px.A, $"Preset {preset.Name} broke premult R<=A");
				Assert.True (px.G <= px.A, $"Preset {preset.Name} broke premult G<=A");
				Assert.True (px.B <= px.A, $"Preset {preset.Name} broke premult B<=A");
			}
		}
	}

	[Fact]
	public void CurvesPlusData_RestoreFrom_Reverts_Mutated_State_To_Snapshot ()
	{
		CurvesPlusData original = new () {
			Mode = ChannelMode.Rgb,
			DrawMode = CurveDrawMode.Linear,
		};
		original.ControlPoints[0][128] = 190;

		CurvesPlusData snapshot = original.Clone ();

		original.Mode = ChannelMode.Oklab;
		original.AdvancedBlend = AdvancedBlendMode.Scale;
		original.DrawMode = CurveDrawMode.Pencil;
		original.ControlPoints[0][128] = 42;

		original.RestoreFrom (snapshot);

		Assert.Equal (ChannelMode.Rgb, original.Mode);
		Assert.Equal (CurveDrawMode.Linear, original.DrawMode);
		Assert.Equal (190, original.ControlPoints[0][128]);
		Assert.Equal (AdvancedBlendMode.Replace, original.AdvancedBlend);
	}
}
