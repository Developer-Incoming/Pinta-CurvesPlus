using System;

namespace Pinta.Effects.CurvesPlus.Core;

public enum ChannelMode
{
	L,
	Rgb,
	Hsv,
	Hsl,
	Cmyk,
	Lab,
	Oklab,
	A,
	Advanced,
}

public enum Channel
{
	A,
	R,
	G,
	B,
	C,
	M,
	Y,
	K,
	H,
	S,
	V,
	L,
	HslH,
	HslS,
	HslL,
	LabL,
	LabA,
	LabB,
	OklabL,
	OklabA,
	OklabB,
}

public enum CurveDrawMode
{
	Spline,
	Linear,
	Pencil,
}

public enum AdvancedBlendMode
{
	Replace,
	Offset,
	Scale,
}

public enum HistogramDisplayMode
{
	OutputAndInput,
	OutputOnly,
	InputOnly,
	Off,
}
