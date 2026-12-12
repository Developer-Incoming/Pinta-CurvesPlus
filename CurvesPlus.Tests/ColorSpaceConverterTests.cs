using System;
using Pinta.Core;
using Pinta.Effects.CurvesPlus.Core;
using Xunit;

namespace Pinta.Effects.CurvesPlus.Tests;

public sealed class ColorSpaceConverterTests
{
	[Fact]
	public void Premultiply_And_Unpremultiply_Preserve_Opaque_And_Transparent_Invariants ()
	{
		ColorBgra opaque = ColorSpaceConverter.Premultiply (120, 45, 210, 255);
		Assert.Equal (120, opaque.R);
		Assert.Equal (45, opaque.G);
		Assert.Equal (210, opaque.B);
		Assert.Equal (255, opaque.A);

		ColorSpaceConverter.Unpremultiply (opaque, out byte r, out byte g, out byte b, out byte a);
		Assert.Equal ((120, 45, 210, 255), (r, g, b, a));

		ColorBgra zero = ColorSpaceConverter.Premultiply (255, 128, 64, 0);
		Assert.Equal (0u, zero.BGRA);
		ColorSpaceConverter.Unpremultiply (zero, out r, out g, out b, out a);
		Assert.Equal ((0, 0, 0, 0), (r, g, b, a));
	}

	[Theory]
	[InlineData (255, 128, 64, 1)]
	[InlineData (255, 128, 64, 64)]
	[InlineData (200, 100, 50, 128)]
	[InlineData (255, 255, 255, 200)]
	public void Premultiply_Always_Maintains_Cairo_Invariant_And_Near_RoundTrip (byte r0, byte g0, byte b0, byte a0)
	{
		ColorBgra prem = ColorSpaceConverter.Premultiply (r0, g0, b0, a0);
		Assert.True (prem.R <= prem.A);
		Assert.True (prem.G <= prem.A);
		Assert.True (prem.B <= prem.A);

		ColorSpaceConverter.Unpremultiply (prem, out byte r1, out byte g1, out byte b1, out byte a1);
		Assert.Equal (a0, a1);

		int maxQuantError = (int) Math.Ceiling (255.0 / a0) + 1;
		Assert.InRange (Math.Abs (r1 - r0), 0, maxQuantError);
		Assert.InRange (Math.Abs (g1 - g0), 0, maxQuantError);
		Assert.InRange (Math.Abs (b1 - b0), 0, maxQuantError);
	}

	[Theory]
	[InlineData (0, 0, 0)]
	[InlineData (255, 255, 255)]
	[InlineData (255, 0, 0)]
	[InlineData (0, 255, 0)]
	[InlineData (0, 0, 255)]
	[InlineData (255, 255, 0)]
	[InlineData (0, 255, 255)]
	[InlineData (255, 0, 255)]
	[InlineData (64, 152, 212)]
	[InlineData (185, 92, 47)]
	public void All_Color_Spaces_RoundTrip_Within_Byte_Quantization (byte r0, byte g0, byte b0)
	{
		ColorSpaceConverter.RgbToCmyk (r0, g0, b0, out byte c, out byte m, out byte y, out byte k);
		ColorSpaceConverter.CmykToRgb (c, m, y, k, out byte rc, out byte gc, out byte bc);
		Assert.Equal ((r0, g0, b0), (rc, gc, bc));

		ColorSpaceConverter.RgbToHsv (r0, g0, b0, out byte h1, out byte s1, out byte v1);
		ColorSpaceConverter.HsvToRgb (h1, s1, v1, out byte rh, out byte gh, out byte bh);
		Assert.InRange (Math.Abs (rh - r0), 0, 3);
		Assert.InRange (Math.Abs (gh - g0), 0, 3);
		Assert.InRange (Math.Abs (bh - b0), 0, 3);

		ColorSpaceConverter.RgbToHsl (r0, g0, b0, out byte h2, out byte s2, out byte l2);
		ColorSpaceConverter.HslToRgb (h2, s2, l2, out byte rl, out byte gl, out byte bl);
		Assert.InRange (Math.Abs (rl - r0), 0, 3);
		Assert.InRange (Math.Abs (gl - g0), 0, 3);
		Assert.InRange (Math.Abs (bl - b0), 0, 3);

		ColorSpaceConverter.RgbToLab (r0, g0, b0, out byte ll, out byte la, out byte lb);
		ColorSpaceConverter.LabToRgb (ll, la, lb, out byte rlab, out byte glab, out byte blab);
		// 8-bit Lab a*/b* quantization (±0.5 Lab) produces ~0.003 linear shift, which maps up to ~9 sRGB steps at the 12.92x black toe.
		Assert.InRange (Math.Abs (rlab - r0), 0, r0 < 16 ? 9 : 3);
		Assert.InRange (Math.Abs (glab - g0), 0, g0 < 16 ? 9 : 3);
		Assert.InRange (Math.Abs (blab - b0), 0, b0 < 16 ? 9 : 3);

		ColorSpaceConverter.RgbToOklab (r0, g0, b0, out byte ol, out byte oa, out byte ob);
		ColorSpaceConverter.OklabToRgb (ol, oa, ob, out byte rok, out byte gok, out byte bok);
		// Same 12.92x sRGB toe amplification on 8-bit quantized Oklab chroma when a channel is near zero.
		Assert.InRange (Math.Abs (rok - r0), 0, r0 < 16 ? 14 : 4);
		Assert.InRange (Math.Abs (gok - g0), 0, g0 < 16 ? 14 : 4);
		Assert.InRange (Math.Abs (bok - b0), 0, b0 < 16 ? 14 : 4);
	}

	[Theory]
	[InlineData (0)]
	[InlineData (64)]
	[InlineData (128)]
	[InlineData (192)]
	[InlineData (255)]
	public void Neutral_Grays_Have_Exact_128_Chroma_In_Lab_And_Oklab (byte gray)
	{
		ColorSpaceConverter.RgbToLab (gray, gray, gray, out _, out byte la, out byte lb);
		Assert.Equal (128, la);
		Assert.Equal (128, lb);

		ColorSpaceConverter.RgbToOklab (gray, gray, gray, out _, out byte oa, out byte ob);
		Assert.Equal (128, oa);
		Assert.Equal (128, ob);
	}
}
