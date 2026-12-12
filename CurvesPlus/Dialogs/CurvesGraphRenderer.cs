using System;
using System.Collections.Generic;
using Cairo;
using Pinta.Core;
using Pinta.Effects.CurvesPlus.Core;

namespace Pinta.Effects.CurvesPlus.Dialogs;

internal readonly record struct GraphLayout (
	double PlotX,
	double PlotY,
	double PlotW,
	double PlotH,
	double LeftBarX,
	double LeftBarW,
	double BottomBarY,
	double BottomBarH)
{
	public const double Pad = 8.0;
	public const double BarThickness = 14.0;
	public const double Gap = 4.0;

	public static GraphLayout Compute (int width, int height)
	{
		double leftBarX = Pad;
		double plotX = Pad + BarThickness + Gap;
		double plotY = Pad;
		double plotW = Math.Max (64.0, width - plotX - Pad);
		double plotH = Math.Max (64.0, height - plotY - Gap - BarThickness - Pad);
		double bottomBarY = plotY + plotH + Gap;

		return new GraphLayout (
			PlotX: plotX,
			PlotY: plotY,
			PlotW: plotW,
			PlotH: plotH,
			LeftBarX: leftBarX,
			LeftBarW: BarThickness,
			BottomBarY: bottomBarY,
			BottomBarH: BarThickness);
	}

	public PointD CurveToCanvas (double x, double y)
		=> new (
			PlotX + (x / 255.0) * PlotW,
			PlotY + ((255.0 - y) / 255.0) * PlotH);

	public PointI CanvasToCurve (double px, double py)
	{
		int x = Math.Clamp ((int) Math.Round (((px - PlotX) / PlotW) * 255.0), 0, 255);
		int y = Math.Clamp ((int) Math.Round (255.0 - ((py - PlotY) / PlotH) * 255.0), 0, 255);
		return new PointI (x, y);
	}

	public bool ContainsPlotPoint (double px, double py)
		=> px >= PlotX - 4 && px <= PlotX + PlotW + 4 && py >= PlotY - 4 && py <= PlotY + PlotH + 4;
}

internal static class CurvesGraphRenderer
{
	public static void Render (
		Context g,
		GraphLayout layout,
		bool darkMode,
		ChannelMode mode,
		CurveDrawMode drawMode,
		Channel advancedIn,
		Channel advancedOut,
		AdvancedBlendMode advancedBlend,
		SortedList<int, int>[] controlPoints,
		bool[] checkedChannels,
		int selectedChannel,
		int? selectedPointKey,
		PointI? hoverCurvePos,
		HistogramDisplayMode histogramMode,
		long[][]? inputHistogram,
		long[][]? outputHistogram)
	{
		IReadOnlyList<Channel> channels = ChannelMetadata.GetChannels (mode, advancedIn);
		Channel inputRampChannel = ResolveRampChannel (mode, channels, checkedChannels, selectedChannel, isOutput: false, advancedIn, advancedOut);
		Channel outputRampChannel = ResolveRampChannel (mode, channels, checkedChannels, selectedChannel, isOutput: true, advancedIn, advancedOut);

		DrawAxisRamps (g, layout, darkMode, inputRampChannel, outputRampChannel);
		DrawPlotBackgroundAndGrid (g, layout, darkMode, mode, advancedBlend, channels, checkedChannels);

		g.Save ();
		g.Rectangle (layout.PlotX, layout.PlotY, layout.PlotW, layout.PlotH);
		g.Clip ();

		DrawHistograms (g, layout, darkMode, channels, checkedChannels, histogramMode, inputHistogram, outputHistogram);
		DrawHoverCrosshairs (g, layout, darkMode, hoverCurvePos);
		DrawCurves (g, layout, darkMode, channels, drawMode, controlPoints, checkedChannels);
		if (drawMode != CurveDrawMode.Pencil)
			DrawControlPoints (g, layout, darkMode, channels, controlPoints, checkedChannels, selectedChannel, selectedPointKey);

		g.Restore ();

		// Crisp plot border
		g.SetSourceRgba (darkMode ? 0.42 : 0.45, darkMode ? 0.44 : 0.47, darkMode ? 0.48 : 0.52, 1.0);
		g.LineWidth = 1.0;
		g.Rectangle (layout.PlotX + 0.5, layout.PlotY + 0.5, layout.PlotW - 1.0, layout.PlotH - 1.0);
		g.Stroke ();
	}

	private static Channel ResolveRampChannel (
		ChannelMode mode,
		IReadOnlyList<Channel> channels,
		bool[] checkedChannels,
		int selectedChannel,
		bool isOutput,
		Channel advancedIn,
		Channel advancedOut)
	{
		if (mode == ChannelMode.Advanced)
			return isOutput ? advancedOut : advancedIn;

		if (selectedChannel >= 0 && selectedChannel < channels.Count && checkedChannels[selectedChannel])
			return channels[selectedChannel];

		int checkedCount = 0;
		int firstChecked = 0;
		for (int i = 0; i < channels.Count && i < checkedChannels.Length; i++) {
			if (checkedChannels[i]) {
				if (checkedCount == 0)
					firstChecked = i;
				checkedCount++;
			}
		}

		if (checkedCount == 1)
			return channels[firstChecked];

		return mode == ChannelMode.Rgb ? Channel.L : channels[firstChecked];
	}

	private static void DrawAxisRamps (
		Context g,
		GraphLayout layout,
		bool darkMode,
		Channel inputChannel,
		Channel outputChannel)
	{
		const int steps = 64;

		// Left vertical output ramp (bottom=0 -> top=255)
		if (outputChannel == Channel.A)
			DrawCheckerboard (g, layout.LeftBarX, layout.PlotY, layout.LeftBarW, layout.PlotH, 5);

		double sliceH = layout.PlotH / steps;
		for (int i = 0; i < steps; i++) {
			double t = 1.0 - (i + 0.5) / steps;
			double y = layout.PlotY + i * sliceH;
			if (outputChannel == Channel.A) {
				g.SetSourceRgba (0.95, 0.95, 0.95, t);
			} else {
				RgbColorD col = ChannelMetadata.GetAxisGradientColor (outputChannel, t);
				g.SetSourceRgba (col.R, col.G, col.B, 1.0);
			}
			g.Rectangle (layout.LeftBarX, y, layout.LeftBarW, sliceH + 0.6);
			g.Fill ();
		}

		g.SetSourceRgba (darkMode ? 0.40 : 0.50, darkMode ? 0.42 : 0.52, darkMode ? 0.46 : 0.56, 1.0);
		g.LineWidth = 1.0;
		g.Rectangle (layout.LeftBarX + 0.5, layout.PlotY + 0.5, layout.LeftBarW - 1.0, layout.PlotH - 1.0);
		g.Stroke ();

		// Bottom horizontal input ramp (left=0 -> right=255)
		if (inputChannel == Channel.A)
			DrawCheckerboard (g, layout.PlotX, layout.BottomBarY, layout.PlotW, layout.BottomBarH, 5);

		double sliceW = layout.PlotW / steps;
		for (int i = 0; i < steps; i++) {
			double t = (i + 0.5) / steps;
			double x = layout.PlotX + i * sliceW;
			if (inputChannel == Channel.A) {
				g.SetSourceRgba (0.95, 0.95, 0.95, t);
			} else {
				RgbColorD col = ChannelMetadata.GetAxisGradientColor (inputChannel, t);
				g.SetSourceRgba (col.R, col.G, col.B, 1.0);
			}
			g.Rectangle (x, layout.BottomBarY, sliceW + 0.6, layout.BottomBarH);
			g.Fill ();
		}

		g.SetSourceRgba (darkMode ? 0.40 : 0.50, darkMode ? 0.42 : 0.52, darkMode ? 0.46 : 0.56, 1.0);
		g.LineWidth = 1.0;
		g.Rectangle (layout.PlotX + 0.5, layout.BottomBarY + 0.5, layout.PlotW - 1.0, layout.BottomBarH - 1.0);
		g.Stroke ();
	}

	private static void DrawCheckerboard (Context g, double x, double y, double w, double h, int cell)
	{
		g.Save ();
		g.Rectangle (x, y, w, h);
		g.Clip ();

		int cols = (int) Math.Ceiling (w / cell);
		int rows = (int) Math.Ceiling (h / cell);
		for (int r = 0; r < rows; r++) {
			for (int c = 0; c < cols; c++) {
				bool light = ((r + c) & 1) == 0;
				double shade = light ? 0.85 : 0.55;
				g.SetSourceRgba (shade, shade, shade, 1.0);
				g.Rectangle (x + c * cell, y + r * cell, cell, cell);
				g.Fill ();
			}
		}

		g.Restore ();
	}

	private static void DrawPlotBackgroundAndGrid (
		Context g,
		GraphLayout layout,
		bool darkMode,
		ChannelMode mode,
		AdvancedBlendMode advancedBlend,
		IReadOnlyList<Channel> channels,
		bool[] checkedChannels)
	{
		if (darkMode)
			g.SetSourceRgba (0.12, 0.12, 0.14, 1.0);
		else
			g.SetSourceRgba (0.99, 0.99, 1.00, 1.0);

		g.Rectangle (layout.PlotX, layout.PlotY, layout.PlotW, layout.PlotH);
		g.Fill ();

		double gridShade = darkMode ? 1.0 : 0.0;

		// 8x8 minor grid
		g.SetSourceRgba (gridShade, gridShade, gridShade, 0.07);
		g.LineWidth = 1.0;
		for (int i = 1; i < 8; i++) {
			if ((i & 1) == 0)
				continue;
			double gx = Math.Round (layout.PlotX + (i / 8.0) * layout.PlotW) + 0.5;
			double gy = Math.Round (layout.PlotY + (i / 8.0) * layout.PlotH) + 0.5;
			g.MoveTo (gx, layout.PlotY);
			g.LineTo (gx, layout.PlotY + layout.PlotH);
			g.MoveTo (layout.PlotX, gy);
			g.LineTo (layout.PlotX + layout.PlotW, gy);
		}
		g.Stroke ();

		// 4x4 dashed major grid
		g.SetSourceRgba (gridShade, gridShade, gridShade, 0.22);
		g.SetDash ([4.0, 4.0], 0.0);
		for (int i = 1; i < 4; i++) {
			double gx = Math.Round (layout.PlotX + (i / 4.0) * layout.PlotW) + 0.5;
			double gy = Math.Round (layout.PlotY + (i / 4.0) * layout.PlotH) + 0.5;
			g.MoveTo (gx, layout.PlotY);
			g.LineTo (gx, layout.PlotY + layout.PlotH);
			g.MoveTo (layout.PlotX, gy);
			g.LineTo (layout.PlotX + layout.PlotW, gy);
		}
		g.Stroke ();
		g.SetDash ([], 0.0);

		// Reference guide: horizontal neutral y=128 for Advanced Offset/Scale, else diagonal y=x
		g.SetSourceRgba (gridShade, gridShade, gridShade, 0.28);
		g.LineWidth = 1.0;
		if (mode == ChannelMode.Advanced && advancedBlend != AdvancedBlendMode.Replace) {
			PointD left = layout.CurveToCanvas (0, 128);
			PointD right = layout.CurveToCanvas (255, 128);
			g.MoveTo (left.X, left.Y);
			g.LineTo (right.X, right.Y);
		} else {
			PointD bl = layout.CurveToCanvas (0, 0);
			PointD tr = layout.CurveToCanvas (255, 255);
			g.MoveTo (bl.X, bl.Y);
			g.LineTo (tr.X, tr.Y);
		}
		g.Stroke ();

		// Neutral 128 midpoint crosshairs for signed chroma channels (Lab a*/b*, Oklab a/b)
		bool anySigned = false;
		for (int i = 0; i < channels.Count && i < checkedChannels.Length; i++) {
			if (checkedChannels[i] && ChannelMetadata.IsSignedNeutral128 (channels[i])) {
				anySigned = true;
				break;
			}
		}

		if (anySigned) {
			PointD mid = layout.CurveToCanvas (128, 128);
			g.SetSourceRgba (gridShade, gridShade, gridShade, 0.35);
			g.MoveTo (mid.X, layout.PlotY);
			g.LineTo (mid.X, layout.PlotY + layout.PlotH);
			g.MoveTo (layout.PlotX, mid.Y);
			g.LineTo (layout.PlotX + layout.PlotW, mid.Y);
			g.Stroke ();
		}
	}

	private static void DrawHistograms (
		Context g,
		GraphLayout layout,
		bool darkMode,
		IReadOnlyList<Channel> channels,
		bool[] checkedChannels,
		HistogramDisplayMode histogramMode,
		long[][]? inputHistogram,
		long[][]? outputHistogram)
	{
		if (histogramMode == HistogramDisplayMode.Off)
			return;

		bool showInput = histogramMode is HistogramDisplayMode.OutputAndInput or HistogramDisplayMode.InputOnly;
		bool showOutput = histogramMode is HistogramDisplayMode.OutputAndInput or HistogramDisplayMode.OutputOnly;

		long inputMax = showInput ? ComputeRobustMax (inputHistogram, checkedChannels) : 1;
		long outputMax = showOutput ? ComputeRobustMax (outputHistogram, checkedChannels) : 1;
		long sharedMax = Math.Max (1, Math.Max (inputMax, outputMax));

		if (showInput && inputHistogram is not null) {
			for (int c = 0; c < channels.Count && c < inputHistogram.Length; c++) {
				if (!checkedChannels[c])
					continue;
				RgbColorD col = ChannelMetadata.GetStrokeRgb (channels[c], darkMode);
				double fillAlpha = histogramMode == HistogramDisplayMode.InputOnly ? 0.25 : 0.11;
				double strokeAlpha = histogramMode == HistogramDisplayMode.InputOnly ? 0.55 : 0.22;
				DrawHistogramPolygon (g, layout, inputHistogram[c], sharedMax, col, fillAlpha, strokeAlpha);
			}
		}

		if (showOutput && outputHistogram is not null) {
			for (int c = 0; c < channels.Count && c < outputHistogram.Length; c++) {
				if (!checkedChannels[c])
					continue;
				RgbColorD col = ChannelMetadata.GetStrokeRgb (channels[c], darkMode);
				DrawHistogramPolygon (g, layout, outputHistogram[c], sharedMax, col, fillAlpha: 0.24, strokeAlpha: 0.62);
			}
		}
	}

	private static long ComputeRobustMax (long[][]? hist, bool[] checkedChannels)
	{
		if (hist is null || hist.Length == 0)
			return 1;

		List<long> topValues = [];
		for (int c = 0; c < hist.Length; c++) {
			if (c < checkedChannels.Length && !checkedChannels[c])
				continue;
			long[] bins = hist[c];
			for (int i = 0; i < bins.Length; i++) {
				if (bins[i] > 0)
					topValues.Add (bins[i]);
			}
		}

		if (topValues.Count == 0)
			return 1;

		topValues.Sort ();
		// Use the 99th-percentile bin so solid black/white background spikes don't flatten midtones.
		int idx = Math.Max (0, (int) Math.Floor ((topValues.Count - 1) * 0.99));
		return Math.Max (1, topValues[idx]);
	}

	private static void DrawHistogramPolygon (
		Context g,
		GraphLayout layout,
		long[] bins,
		long maxVal,
		RgbColorD col,
		double fillAlpha,
		double strokeAlpha)
	{
		double bottomY = layout.PlotY + layout.PlotH;
		double maxHeight = layout.PlotH * 0.92;

		g.MoveTo (layout.PlotX, bottomY);
		for (int i = 0; i < 256; i++) {
			double x = layout.PlotX + (i / 255.0) * layout.PlotW;
			double norm = Math.Min (1.0, (double) bins[i] / maxVal);
			double y = bottomY - norm * maxHeight;
			g.LineTo (x, y);
		}
		g.LineTo (layout.PlotX + layout.PlotW, bottomY);
		g.ClosePath ();

		g.SetSourceRgba (col.R, col.G, col.B, fillAlpha);
		g.FillPreserve ();

		g.SetSourceRgba (col.R, col.G, col.B, strokeAlpha);
		g.LineWidth = 1.0;
		g.Stroke ();
	}

	private static void DrawHoverCrosshairs (Context g, GraphLayout layout, bool darkMode, PointI? hoverCurvePos)
	{
		if (hoverCurvePos is not PointI pos)
			return;

		PointD canvas = layout.CurveToCanvas (pos.X, pos.Y);
		double shade = darkMode ? 1.0 : 0.0;
		g.SetSourceRgba (shade, shade, shade, 0.25);
		g.LineWidth = 0.8;
		g.MoveTo (canvas.X, layout.PlotY);
		g.LineTo (canvas.X, layout.PlotY + layout.PlotH);
		g.MoveTo (layout.PlotX, canvas.Y);
		g.LineTo (layout.PlotX + layout.PlotW, canvas.Y);
		g.Stroke ();
	}

	private static void DrawCurves (
		Context g,
		GraphLayout layout,
		bool darkMode,
		IReadOnlyList<Channel> channels,
		CurveDrawMode drawMode,
		SortedList<int, int>[] controlPoints,
		bool[] checkedChannels)
	{
		// Draw unchecked channels first, then checked channels on top.
		for (int pass = 0; pass < 2; pass++) {
			bool drawChecked = pass == 1;
			for (int c = 0; c < channels.Count && c < controlPoints.Length; c++) {
				bool isChecked = c < checkedChannels.Length && checkedChannels[c];
				if (isChecked != drawChecked)
					continue;

				byte[] lut = CurveEvaluator.Evaluate (controlPoints[c], drawMode);
				Channel ch = channels[c];
				double alpha = isChecked ? 0.96 : 0.32;
				double lineWidth = isChecked ? 2.2 : 1.2;

				g.LineCap = LineCap.Round;
				g.LineJoin = LineJoin.Round;
				g.LineWidth = lineWidth;

				if (ChannelMetadata.IsCyclicHue (ch) && isChecked) {
					for (int x = 0; x < 255; x++) {
						PointD p0 = layout.CurveToCanvas (x, lut[x]);
						PointD p1 = layout.CurveToCanvas (x + 1, lut[x + 1]);
						RgbColorD segCol = ChannelMetadata.HueToRgb (x / 255.0);
						g.SetSourceRgba (segCol.R, segCol.G, segCol.B, alpha);
						g.MoveTo (p0.X, p0.Y);
						g.LineTo (p1.X, p1.Y);
						g.Stroke ();
					}
				} else {
					RgbColorD col = ChannelMetadata.GetStrokeRgb (ch, darkMode);
					g.SetSourceRgba (col.R, col.G, col.B, alpha);
					PointD first = layout.CurveToCanvas (0, lut[0]);
					g.MoveTo (first.X, first.Y);
					for (int x = 1; x < 256; x++) {
						PointD pt = layout.CurveToCanvas (x, lut[x]);
						g.LineTo (pt.X, pt.Y);
					}
					g.Stroke ();
				}
			}
		}
	}

	private static void DrawControlPoints (
		Context g,
		GraphLayout layout,
		bool darkMode,
		IReadOnlyList<Channel> channels,
		SortedList<int, int>[] controlPoints,
		bool[] checkedChannels,
		int selectedChannel,
		int? selectedPointKey)
	{
		for (int pass = 0; pass < 2; pass++) {
			bool drawChecked = pass == 1;
			for (int c = 0; c < channels.Count && c < controlPoints.Length; c++) {
				bool isChecked = c < checkedChannels.Length && checkedChannels[c];
				if (isChecked != drawChecked)
					continue;

				SortedList<int, int> pts = controlPoints[c];
				RgbColorD col = ChannelMetadata.GetStrokeRgb (channels[c], darkMode);

				for (int i = 0; i < pts.Count; i++) {
					int kx = pts.Keys[i];
					int vy = pts.Values[i];
					PointD pt = layout.CurveToCanvas (kx, vy);
					bool isSelected = isChecked && c == selectedChannel && selectedPointKey == kx;

					double radius = isSelected ? 5.5 : (isChecked ? 4.0 : 2.5);
					RectangleD ellipse = new (pt.X - radius, pt.Y - radius, radius * 2.0, radius * 2.0);

					if (isSelected) {
						Color ringCol = darkMode ? new Color (1, 1, 1, 0.95) : new Color (0.08, 0.08, 0.1, 0.95);
						Color fillCol = new (col.R, col.G, col.B, 1.0);
						g.FillEllipse (ellipse, fillCol);
						g.DrawEllipse (ellipse, ringCol, 2);
					} else if (isChecked) {
						Color fillCol = darkMode ? new Color (0.16, 0.16, 0.18, 1.0) : new Color (1.0, 1.0, 1.0, 1.0);
						Color borderCol = new (col.R, col.G, col.B, 0.98);
						g.FillEllipse (ellipse, fillCol);
						g.DrawEllipse (ellipse, borderCol, 2);
					} else {
						Color fillCol = new (col.R, col.G, col.B, 0.45);
						g.FillEllipse (ellipse, fillCol);
					}
				}
			}
		}
	}
}
