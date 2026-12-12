using System;
using System.Runtime.CompilerServices;
using Pinta.Core;

namespace Pinta.Effects.CurvesPlus.Core;

public static class ColorSpaceConverter
{
	private static readonly double[] SrgbToLinearLut = BuildSrgbToLinearLut ();

	private static double[] BuildSrgbToLinearLut ()
	{
		double[] lut = new double[256];
		for (int i = 0; i < 256; i++) {
			double v = i / 255.0;
			lut[i] = v <= 0.04045
				? v / 12.92
				: Math.Pow ((v + 0.055) / 1.055, 2.4);
		}
		return lut;
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static byte ClampToByte (int value)
		=> (byte) Math.Clamp (value, 0, 255);

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static byte ClampToByte (double value)
		=> double.IsNaN (value) ? (byte) 0 : (byte) Math.Clamp ((int) Math.Round (value), 0, 255);

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static byte LinearToSrgbByte (double linear)
	{
		double c = Math.Clamp (linear, 0.0, 1.0);
		double s = c <= 0.0031308
			? c * 12.92
			: 1.055 * Math.Pow (c, 1.0 / 2.4) - 0.055;
		return ClampToByte (s * 255.0);
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static void Unpremultiply (in ColorBgra c, out byte r, out byte g, out byte b, out byte a)
	{
		a = c.A;
		if (a == 255) {
			r = c.R;
			g = c.G;
			b = c.B;
			return;
		}
		if (a == 0) {
			r = 0;
			g = 0;
			b = 0;
			return;
		}

		int half = a >> 1;
		r = ClampToByte ((c.R * 255 + half) / a);
		g = ClampToByte ((c.G * 255 + half) / a);
		b = ClampToByte ((c.B * 255 + half) / a);
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static ColorBgra Premultiply (byte r, byte g, byte b, byte a)
	{
		if (a == 255)
			return ColorBgra.FromBgra (b, g, r, 255);
		if (a == 0)
			return ColorBgra.FromBgra (0, 0, 0, 0);

		return ColorBgra.FromBgra (
			(byte) ((b * a + 127) / 255),
			(byte) ((g * a + 127) / 255),
			(byte) ((r * a + 127) / 255),
			a);
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static byte GetLuminosity (byte r, byte g, byte b)
		=> (byte) ((7471 * b + 38470 * g + 19595 * r) >> 16);

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static void RgbToCmyk (byte r, byte g, byte b, out byte c, out byte m, out byte y, out byte k)
	{
		int c0 = 255 - r;
		int m0 = 255 - g;
		int y0 = 255 - b;
		int k0 = Math.Min (Math.Min (c0, m0), y0);
		c = (byte) (c0 - k0);
		m = (byte) (m0 - k0);
		y = (byte) (y0 - k0);
		k = (byte) k0;
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	public static void CmykToRgb (byte c, byte m, byte y, byte k, out byte r, out byte g, out byte b)
	{
		r = (byte) (255 - ClampToByte (c + k));
		g = (byte) (255 - ClampToByte (m + k));
		b = (byte) (255 - ClampToByte (y + k));
	}

	public static void RgbToHsv (byte r, byte g, byte b, out byte h, out byte s, out byte v)
	{
		int max = Math.Max (r, Math.Max (g, b));
		int min = Math.Min (r, Math.Min (g, b));
		int delta = max - min;

		v = (byte) max;

		if (max == 0 || delta == 0) {
			h = 0;
			s = 0;
			return;
		}

		s = ClampToByte ((255.0 * delta) / max);

		double hue6;
		if (r == max)
			hue6 = (double) (g - b) / delta;
		else if (g == max)
			hue6 = 2.0 + (double) (b - r) / delta;
		else
			hue6 = 4.0 + (double) (r - g) / delta;

		if (hue6 < 0.0)
			hue6 += 6.0;

		h = ClampToByte ((hue6 * 255.0) / 6.0);
	}

	public static void HsvToRgb (byte h, byte s, byte v, out byte r, out byte g, out byte b)
	{
		if (v == 0) {
			r = g = b = 0;
			return;
		}

		if (s == 0) {
			r = g = b = v;
			return;
		}

		double hf = (h / 255.0) * 6.0;
		if (hf >= 6.0)
			hf = 0.0;

		int sector = (int) Math.Floor (hf);
		double f = hf - sector;
		double sv = s / 255.0;
		double vv = v;

		byte p = ClampToByte (vv * (1.0 - sv));
		byte q = ClampToByte (vv * (1.0 - sv * f));
		byte t = ClampToByte (vv * (1.0 - sv * (1.0 - f)));

		switch (sector) {
			case 0:
				r = v;
				g = t;
				b = p;
				break;
			case 1:
				r = q;
				g = v;
				b = p;
				break;
			case 2:
				r = p;
				g = v;
				b = t;
				break;
			case 3:
				r = p;
				g = q;
				b = v;
				break;
			case 4:
				r = t;
				g = p;
				b = v;
				break;
			default:
				r = v;
				g = p;
				b = q;
				break;
		}
	}

	public static void RgbToHsl (byte r, byte g, byte b, out byte h, out byte s, out byte l)
	{
		double rf = r / 255.0;
		double gf = g / 255.0;
		double bf = b / 255.0;

		double max = Math.Max (rf, Math.Max (gf, bf));
		double min = Math.Min (rf, Math.Min (gf, bf));
		double d = max - min;
		double lf = 0.5 * (max + min);

		l = ClampToByte (lf * 255.0);

		if (d <= 1e-12) {
			h = 0;
			s = 0;
			return;
		}

		double sf = lf > 0.5
			? d / (2.0 - max - min)
			: d / (max + min);

		double hue6;
		if (rf == max)
			hue6 = (gf - bf) / d;
		else if (gf == max)
			hue6 = 2.0 + (bf - rf) / d;
		else
			hue6 = 4.0 + (rf - gf) / d;

		if (hue6 < 0.0)
			hue6 += 6.0;

		h = ClampToByte ((hue6 * 255.0) / 6.0);
		s = ClampToByte (sf * 255.0);
	}

	public static void HslToRgb (byte h, byte s, byte l, out byte r, out byte g, out byte b)
	{
		if (s == 0) {
			r = g = b = l;
			return;
		}

		double lf = l / 255.0;
		double sf = s / 255.0;
		double q = lf < 0.5 ? lf * (1.0 + sf) : lf + sf - lf * sf;
		double p = 2.0 * lf - q;
		double hk = h / 255.0;

		r = ClampToByte (HueToChannel (p, q, hk + 1.0 / 3.0) * 255.0);
		g = ClampToByte (HueToChannel (p, q, hk) * 255.0);
		b = ClampToByte (HueToChannel (p, q, hk - 1.0 / 3.0) * 255.0);
	}

	private static double HueToChannel (double p, double q, double t)
	{
		if (t < 0.0) t += 1.0;
		if (t > 1.0) t -= 1.0;
		if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
		if (t < 0.5) return q;
		if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
		return p;
	}

	public static void RgbToLab (byte r, byte g, byte b, out byte lByte, out byte aByte, out byte bByte)
	{
		double lr = SrgbToLinearLut[r];
		double lg = SrgbToLinearLut[g];
		double lb = SrgbToLinearLut[b];

		double x = (0.4124564 * lr + 0.3575761 * lg + 0.1804375 * lb) / 0.95047;
		double y = (0.2126729 * lr + 0.7151522 * lg + 0.0721750 * lb) / 1.00000;
		double z = (0.0193339 * lr + 0.1191920 * lg + 0.9503041 * lb) / 1.08883;

		double fx = LabF (x);
		double fy = LabF (y);
		double fz = LabF (z);

		double l = 116.0 * fy - 16.0;
		double a = 500.0 * (fx - fy);
		double bVal = 200.0 * (fy - fz);

		lByte = ClampToByte (l * 255.0 / 100.0);
		aByte = ClampToByte (a + 128.0);
		bByte = ClampToByte (bVal + 128.0);
	}

	public static void LabToRgb (byte lByte, byte aByte, byte bByte, out byte r, out byte g, out byte b)
	{
		double l = lByte * 100.0 / 255.0;
		double a = aByte - 128.0;
		double bVal = bByte - 128.0;

		double fy = (l + 16.0) / 116.0;
		double fx = a / 500.0 + fy;
		double fz = fy - bVal / 200.0;

		double x = 0.95047 * LabInvF (fx);
		double y = 1.00000 * LabInvF (fy);
		double z = 1.08883 * LabInvF (fz);

		double lr = 3.2404542 * x - 1.5371385 * y - 0.4985314 * z;
		double lg = -0.9692660 * x + 1.8760108 * y + 0.0415560 * z;
		double lb = 0.0556434 * x - 0.2040259 * y + 1.0572252 * z;

		r = LinearToSrgbByte (lr);
		g = LinearToSrgbByte (lg);
		b = LinearToSrgbByte (lb);
	}

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	private static double LabF (double t)
		=> t > 0.008856451679035631
			? Math.Cbrt (t)
			: 7.787037037037037 * t + 16.0 / 116.0;

	[MethodImpl (MethodImplOptions.AggressiveInlining)]
	private static double LabInvF (double t)
	{
		const double delta = 6.0 / 29.0;
		return t > delta
			? t * t * t
			: 3.0 * delta * delta * (t - 4.0 / 29.0);
	}

	public static void RgbToOklab (byte r, byte g, byte b, out byte lByte, out byte aByte, out byte bByte)
	{
		double lr = SrgbToLinearLut[r];
		double lg = SrgbToLinearLut[g];
		double lb = SrgbToLinearLut[b];

		double l = 0.4122214708 * lr + 0.5363325363 * lg + 0.0514459929 * lb;
		double m = 0.2119034982 * lr + 0.6806995451 * lg + 0.1073969566 * lb;
		double s = 0.0883024619 * lr + 0.2817188376 * lg + 0.6299787005 * lb;

		double l_ = Math.Cbrt (l);
		double m_ = Math.Cbrt (m);
		double s_ = Math.Cbrt (s);

		double okl = 0.2104542553 * l_ + 0.7936177850 * m_ - 0.0040720468 * s_;
		double oka = 1.9779984951 * l_ - 2.4285922050 * m_ + 0.4505937099 * s_;
		double okb = 0.0259040371 * l_ + 0.7827717662 * m_ - 0.8086757660 * s_;

		lByte = ClampToByte (okl * 255.0);
		aByte = ClampToByte (128.0 + (oka / 0.4) * 127.0);
		bByte = ClampToByte (128.0 + (okb / 0.4) * 127.0);
	}

	public static void OklabToRgb (byte lByte, byte aByte, byte bByte, out byte r, out byte g, out byte b)
	{
		double okl = lByte / 255.0;
		double oka = ((aByte - 128.0) / 127.0) * 0.4;
		double okb = ((bByte - 128.0) / 127.0) * 0.4;

		double l_ = okl + 0.3963377774 * oka + 0.2158037573 * okb;
		double m_ = okl - 0.1055613458 * oka - 0.0638541728 * okb;
		double s_ = okl - 0.0894841775 * oka - 1.2914855480 * okb;

		double l = l_ * l_ * l_;
		double m = m_ * m_ * m_;
		double s = s_ * s_ * s_;

		double lr = +4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
		double lg = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
		double lb = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;

		r = LinearToSrgbByte (lr);
		g = LinearToSrgbByte (lg);
		b = LinearToSrgbByte (lb);
	}

	public static byte ExtractChannel (byte r, byte g, byte b, byte a, Channel channel)
	{
		switch (channel) {
			case Channel.A: return a;
			case Channel.R: return r;
			case Channel.G: return g;
			case Channel.B: return b;
			case Channel.L: return GetLuminosity (r, g, b);
			case Channel.C: {
					RgbToCmyk (r, g, b, out byte c, out _, out _, out _);
					return c;
				}
			case Channel.M: {
					RgbToCmyk (r, g, b, out _, out byte m, out _, out _);
					return m;
				}
			case Channel.Y: {
					RgbToCmyk (r, g, b, out _, out _, out byte y, out _);
					return y;
				}
			case Channel.K: {
					RgbToCmyk (r, g, b, out _, out _, out _, out byte k);
					return k;
				}
			case Channel.H: {
					RgbToHsv (r, g, b, out byte h, out _, out _);
					return h;
				}
			case Channel.S: {
					RgbToHsv (r, g, b, out _, out byte s, out _);
					return s;
				}
			case Channel.V: return Math.Max (r, Math.Max (g, b));
			case Channel.HslH: {
					RgbToHsl (r, g, b, out byte h, out _, out _);
					return h;
				}
			case Channel.HslS: {
					RgbToHsl (r, g, b, out _, out byte s, out _);
					return s;
				}
			case Channel.HslL: {
					RgbToHsl (r, g, b, out _, out _, out byte l);
					return l;
				}
			case Channel.LabL: {
					RgbToLab (r, g, b, out byte ll, out _, out _);
					return ll;
				}
			case Channel.LabA: {
					RgbToLab (r, g, b, out _, out byte la, out _);
					return la;
				}
			case Channel.LabB: {
					RgbToLab (r, g, b, out _, out _, out byte lb);
					return lb;
				}
			case Channel.OklabL: {
					RgbToOklab (r, g, b, out byte ol, out _, out _);
					return ol;
				}
			case Channel.OklabA: {
					RgbToOklab (r, g, b, out _, out byte oa, out _);
					return oa;
				}
			case Channel.OklabB: {
					RgbToOklab (r, g, b, out _, out _, out byte ob);
					return ob;
				}
			default:
				throw new ArgumentOutOfRangeException (nameof (channel), channel, null);
		}
	}

	public static void InjectChannel (ref byte r, ref byte g, ref byte b, ref byte a, Channel channel, byte value)
	{
		switch (channel) {
			case Channel.A:
				a = value;
				break;
			case Channel.R:
				r = value;
				break;
			case Channel.G:
				g = value;
				break;
			case Channel.B:
				b = value;
				break;
			case Channel.L: {
					byte oldL = GetLuminosity (r, g, b);
					int diff = value - oldL;
					r = ClampToByte (r + diff);
					g = ClampToByte (g + diff);
					b = ClampToByte (b + diff);
					break;
				}
			case Channel.C: {
					RgbToCmyk (r, g, b, out _, out byte m, out byte y, out byte k);
					CmykToRgb (value, m, y, k, out r, out g, out b);
					break;
				}
			case Channel.M: {
					RgbToCmyk (r, g, b, out byte c, out _, out byte y, out byte k);
					CmykToRgb (c, value, y, k, out r, out g, out b);
					break;
				}
			case Channel.Y: {
					RgbToCmyk (r, g, b, out byte c, out byte m, out _, out byte k);
					CmykToRgb (c, m, value, k, out r, out g, out b);
					break;
				}
			case Channel.K: {
					RgbToCmyk (r, g, b, out byte c, out byte m, out byte y, out _);
					CmykToRgb (c, m, y, value, out r, out g, out b);
					break;
				}
			case Channel.H: {
					RgbToHsv (r, g, b, out _, out byte s, out byte v);
					HsvToRgb (value, s, v, out r, out g, out b);
					break;
				}
			case Channel.S: {
					RgbToHsv (r, g, b, out byte h, out _, out byte v);
					HsvToRgb (h, value, v, out r, out g, out b);
					break;
				}
			case Channel.V: {
					RgbToHsv (r, g, b, out byte h, out byte s, out byte oldV);
					if (oldV > 0) {
						r = ClampToByte ((r * value + (oldV >> 1)) / oldV);
						g = ClampToByte ((g * value + (oldV >> 1)) / oldV);
						b = ClampToByte ((b * value + (oldV >> 1)) / oldV);
					} else {
						HsvToRgb (h, s, value, out r, out g, out b);
					}
					break;
				}
			case Channel.HslH: {
					RgbToHsl (r, g, b, out _, out byte s, out byte l);
					HslToRgb (value, s, l, out r, out g, out b);
					break;
				}
			case Channel.HslS: {
					RgbToHsl (r, g, b, out byte h, out _, out byte l);
					HslToRgb (h, value, l, out r, out g, out b);
					break;
				}
			case Channel.HslL: {
					RgbToHsl (r, g, b, out byte h, out byte s, out _);
					HslToRgb (h, s, value, out r, out g, out b);
					break;
				}
			case Channel.LabL: {
					RgbToLab (r, g, b, out _, out byte la, out byte lb);
					LabToRgb (value, la, lb, out r, out g, out b);
					break;
				}
			case Channel.LabA: {
					RgbToLab (r, g, b, out byte ll, out _, out byte lb);
					LabToRgb (ll, value, lb, out r, out g, out b);
					break;
				}
			case Channel.LabB: {
					RgbToLab (r, g, b, out byte ll, out byte la, out _);
					LabToRgb (ll, la, value, out r, out g, out b);
					break;
				}
			case Channel.OklabL: {
					RgbToOklab (r, g, b, out _, out byte oa, out byte ob);
					OklabToRgb (value, oa, ob, out r, out g, out b);
					break;
				}
			case Channel.OklabA: {
					RgbToOklab (r, g, b, out byte ol, out _, out byte ob);
					OklabToRgb (ol, value, ob, out r, out g, out b);
					break;
				}
			case Channel.OklabB: {
					RgbToOklab (r, g, b, out byte ol, out byte oa, out _);
					OklabToRgb (ol, oa, value, out r, out g, out b);
					break;
				}
			default:
				throw new ArgumentOutOfRangeException (nameof (channel), channel, null);
		}
	}
}
