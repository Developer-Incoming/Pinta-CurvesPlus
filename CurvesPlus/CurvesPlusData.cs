using System.Collections.Generic;
using System.Linq;
using Pinta.Core;
using Pinta.Effects.CurvesPlus.Core;
using Pinta.Effects.CurvesPlus.Presets;

namespace Pinta.Effects.CurvesPlus;

public sealed class CurvesPlusData : EffectData
{
	private readonly Dictionary<ChannelMode, SortedList<int, int>[]> curves_by_mode = [];
	private readonly Dictionary<ChannelMode, CurveDrawMode> draw_mode_by_mode = [];

	public ChannelMode Mode { get; set; } = ChannelMode.L;
	public Channel AdvancedIn { get; set; } = Channel.L;
	public Channel AdvancedOut { get; set; } = Channel.A;
	public AdvancedBlendMode AdvancedBlend { get; set; } = AdvancedBlendMode.Replace;

	public CurvesPlusData ()
	{
		curves_by_mode[ChannelMode.L] = CurveEvaluator.CreateDefaultCurves (ChannelMode.L);
		draw_mode_by_mode[ChannelMode.L] = CurveDrawMode.Spline;
	}

	public CurveDrawMode DrawMode {
		get => draw_mode_by_mode.TryGetValue (Mode, out CurveDrawMode dm) ? dm : CurveDrawMode.Spline;
		set => draw_mode_by_mode[Mode] = value;
	}

	public SortedList<int, int>[] ControlPoints {
		get => GetOrCreateControlPoints (Mode);
		set => curves_by_mode[Mode] = value;
	}

	public SortedList<int, int>[] GetOrCreateControlPoints (ChannelMode mode)
	{
		if (!curves_by_mode.TryGetValue (mode, out SortedList<int, int>[]? list)
			|| list.Length != ChannelMetadata.GetChannelCount (mode)) {
			list = CurveEvaluator.CreateDefaultCurves (mode, AdvancedBlend);
			curves_by_mode[mode] = list;
		}
		return list;
	}

	public void ResetMode (ChannelMode mode)
	{
		curves_by_mode[mode] = CurveEvaluator.CreateDefaultCurves (mode, AdvancedBlend);
		if (!draw_mode_by_mode.ContainsKey (mode))
			draw_mode_by_mode[mode] = CurveDrawMode.Spline;
	}

	public CurvesPlusPixelOp BuildPixelOp ()
		=> new (Mode, ControlPoints, DrawMode, AdvancedIn, AdvancedOut, AdvancedBlend);

	public override bool IsDefault => BuildPixelOp ().IsAllIdentity;

	public CurvesPlusPreset ToPreset (string name = "Custom")
	{
		return new CurvesPlusPreset {
			Name = name,
			Mode = Mode,
			AdvancedIn = AdvancedIn,
			AdvancedOut = AdvancedOut,
			AdvancedBlend = AdvancedBlend,
			DrawMode = DrawMode,
			ControlPoints = [.. ControlPoints.Select (list => new SortedList<int, int> (list))],
		};
	}

	public void ApplyPreset (CurvesPlusPreset preset)
	{
		Mode = preset.Mode;
		AdvancedIn = preset.AdvancedIn;
		AdvancedOut = preset.AdvancedOut;
		AdvancedBlend = preset.AdvancedBlend;
		DrawMode = preset.DrawMode;

		int expected = ChannelMetadata.GetChannelCount (preset.Mode);
		SortedList<int, int>[] cloned = new SortedList<int, int>[expected];
		SortedList<int, int>[] defaults = CurveEvaluator.CreateDefaultCurves (preset.Mode, preset.AdvancedBlend);
		for (int i = 0; i < expected; i++) {
			cloned[i] = i < preset.ControlPoints.Length
				? new SortedList<int, int> (preset.ControlPoints[i])
				: defaults[i];
		}
		curves_by_mode[preset.Mode] = cloned;
	}

	public void RestoreFrom (CurvesPlusData snapshot)
	{
		Mode = snapshot.Mode;
		AdvancedIn = snapshot.AdvancedIn;
		AdvancedOut = snapshot.AdvancedOut;
		AdvancedBlend = snapshot.AdvancedBlend;

		curves_by_mode.Clear ();
		foreach (var kvp in snapshot.curves_by_mode)
			curves_by_mode[kvp.Key] = [.. kvp.Value.Select (list => new SortedList<int, int> (list))];

		draw_mode_by_mode.Clear ();
		foreach (var kvp in snapshot.draw_mode_by_mode)
			draw_mode_by_mode[kvp.Key] = kvp.Value;
	}

	public override CurvesPlusData Clone ()
	{
		CurvesPlusData copy = new () {
			Mode = Mode,
			AdvancedIn = AdvancedIn,
			AdvancedOut = AdvancedOut,
			AdvancedBlend = AdvancedBlend,
		};

		copy.curves_by_mode.Clear ();
		foreach (var kvp in curves_by_mode) {
			copy.curves_by_mode[kvp.Key] = [.. kvp.Value.Select (list => new SortedList<int, int> (list))];
		}

		copy.draw_mode_by_mode.Clear ();
		foreach (var kvp in draw_mode_by_mode) {
			copy.draw_mode_by_mode[kvp.Key] = kvp.Value;
		}

		return copy;
	}
}
