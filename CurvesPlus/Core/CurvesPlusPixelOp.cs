using System;
using System.Collections.Generic;
using Cairo;
using Pinta.Core;

namespace Pinta.Effects.CurvesPlus.Core;

public sealed class CurvesPlusPixelOp
{
	public ChannelMode Mode { get; }
	public Channel AdvancedIn { get; }
	public Channel AdvancedOut { get; }
	public AdvancedBlendMode AdvancedBlend { get; }
	public byte[][] Luts { get; }
	public bool[] IsIdentityChannel { get; }
	public bool IsAllIdentity { get; }

	public CurvesPlusPixelOp (
		ChannelMode mode,
		SortedList<int, int>[] controlPoints,
		CurveDrawMode drawMode,
		Channel advancedIn = Channel.L,
		Channel advancedOut = Channel.A,
		AdvancedBlendMode advancedBlend = AdvancedBlendMode.Replace)
	{
		Mode = mode;
		AdvancedIn = advancedIn;
		AdvancedOut = advancedOut;
		AdvancedBlend = advancedBlend;

		int expectedChannels = ChannelMetadata.GetChannelCount (mode);
		Luts = new byte[expectedChannels][];
		IsIdentityChannel = new bool[expectedChannels];

		bool allIdentity = true;
		for (int c = 0; c < expectedChannels; c++) {
			SortedList<int, int>? pts = c < controlPoints.Length ? controlPoints[c] : null;
			byte[] lut = CurveEvaluator.Evaluate (pts, drawMode);
			Luts[c] = lut;

			bool isChannelIdentity;
			if (mode == ChannelMode.Advanced) {
				isChannelIdentity = advancedBlend == AdvancedBlendMode.Replace
					? (advancedIn == advancedOut && CurveEvaluator.IsIdentityLut (lut))
					: CurveEvaluator.IsConstantLut (lut, 128);
			} else {
				isChannelIdentity = CurveEvaluator.IsIdentityLut (lut);
			}

			IsIdentityChannel[c] = isChannelIdentity;
			allIdentity &= isChannelIdentity;
		}

		IsAllIdentity = allIdentity;
	}

	public bool ModifiesAlpha
		=> Mode == ChannelMode.A || (Mode == ChannelMode.Advanced && AdvancedOut == Channel.A);

	public ColorBgra Apply (in ColorBgra color)
	{
		if (IsAllIdentity)
			return color;

		if (color.A == 0 && !ModifiesAlpha)
			return color;

		ColorSpaceConverter.Unpremultiply (color, out byte r, out byte g, out byte b, out byte a);
		ApplyStraight (ref r, ref g, ref b, ref a);
		return ColorSpaceConverter.Premultiply (r, g, b, a);
	}

	public void Apply (Span<ColorBgra> dst, ReadOnlySpan<ColorBgra> src)
	{
		if (IsAllIdentity) {
			src.CopyTo (dst);
			return;
		}

		bool modifiesAlpha = ModifiesAlpha;

		for (int i = 0; i < src.Length; i++) {
			ColorBgra s = src[i];
			if (s.A == 0 && !modifiesAlpha) {
				dst[i] = s;
				continue;
			}

			ColorSpaceConverter.Unpremultiply (s, out byte r, out byte g, out byte b, out byte a);
			ApplyStraight (ref r, ref g, ref b, ref a);
			dst[i] = ColorSpaceConverter.Premultiply (r, g, b, a);
		}
	}

	public void Apply (ImageSurface dst, ImageSurface src, ReadOnlySpan<RectangleI> rois)
	{
		ReadOnlySpan<ColorBgra> srcData = src.GetReadOnlyPixelData ();
		Span<ColorBgra> dstData = dst.GetPixelData ();
		int srcWidth = src.Width;
		int dstWidth = dst.Width;

		foreach (RectangleI roi in rois) {
			for (int y = roi.Y; y <= roi.Bottom; y++) {
				ReadOnlySpan<ColorBgra> srcRow = srcData.Slice (y * srcWidth + roi.X, roi.Width);
				Span<ColorBgra> dstRow = dstData.Slice (y * dstWidth + roi.X, roi.Width);
				Apply (dstRow, srcRow);
			}
		}
	}

	public long[][] TransformHistogram (long[][] inputHistogram, ReadOnlySpan<ColorBgra> samplePixels)
	{
		if (Mode == ChannelMode.Advanced && AdvancedBlend != AdvancedBlendMode.Replace && samplePixels.Length > 0) {
			long[] after = new long[256];
			byte[] lut = Luts[0];
			for (int i = 0; i < samplePixels.Length; i++) {
				ColorSpaceConverter.Unpremultiply (samplePixels[i], out byte r, out byte g, out byte b, out byte a);
				byte inVal = ColorSpaceConverter.ExtractChannel (r, g, b, a, AdvancedIn);
				byte mapped = lut[inVal];
				byte outVal = ComputeAdvancedOutput (r, g, b, a, mapped);
				after[outVal]++;
			}
			return [after];
		}

		int channels = Luts.Length;
		long[][] output = new long[channels][];
		for (int c = 0; c < channels; c++) {
			long[] before = c < inputHistogram.Length ? inputHistogram[c] : new long[256];
			long[] after = new long[256];
			byte[] lut = Luts[c];
			for (int i = 0; i < 256; i++)
				after[lut[i]] += before[i];
			output[c] = after;
		}
		return output;
	}

	private void ApplyStraight (ref byte r, ref byte g, ref byte b, ref byte a)
	{
		switch (Mode) {
			case ChannelMode.L: {
					byte luma = ColorSpaceConverter.GetLuminosity (r, g, b);
					byte newLuma = Luts[0][luma];
					int diff = newLuma - luma;
					if (diff != 0) {
						r = ColorSpaceConverter.ClampToByte (r + diff);
						g = ColorSpaceConverter.ClampToByte (g + diff);
						b = ColorSpaceConverter.ClampToByte (b + diff);
					}
					break;
				}

			case ChannelMode.Rgb:
				r = Luts[0][r];
				g = Luts[1][g];
				b = Luts[2][b];
				break;

			case ChannelMode.A:
				a = Luts[0][a];
				break;

			case ChannelMode.Cmyk: {
					ColorSpaceConverter.RgbToCmyk (r, g, b, out byte c, out byte m, out byte y, out byte k);
					byte nc = Luts[0][c];
					byte nm = Luts[1][m];
					byte ny = Luts[2][y];
					byte nk = Luts[3][k];
					if (nc != c || nm != m || ny != y || nk != k)
						ColorSpaceConverter.CmykToRgb (nc, nm, ny, nk, out r, out g, out b);
					break;
				}

			case ChannelMode.Hsv: {
					ColorSpaceConverter.RgbToHsv (r, g, b, out byte h, out byte s, out byte v);
					byte nh = Luts[0][h];
					byte ns = Luts[1][s];
					byte nv = Luts[2][v];
					if (nv == 0) {
						r = g = b = 0;
					} else if (nh == h && ns == s) {
						if (nv != v && v > 0) {
							r = ColorSpaceConverter.ClampToByte ((r * nv + (v >> 1)) / v);
							g = ColorSpaceConverter.ClampToByte ((g * nv + (v >> 1)) / v);
							b = ColorSpaceConverter.ClampToByte ((b * nv + (v >> 1)) / v);
						}
					} else {
						ColorSpaceConverter.HsvToRgb (nh, ns, nv, out r, out g, out b);
					}
					break;
				}

			case ChannelMode.Hsl: {
					ColorSpaceConverter.RgbToHsl (r, g, b, out byte h, out byte s, out byte l);
					byte nh = Luts[0][h];
					byte ns = Luts[1][s];
					byte nl = Luts[2][l];
					if (nh != h || ns != s || nl != l)
						ColorSpaceConverter.HslToRgb (nh, ns, nl, out r, out g, out b);
					break;
				}

			case ChannelMode.Lab: {
					ColorSpaceConverter.RgbToLab (r, g, b, out byte ll, out byte la, out byte lb);
					byte nll = Luts[0][ll];
					byte nla = Luts[1][la];
					byte nlb = Luts[2][lb];
					if (nll != ll || nla != la || nlb != lb)
						ColorSpaceConverter.LabToRgb (nll, nla, nlb, out r, out g, out b);
					break;
				}

			case ChannelMode.Oklab: {
					ColorSpaceConverter.RgbToOklab (r, g, b, out byte ol, out byte oa, out byte ob);
					byte nol = Luts[0][ol];
					byte noa = Luts[1][oa];
					byte nob = Luts[2][ob];
					if (nol != ol || noa != oa || nob != ob)
						ColorSpaceConverter.OklabToRgb (nol, noa, nob, out r, out g, out b);
					break;
				}

			case ChannelMode.Advanced: {
					byte inVal = ColorSpaceConverter.ExtractChannel (r, g, b, a, AdvancedIn);
					byte mapped = Luts[0][inVal];
					byte outVal = ComputeAdvancedOutput (r, g, b, a, mapped);
					ColorSpaceConverter.InjectChannel (ref r, ref g, ref b, ref a, AdvancedOut, outVal);
					break;
				}

			default:
				throw new ArgumentOutOfRangeException ();
		}
	}

	private byte ComputeAdvancedOutput (byte r, byte g, byte b, byte a, byte mapped)
	{
		if (AdvancedBlend == AdvancedBlendMode.Replace)
			return mapped;

		byte cur = ColorSpaceConverter.ExtractChannel (r, g, b, a, AdvancedOut);

		if (AdvancedBlend == AdvancedBlendMode.Offset) {
			int delta = mapped - 128;
			if (ChannelMetadata.IsCyclicHue (AdvancedOut)) {
				int wrapped = ((cur + delta) % 256 + 256) % 256;
				return (byte) wrapped;
			}
			return ColorSpaceConverter.ClampToByte (cur + delta);
		}

		// Scale: y=128 is 1.0x neutral
		double factor = mapped / 128.0;
		if (ChannelMetadata.IsSignedNeutral128 (AdvancedOut))
			return ColorSpaceConverter.ClampToByte (128.0 + (cur - 128.0) * factor);

		return ColorSpaceConverter.ClampToByte (cur * factor);
	}
}
