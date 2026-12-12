using System;
using System.Collections.Generic;

namespace Pinta.Effects.CurvesPlus.Core;

public readonly record struct RgbColorD (double R, double G, double B);

public static class ChannelMetadata
{
	public static readonly ChannelMode[] AllModes =
	[
		ChannelMode.L,
		ChannelMode.Rgb,
		ChannelMode.Hsv,
		ChannelMode.Hsl,
		ChannelMode.Cmyk,
		ChannelMode.Lab,
		ChannelMode.Oklab,
		ChannelMode.A,
		ChannelMode.Advanced,
	];

	public static readonly Channel[] AllChannels =
	[
		Channel.L,
		Channel.R,
		Channel.G,
		Channel.B,
		Channel.H,
		Channel.S,
		Channel.V,
		Channel.HslH,
		Channel.HslS,
		Channel.HslL,
		Channel.C,
		Channel.M,
		Channel.Y,
		Channel.K,
		Channel.LabL,
		Channel.LabA,
		Channel.LabB,
		Channel.OklabL,
		Channel.OklabA,
		Channel.OklabB,
		Channel.A,
	];

	private static readonly Channel[] ModeL = [Channel.L];
	private static readonly Channel[] ModeRgb = [Channel.R, Channel.G, Channel.B];
	private static readonly Channel[] ModeHsv = [Channel.H, Channel.S, Channel.V];
	private static readonly Channel[] ModeHsl = [Channel.HslH, Channel.HslS, Channel.HslL];
	private static readonly Channel[] ModeCmyk = [Channel.C, Channel.M, Channel.Y, Channel.K];
	private static readonly Channel[] ModeLab = [Channel.LabL, Channel.LabA, Channel.LabB];
	private static readonly Channel[] ModeOklab = [Channel.OklabL, Channel.OklabA, Channel.OklabB];
	private static readonly Channel[] ModeA = [Channel.A];

	public static IReadOnlyList<Channel> GetChannels (ChannelMode mode, Channel advancedIn = Channel.L) => mode switch {
		ChannelMode.L => ModeL,
		ChannelMode.Rgb => ModeRgb,
		ChannelMode.Hsv => ModeHsv,
		ChannelMode.Hsl => ModeHsl,
		ChannelMode.Cmyk => ModeCmyk,
		ChannelMode.Lab => ModeLab,
		ChannelMode.Oklab => ModeOklab,
		ChannelMode.A => ModeA,
		ChannelMode.Advanced => [advancedIn],
		_ => throw new ArgumentOutOfRangeException (nameof (mode), mode, null),
	};

	public static int GetChannelCount (ChannelMode mode) => mode switch {
		ChannelMode.L => 1,
		ChannelMode.Rgb => 3,
		ChannelMode.Hsv => 3,
		ChannelMode.Hsl => 3,
		ChannelMode.Cmyk => 4,
		ChannelMode.Lab => 3,
		ChannelMode.Oklab => 3,
		ChannelMode.A => 1,
		ChannelMode.Advanced => 1,
		_ => throw new ArgumentOutOfRangeException (nameof (mode), mode, null),
	};

	public static string GetModeDisplayName (ChannelMode mode) => mode switch {
		ChannelMode.L => "Luminosity",
		ChannelMode.Rgb => "RGB",
		ChannelMode.Hsv => "HSV",
		ChannelMode.Hsl => "HSL",
		ChannelMode.Cmyk => "CMYK",
		ChannelMode.Lab => "CIELAB (L*a*b*)",
		ChannelMode.Oklab => "Oklab",
		ChannelMode.A => "Alpha",
		ChannelMode.Advanced => "Advanced",
		_ => mode.ToString (),
	};

	public static string GetChannelDisplayName (Channel channel) => channel switch {
		Channel.A => "Alpha",
		Channel.R => "Red",
		Channel.G => "Green",
		Channel.B => "Blue",
		Channel.C => "Cyan",
		Channel.M => "Magenta",
		Channel.Y => "Yellow",
		Channel.K => "Key (Black)",
		Channel.H => "HSV Hue",
		Channel.S => "HSV Saturation",
		Channel.V => "HSV Value",
		Channel.L => "Luminosity",
		Channel.HslH => "HSL Hue",
		Channel.HslS => "HSL Saturation",
		Channel.HslL => "HSL Lightness",
		Channel.LabL => "CIELAB L*",
		Channel.LabA => "CIELAB a*",
		Channel.LabB => "CIELAB b*",
		Channel.OklabL => "Oklab L",
		Channel.OklabA => "Oklab a",
		Channel.OklabB => "Oklab b",
		_ => channel.ToString (),
	};

	public static string GetChannelShortName (Channel channel) => channel switch {
		Channel.A => "Alpha",
		Channel.R => "Red",
		Channel.G => "Green",
		Channel.B => "Blue",
		Channel.C => "Cyan",
		Channel.M => "Magenta",
		Channel.Y => "Yellow",
		Channel.K => "Black",
		Channel.H => "Hue",
		Channel.S => "Saturation",
		Channel.V => "Value",
		Channel.L => "Luminosity",
		Channel.HslH => "Hue",
		Channel.HslS => "Saturation",
		Channel.HslL => "Lightness",
		Channel.LabL => "L*",
		Channel.LabA => "a*",
		Channel.LabB => "b*",
		Channel.OklabL => "L",
		Channel.OklabA => "a",
		Channel.OklabB => "b",
		_ => channel.ToString (),
	};

	public static bool IsCyclicHue (Channel channel)
		=> channel is Channel.H or Channel.HslH;

	public static bool IsSignedNeutral128 (Channel channel)
		=> channel is Channel.LabA or Channel.LabB or Channel.OklabA or Channel.OklabB;

	public static RgbColorD GetStrokeRgb (Channel channel, bool darkMode) => channel switch {
		Channel.R => new (0.90, 0.20, 0.20),
		Channel.G => new (0.14, 0.74, 0.24),
		Channel.B => darkMode ? new (0.34, 0.62, 1.00) : new (0.16, 0.40, 0.92),
		Channel.C => new (0.00, 0.76, 0.88),
		Channel.M => new (0.88, 0.22, 0.78),
		Channel.Y => darkMode ? new (0.96, 0.82, 0.14) : new (0.80, 0.64, 0.00),
		Channel.H or Channel.HslH => new (0.94, 0.50, 0.14),
		Channel.S or Channel.HslS => new (0.92, 0.50, 0.14),
		Channel.LabA or Channel.OklabA => new (0.90, 0.24, 0.52),
		Channel.LabB or Channel.OklabB => darkMode ? new (0.36, 0.70, 0.98) : new (0.16, 0.50, 0.88),
		_ => darkMode ? new (0.90, 0.90, 0.93) : new (0.14, 0.14, 0.18),
	};

	public static RgbColorD GetAxisGradientColor (Channel channel, double t)
	{
		t = Math.Clamp (t, 0.0, 1.0);
		return channel switch {
			Channel.R => new (t, 0.0, 0.0),
			Channel.G => new (0.0, t, 0.0),
			Channel.B => new (0.0, 0.0, t),
			Channel.C => new (1.0 - t, 1.0, 1.0),
			Channel.M => new (1.0, 1.0 - t, 1.0),
			Channel.Y => new (1.0, 1.0, 1.0 - t),
			Channel.K => new (1.0 - t, 1.0 - t, 1.0 - t),
			Channel.H or Channel.HslH => HueToRgb (t),
			Channel.S or Channel.HslS => new (0.48 + 0.52 * t, 0.48 * (1.0 - 0.65 * t), 0.48 * (1.0 - 0.85 * t)),
			Channel.LabA or Channel.OklabA => t < 0.5
				? LerpRgb (new (0.04, 0.70, 0.36), new (0.55, 0.55, 0.55), t * 2.0)
				: LerpRgb (new (0.55, 0.55, 0.55), new (0.90, 0.16, 0.52), (t - 0.5) * 2.0),
			Channel.LabB or Channel.OklabB => t < 0.5
				? LerpRgb (new (0.16, 0.40, 0.92), new (0.55, 0.55, 0.55), t * 2.0)
				: LerpRgb (new (0.55, 0.55, 0.55), new (0.95, 0.84, 0.12), (t - 0.5) * 2.0),
			_ => new (t, t, t),
		};
	}

	private static RgbColorD LerpRgb (RgbColorD a, RgbColorD b, double t)
		=> new (
			a.R + (b.R - a.R) * t,
			a.G + (b.G - a.G) * t,
			a.B + (b.B - a.B) * t);

	public static RgbColorD HueToRgb (double hueNormalized)
	{
		double h = ((hueNormalized % 1.0) + 1.0) % 1.0 * 6.0;
		int sector = (int) Math.Floor (h);
		double f = h - sector;
		return sector switch {
			0 => new (1.0, f, 0.0),
			1 => new (1.0 - f, 1.0, 0.0),
			2 => new (0.0, 1.0, f),
			3 => new (0.0, 1.0 - f, 1.0),
			4 => new (f, 0.0, 1.0),
			_ => new (1.0, 0.0, 1.0 - f),
		};
	}
}
