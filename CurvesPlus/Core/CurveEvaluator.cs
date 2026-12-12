using System;
using System.Collections.Generic;
using Pinta.Core;

namespace Pinta.Effects.CurvesPlus.Core;

public static class CurveEvaluator
{
	public const int EntryCount = 256;
	public const int MaxEntry = EntryCount - 1;

	public static SortedList<int, int> CreateDefaultCurve (int neutralY = -1)
	{
		if (neutralY >= 0) {
			return new SortedList<int, int> {
				{ 0, Math.Clamp (neutralY, 0, MaxEntry) },
				{ MaxEntry, Math.Clamp (neutralY, 0, MaxEntry) },
			};
		}

		return new SortedList<int, int> {
			{ 0, 0 },
			{ MaxEntry, MaxEntry },
		};
	}

	public static SortedList<int, int>[] CreateDefaultCurves (ChannelMode mode, AdvancedBlendMode advancedBlend = AdvancedBlendMode.Replace)
	{
		int count = ChannelMetadata.GetChannelCount (mode);
		int neutralY = (mode == ChannelMode.Advanced && advancedBlend != AdvancedBlendMode.Replace) ? 128 : -1;
		SortedList<int, int>[] result = new SortedList<int, int>[count];
		for (int i = 0; i < count; i++)
			result[i] = CreateDefaultCurve (neutralY);
		return result;
	}

	public static byte[] Evaluate (SortedList<int, int>? controlPoints, CurveDrawMode drawMode)
	{
		byte[] lut = new byte[EntryCount];

		if (controlPoints is null || controlPoints.Count == 0) {
			for (int i = 0; i < EntryCount; i++)
				lut[i] = (byte) i;
			return lut;
		}

		int count = controlPoints.Count;
		IList<int> xa = controlPoints.Keys;
		IList<int> ya = controlPoints.Values;

		if (count == 1) {
			byte constant = ClampToByte (ya[0]);
			Array.Fill (lut, constant);
			return lut;
		}

		int firstX = Math.Clamp (xa[0], 0, MaxEntry);
		int lastX = Math.Clamp (xa[count - 1], 0, MaxEntry);
		byte firstY = ClampToByte (ya[0]);
		byte lastY = ClampToByte (ya[count - 1]);

		for (int x = 0; x < firstX; x++)
			lut[x] = firstY;
		for (int x = lastX + 1; x < EntryCount; x++)
			lut[x] = lastY;

		switch (drawMode) {
			case CurveDrawMode.Spline: {
					SplineInterpolator<double> interpolator = new ();
					for (int i = 0; i < count; i++)
						interpolator.Add (xa[i], ya[i]);

					for (int x = firstX; x <= lastX; x++) {
						double y = interpolator.Interpolate (x);
						lut[x] = ClampToByte (Math.Round (y));
					}
					break;
				}

			case CurveDrawMode.Linear:
			case CurveDrawMode.Pencil: {
					if (drawMode == CurveDrawMode.Pencil && count == EntryCount && xa[0] == 0 && xa[MaxEntry] == MaxEntry) {
						for (int x = 0; x < EntryCount; x++)
							lut[x] = ClampToByte (ya[x]);
						break;
					}

					for (int i = 0; i < count - 1; i++) {
						int x0 = xa[i];
						int x1 = xa[i + 1];
						int y0 = ya[i];
						int y1 = ya[i + 1];
						int dx = x1 - x0;

						if (dx <= 0) {
							int cx = Math.Clamp (x0, 0, MaxEntry);
							lut[cx] = ClampToByte (y0);
							continue;
						}

						int start = Math.Max (0, x0);
						int end = Math.Min (MaxEntry, x1);
						for (int x = start; x <= end; x++) {
							double t = (double) (x - x0) / dx;
							lut[x] = ClampToByte (Math.Round (y0 + (y1 - y0) * t));
						}
					}
					break;
				}

			default:
				throw new ArgumentOutOfRangeException (nameof (drawMode), drawMode, null);
		}

		return lut;
	}

	public static SortedList<int, int> SampleToPencilPoints (SortedList<int, int> controlPoints, CurveDrawMode fromMode)
	{
		byte[] lut = Evaluate (controlPoints, fromMode);
		SortedList<int, int> dense = new (EntryCount);
		for (int i = 0; i < EntryCount; i++)
			dense.Add (i, lut[i]);
		return dense;
	}

	public static SortedList<int, int> SmoothPencilCurve (SortedList<int, int> controlPoints, int passes = 2)
	{
		byte[] current = Evaluate (controlPoints, CurveDrawMode.Pencil);
		byte[] next = new byte[EntryCount];

		for (int pass = 0; pass < passes; pass++) {
			next[0] = current[0];
			next[MaxEntry] = current[MaxEntry];

			for (int x = 1; x < MaxEntry; x++) {
				int xm2 = current[Math.Max (0, x - 2)];
				int xm1 = current[x - 1];
				int x0 = current[x];
				int xp1 = current[x + 1];
				int xp2 = current[Math.Min (MaxEntry, x + 2)];
				int weighted = (xm2 + 4 * xm1 + 6 * x0 + 4 * xp1 + xp2 + 8) / 16;
				next[x] = ClampToByte (weighted);
			}

			Buffer.BlockCopy (next, 0, current, 0, EntryCount);
		}

		SortedList<int, int> smoothed = new (EntryCount);
		for (int i = 0; i < EntryCount; i++)
			smoothed.Add (i, current[i]);
		return smoothed;
	}

	public static bool IsIdentityLut (byte[] lut)
	{
		for (int i = 0; i < lut.Length; i++) {
			if (lut[i] != i)
				return false;
		}
		return true;
	}

	public static bool IsConstantLut (byte[] lut, byte value)
	{
		for (int i = 0; i < lut.Length; i++) {
			if (lut[i] != value)
				return false;
		}
		return true;
	}

	public static byte ClampToByte (int value)
		=> (byte) Math.Clamp (value, 0, 255);

	public static byte ClampToByte (double value)
		=> double.IsNaN (value) ? (byte) 0 : (byte) Math.Clamp ((int) value, 0, 255);
}
