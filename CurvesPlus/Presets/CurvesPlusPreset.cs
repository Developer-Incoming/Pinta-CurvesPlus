using System.Collections.Generic;
using System.Linq;
using Pinta.Effects.CurvesPlus.Core;

namespace Pinta.Effects.CurvesPlus.Presets;

public sealed class CurvesPlusPreset
{
	public string Name { get; set; } = "Default";
	public ChannelMode Mode { get; set; } = ChannelMode.L;
	public Channel AdvancedIn { get; set; } = Channel.A;
	public Channel AdvancedOut { get; set; } = Channel.A;
	public AdvancedBlendMode AdvancedBlend { get; set; } = AdvancedBlendMode.Replace;
	public CurveDrawMode DrawMode { get; set; } = CurveDrawMode.Spline;
	public SortedList<int, int>[] ControlPoints { get; set; } = CurveEvaluator.CreateDefaultCurves (ChannelMode.L);
	public bool IsBuiltIn { get; set; }
	public string? FilePath { get; set; }

	public static CurvesPlusPreset CreateDefault () => new () {
		Name = "Default",
		Mode = ChannelMode.L,
		AdvancedIn = Channel.A,
		AdvancedOut = Channel.A,
		AdvancedBlend = AdvancedBlendMode.Replace,
		DrawMode = CurveDrawMode.Spline,
		ControlPoints = CurveEvaluator.CreateDefaultCurves (ChannelMode.L),
		IsBuiltIn = true,
	};

	public CurvesPlusPreset Clone () => new () {
		Name = Name,
		Mode = Mode,
		AdvancedIn = AdvancedIn,
		AdvancedOut = AdvancedOut,
		AdvancedBlend = AdvancedBlend,
		DrawMode = DrawMode,
		ControlPoints = [.. ControlPoints.Select (list => new SortedList<int, int> (list))],
		IsBuiltIn = IsBuiltIn,
		FilePath = FilePath,
	};
}
