using System;
using System.Threading.Tasks;
using Cairo;
using Pinta.Core;
using Pinta.Effects.CurvesPlus.Core;
using Pinta.Effects.CurvesPlus.Dialogs;

namespace Pinta.Effects.CurvesPlus;

public sealed class CurvesPlusEffect : BaseEffect
{
	private readonly IChromeService chrome;
	private readonly IWorkspaceService workspace;
	private CurvesPlusPixelOp? cached_op;

	public sealed override bool IsTileable => true;

	public override string Icon => Pinta.Resources.Icons.AdjustmentsCurves;

	public override string Name => Translations.GetString ("Curves+");

	public override bool IsConfigurable => true;

	public override string AdjustmentMenuKey => "M";

	public override string AdjustmentMenuKeyModifiers => "<Primary><Alt>";

	public CurvesPlusData Data => (CurvesPlusData) EffectData!;

	public CurvesPlusEffect (IServiceProvider services)
	{
		chrome = services.GetService<IChromeService> ();
		workspace = services.GetService<IWorkspaceService> ();
		EffectData = new CurvesPlusData ();
	}

	public override BaseEffect Clone ()
	{
		CurvesPlusEffect clone = (CurvesPlusEffect) base.Clone ();
		clone.cached_op = null;
		return clone;
	}

	public override async Task<bool> LaunchConfiguration ()
	{
		CurvesPlusData snapshot = Data.Clone ();

		using CurvesPlusDialog dialog = new (chrome, workspace, Data) {
			Title = Name,
			IconName = Icon,
		};

		Gtk.ResponseType response = await dialog.RunAsync ();
		dialog.Destroy ();
		cached_op = null;

		if (response != Gtk.ResponseType.Ok) {
			Data.RestoreFrom (snapshot);
			return false;
		}

		return true;
	}

	public override void Render (ImageSurface src, ImageSurface dest, ReadOnlySpan<RectangleI> rois)
	{
		cached_op ??= Data.BuildPixelOp ();
		cached_op.Apply (dest, src, rois);
	}
}
