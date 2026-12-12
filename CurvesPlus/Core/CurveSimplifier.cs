using System;
using System.Collections.Generic;

namespace Pinta.Effects.CurvesPlus.Core;

public static class CurveSimplifier
{
	public static SortedList<int, int> Simplify (
		byte[] samples,
		CurveDrawMode targetMode,
		double tolerance = 2.0,
		int maxPoints = 24)
	{
		if (samples.Length != CurveEvaluator.EntryCount)
			throw new ArgumentException ("Samples array must have 256 entries.", nameof (samples));

		if (targetMode == CurveDrawMode.Pencil) {
			SortedList<int, int> dense = new (CurveEvaluator.EntryCount);
			for (int i = 0; i < samples.Length; i++)
				dense.Add (i, samples[i]);
			return dense;
		}

		bool[] keep = new bool[CurveEvaluator.EntryCount];
		keep[0] = true;
		keep[CurveEvaluator.MaxEntry] = true;

		SimplifyRdp (samples, 0, CurveEvaluator.MaxEntry, tolerance, keep);

		SortedList<int, int> result = BuildFromMask (samples, keep);

		if (targetMode == CurveDrawMode.Spline)
			RefineForSpline (samples, result, tolerance, maxPoints);

		PruneIfExceedsMaxPoints (samples, result, maxPoints);
		return result;
	}

	private static void SimplifyRdp (
		byte[] samples,
		int start,
		int end,
		double tolerance,
		bool[] keep)
	{
		if (end - start <= 1)
			return;

		int maxIndex = -1;
		double maxDist = 0.0;

		double x0 = start;
		double y0 = samples[start];
		double x1 = end;
		double y1 = samples[end];
		double dx = x1 - x0;
		double dy = y1 - y0;
		double segLenSq = dx * dx + dy * dy;

		for (int i = start + 1; i < end; i++) {
			double dist = segLenSq <= 0.0
				? Math.Abs (samples[i] - y0)
				: Math.Abs (dy * i - dx * samples[i] + x1 * y0 - y1 * x0) / Math.Sqrt (segLenSq);

			if (dist > maxDist) {
				maxDist = dist;
				maxIndex = i;
			}
		}

		if (maxIndex >= 0 && maxDist > tolerance) {
			keep[maxIndex] = true;
			SimplifyRdp (samples, start, maxIndex, tolerance, keep);
			SimplifyRdp (samples, maxIndex, end, tolerance, keep);
		}
	}

	private static void RefineForSpline (
		byte[] samples,
		SortedList<int, int> points,
		double tolerance,
		int maxPoints)
	{
		while (points.Count < maxPoints) {
			byte[] evaluated = CurveEvaluator.Evaluate (points, CurveDrawMode.Spline);
			int worstX = -1;
			double worstErr = tolerance;

			for (int x = 1; x < CurveEvaluator.MaxEntry; x++) {
				if (points.ContainsKey (x))
					continue;

				double err = Math.Abs (evaluated[x] - samples[x]);
				if (err > worstErr) {
					worstErr = err;
					worstX = x;
				}
			}

			if (worstX < 0)
				break;

			points[worstX] = samples[worstX];
		}
	}

	private static void PruneIfExceedsMaxPoints (
		byte[] samples,
		SortedList<int, int> points,
		int maxPoints)
	{
		while (points.Count > maxPoints && points.Count > 2) {
			int bestRemoveIndex = -1;
			double smallestImpact = double.MaxValue;

			for (int i = 1; i < points.Count - 1; i++) {
				int xPrev = points.Keys[i - 1];
				int yPrev = points.Values[i - 1];
				int xCurr = points.Keys[i];
				int yCurr = points.Values[i];
				int xNext = points.Keys[i + 1];
				int yNext = points.Values[i + 1];

				double t = (double) (xCurr - xPrev) / (xNext - xPrev);
				double interp = yPrev + t * (yNext - yPrev);
				double impact = Math.Abs (yCurr - interp);

				if (impact < smallestImpact) {
					smallestImpact = impact;
					bestRemoveIndex = i;
				}
			}

			if (bestRemoveIndex < 0)
				break;

			points.RemoveAt (bestRemoveIndex);
		}

		if (!points.ContainsKey (0))
			points[0] = samples[0];
		if (!points.ContainsKey (CurveEvaluator.MaxEntry))
			points[CurveEvaluator.MaxEntry] = samples[CurveEvaluator.MaxEntry];
	}

	private static SortedList<int, int> BuildFromMask (byte[] samples, bool[] keep)
	{
		SortedList<int, int> list = new ();
		for (int i = 0; i < keep.Length; i++) {
			if (keep[i])
				list.Add (i, samples[i]);
		}
		return list;
	}
}
