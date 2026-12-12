using System;
using System.Collections.Generic;
using Pinta.Effects.CurvesPlus.Core;
using Xunit;

namespace Pinta.Effects.CurvesPlus.Tests;

public sealed class CurveEvaluatorAndSimplifierTests
{
	[Fact]
	public void Evaluate_Default_Produces_Identity_In_Spline_And_Linear ()
	{
		SortedList<int, int> curve = CurveEvaluator.CreateDefaultCurve ();

		byte[] splineLut = CurveEvaluator.Evaluate (curve, CurveDrawMode.Spline);
		byte[] linearLut = CurveEvaluator.Evaluate (curve, CurveDrawMode.Linear);

		Assert.True (CurveEvaluator.IsIdentityLut (splineLut));
		Assert.True (CurveEvaluator.IsIdentityLut (linearLut));
	}

	[Fact]
	public void Evaluate_Inset_Endpoints_Clamps_Flat_Outside_Range ()
	{
		SortedList<int, int> curve = new () {
			{ 40, 20 },
			{ 200, 220 },
		};

		byte[] lut = CurveEvaluator.Evaluate (curve, CurveDrawMode.Linear);
		Assert.Equal (20, lut[0]);
		Assert.Equal (20, lut[39]);
		Assert.Equal (220, lut[201]);
		Assert.Equal (220, lut[255]);
		Assert.InRange (lut[120], 119, 121);
	}

	[Fact]
	public void Evaluate_Clamps_Spline_Overshoot_To_Byte_Bounds ()
	{
		SortedList<int, int> curve = new () {
			{ 0, 0 },
			{ 20, 250 },
			{ 60, 10 },
			{ 255, 255 },
		};

		byte[] lut = CurveEvaluator.Evaluate (curve, CurveDrawMode.Spline);
		Assert.Equal (256, lut.Length);
		Assert.Equal (0, lut[0]);
		Assert.Equal (250, lut[20]);
		Assert.Equal (10, lut[60]);
		Assert.Equal (255, lut[255]);
	}

	[Fact]
	public void SmoothPencilCurve_Reduces_High_Frequency_Jitter ()
	{
		SortedList<int, int> noisy = new ();
		for (int x = 0; x < 256; x++) {
			int jitter = (x % 2 == 0) ? 18 : -18;
			noisy[x] = Math.Clamp (x + jitter, 0, 255);
		}

		SortedList<int, int> smoothed = CurveEvaluator.SmoothPencilCurve (noisy, passes: 3);
		double beforeEnergy = Roughness (noisy);
		double afterEnergy = Roughness (smoothed);

		Assert.True (afterEnergy < beforeEnergy * 0.25);

		static double Roughness (SortedList<int, int> pts)
		{
			double total = 0;
			for (int i = 1; i < pts.Count; i++)
				total += Math.Abs (pts.Values[i] - pts.Values[i - 1]);
			return total;
		}
	}

	[Fact]
	public void CurveSimplifier_Reconstructs_Smooth_Curve_Within_Tolerance ()
	{
		byte[] samples = new byte[256];
		for (int x = 0; x < 256; x++) {
			double t = x / 255.0;
			double s = 0.5 - 0.5 * Math.Cos (Math.PI * t);
			samples[x] = (byte) Math.Round (s * 255.0);
		}

		SortedList<int, int> simplified = CurveSimplifier.Simplify (samples, CurveDrawMode.Spline, tolerance: 2.0, maxPoints: 16);
		Assert.InRange (simplified.Count, 3, 16);
		Assert.True (simplified.ContainsKey (0));
		Assert.True (simplified.ContainsKey (255));

		byte[] reconstructed = CurveEvaluator.Evaluate (simplified, CurveDrawMode.Spline);
		int maxErr = 0;
		for (int x = 0; x < 256; x++)
			maxErr = Math.Max (maxErr, Math.Abs (reconstructed[x] - samples[x]));

		Assert.True (maxErr <= 3, $"Max spline reconstruction error was {maxErr}");
	}
}
