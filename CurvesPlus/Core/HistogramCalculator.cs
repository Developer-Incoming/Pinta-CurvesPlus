using System;
using System.Collections.Generic;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects.CurvesPlus.Core;

public sealed class HistogramSnapshot
{
	public ColorBgra[] SamplePixels { get; }

	public HistogramSnapshot (ColorBgra[] samplePixels)
	{
		SamplePixels = samplePixels;
	}

	public static HistogramSnapshot Empty { get; } = new ([]);

	public static HistogramSnapshot Capture (Document doc, int maxSamples = 65536)
	{
		ImageSurface surface = doc.Layers.CurrentUserLayer.Surface;
		RectangleI bounds = doc.Selection.Visible
			? doc.GetSelectedBounds (canvasOnly: true)
			: surface.GetBounds ();
		if (bounds.Width <= 0 || bounds.Height <= 0)
			bounds = surface.GetBounds ();

		if (bounds.Width <= 0 || bounds.Height <= 0)
			return Empty;

		byte[]? mask = null;
		if (doc.Selection.Visible && doc.Selection.SelectionPolygons.Count > 0)
			mask = RasterizeSelectionMask (doc, bounds);

		ReadOnlySpan<ColorBgra> pixels = surface.GetReadOnlyPixelData ();
		return CaptureFromSpan (pixels, surface.Width, bounds, mask, maxSamples);
	}

	public static HistogramSnapshot CaptureFromSpan (
		ReadOnlySpan<ColorBgra> pixels,
		int surfaceWidth,
		RectangleI bounds,
		ReadOnlySpan<byte> selectionMask = default,
		int maxSamples = 65536)
	{
		if (bounds.Width <= 0 || bounds.Height <= 0)
			return Empty;

		long totalBoundsPixels = (long) bounds.Width * bounds.Height;
		int stride = totalBoundsPixels <= maxSamples
			? 1
			: (int) Math.Max (1, Math.Ceiling (Math.Sqrt ((double) totalBoundsPixels / maxSamples)));

		List<ColorBgra> samples = new (Math.Min (maxSamples, (int) Math.Min (totalBoundsPixels, int.MaxValue)));
		bool hasMask = selectionMask.Length == bounds.Width * bounds.Height;

		for (int dy = 0; dy < bounds.Height; dy += stride) {
			int y = bounds.Y + dy;
			int rowOffset = y * surfaceWidth + bounds.X;
			int maskRowOffset = dy * bounds.Width;
			for (int dx = 0; dx < bounds.Width; dx += stride) {
				if (hasMask && selectionMask[maskRowOffset + dx] == 0)
					continue;
				samples.Add (pixels[rowOffset + dx]);
			}
		}

		// Fallback if polygon mask was sparse at coarse stride
		if (samples.Count == 0 && hasMask && stride > 1) {
			for (int dy = 0; dy < bounds.Height; dy++) {
				int y = bounds.Y + dy;
				int rowOffset = y * surfaceWidth + bounds.X;
				int maskRowOffset = dy * bounds.Width;
				for (int dx = 0; dx < bounds.Width; dx++) {
					if (selectionMask[maskRowOffset + dx] != 0) {
						samples.Add (pixels[rowOffset + dx]);
						if (samples.Count >= maxSamples)
							return new HistogramSnapshot ([.. samples]);
					}
				}
			}
		}

		return new HistogramSnapshot ([.. samples]);
	}

	public long[][] ComputeInputHistogram (ChannelMode mode, Channel advancedIn = Channel.L)
	{
		int channelCount = ChannelMetadata.GetChannelCount (mode);
		long[][] hist = new long[channelCount][];
		for (int c = 0; c < channelCount; c++)
			hist[c] = new long[256];

		ReadOnlySpan<ColorBgra> pixels = SamplePixels;
		for (int i = 0; i < pixels.Length; i++) {
			ColorBgra px = pixels[i];
			ColorSpaceConverter.Unpremultiply (px, out byte r, out byte g, out byte b, out byte a);

			switch (mode) {
				case ChannelMode.L:
					hist[0][ColorSpaceConverter.GetLuminosity (r, g, b)]++;
					break;
				case ChannelMode.Rgb:
					hist[0][r]++;
					hist[1][g]++;
					hist[2][b]++;
					break;
				case ChannelMode.A:
					hist[0][a]++;
					break;
				case ChannelMode.Cmyk: {
						ColorSpaceConverter.RgbToCmyk (r, g, b, out byte c, out byte m, out byte y, out byte k);
						hist[0][c]++;
						hist[1][m]++;
						hist[2][y]++;
						hist[3][k]++;
						break;
					}
				case ChannelMode.Hsv: {
						ColorSpaceConverter.RgbToHsv (r, g, b, out byte h, out byte s, out byte v);
						hist[0][h]++;
						hist[1][s]++;
						hist[2][v]++;
						break;
					}
				case ChannelMode.Hsl: {
						ColorSpaceConverter.RgbToHsl (r, g, b, out byte h, out byte s, out byte l);
						hist[0][h]++;
						hist[1][s]++;
						hist[2][l]++;
						break;
					}
				case ChannelMode.Lab: {
						ColorSpaceConverter.RgbToLab (r, g, b, out byte ll, out byte la, out byte lb);
						hist[0][ll]++;
						hist[1][la]++;
						hist[2][lb]++;
						break;
					}
				case ChannelMode.Oklab: {
						ColorSpaceConverter.RgbToOklab (r, g, b, out byte ol, out byte oa, out byte ob);
						hist[0][ol]++;
						hist[1][oa]++;
						hist[2][ob]++;
						break;
					}
				case ChannelMode.Advanced:
					hist[0][ColorSpaceConverter.ExtractChannel (r, g, b, a, advancedIn)]++;
					break;
			}
		}

		return hist;
	}

	private static byte[] RasterizeSelectionMask (Document doc, RectangleI bounds)
	{
		using ImageSurface maskSurface = CairoExtensions.CreateImageSurface (Format.A8, bounds.Width, bounds.Height);
		using Context ctx = new (maskSurface);
		ctx.Translate (-bounds.X, -bounds.Y);
		doc.Selection.Clip (ctx);
		ctx.SetSourceRgba (1, 1, 1, 1);
		ctx.Paint ();
		maskSurface.Flush ();

		int stride = maskSurface.Stride;
		ReadOnlySpan<byte> data = maskSurface.GetData ();
		byte[] result = new byte[bounds.Width * bounds.Height];
		for (int y = 0; y < bounds.Height; y++)
			data.Slice (y * stride, bounds.Width).CopyTo (result.AsSpan (y * bounds.Width, bounds.Width));
		return result;
	}
}
