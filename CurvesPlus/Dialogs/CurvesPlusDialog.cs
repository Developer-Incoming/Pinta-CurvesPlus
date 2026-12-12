using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Pinta.Core;
using Pinta.Effects.CurvesPlus.Core;
using Pinta.Effects.CurvesPlus.Presets;

namespace Pinta.Effects.CurvesPlus.Dialogs;

public sealed class CurvesPlusDialog : Gtk.Dialog
{
	private readonly PresetManager preset_manager = new ();
	private readonly List<CurvesPlusPreset> presets = [];
	private readonly HistogramSnapshot histogram_snapshot;

	private readonly Gtk.ComboBoxText combo_preset;
	private readonly Gtk.Button btn_save_preset;
	private readonly Gtk.Button btn_delete_preset;
	private readonly Gtk.Button btn_import;
	private readonly Gtk.Button btn_export;

	private readonly Gtk.ComboBoxText combo_mode;
	private readonly Gtk.ToggleButton btn_spline;
	private readonly Gtk.ToggleButton btn_linear;
	private readonly Gtk.ToggleButton btn_pencil;
	private readonly Gtk.Button btn_smooth;

	private readonly Gtk.Box box_advanced;
	private readonly Gtk.ComboBoxText combo_adv_in;
	private readonly Gtk.ComboBoxText combo_adv_out;
	private readonly Gtk.ComboBoxText combo_adv_blend;

	private readonly Gtk.DrawingArea drawing_area;

	private readonly Gtk.Box box_channels;
	private readonly List<Gtk.CheckButton> channel_checks = [];
	private readonly Gtk.ComboBoxText combo_histogram;

	private readonly Gtk.SpinButton spin_x;
	private readonly Gtk.SpinButton spin_y;
	private readonly Gtk.Label label_coords;
	private readonly Gtk.Button btn_reset;

	private bool[] checked_channels = [true, true, true, true];
	private int selected_channel;
	private int? selected_point_key;
	private int? dragging_point_key;
	private readonly HashSet<int> orig_drag_keys = [];
	private PointI? hover_curve_pos;
	private PointI last_pencil_pos;

	private SortedList<int, int>[]? before_pencil_points;
	private bool used_pencil;

	private HistogramDisplayMode histogram_mode = HistogramDisplayMode.OutputAndInput;
	private long[][]? input_histogram;
	private long[][]? output_histogram;
	private bool suppress_events;

	public CurvesPlusData EffectData { get; }

	public CurvesPlusDialog (
		IChromeService chrome,
		IWorkspaceService workspace,
		CurvesPlusData effectData)
	{
		EffectData = effectData;
		histogram_snapshot = workspace.HasOpenDocuments
			? HistogramSnapshot.Capture (workspace.ActiveDocument)
			: HistogramSnapshot.Empty;

		Title = Translations.GetString ("Curves+");
		TransientFor = chrome.MainWindow;
		Modal = true;
		Resizable = true;
		DefaultWidth = 580;
		DefaultHeight = 680;

		const int SPACING = 6;

		// --- Row 1: Presets bar ---
		combo_preset = new Gtk.ComboBoxText { Hexpand = true, Halign = Gtk.Align.Fill };
		combo_preset.OnChanged += HandlePresetComboChanged;

		btn_save_preset = Gtk.Button.NewWithLabel (Translations.GetString ("Save..."));
		btn_save_preset.OnClicked += async (_, _) => await HandleSavePresetClicked ();

		btn_delete_preset = Gtk.Button.NewWithLabel (Translations.GetString ("Delete"));
		btn_delete_preset.OnClicked += (_, _) => HandleDeletePresetClicked ();

		btn_import = Gtk.Button.NewWithLabel (Translations.GetString ("Import..."));
		btn_import.OnClicked += async (_, _) => await HandleImportClicked ();

		btn_export = Gtk.Button.NewWithLabel (Translations.GetString ("Export..."));
		btn_export.OnClicked += async (_, _) => await HandleExportClicked ();

		Gtk.Box rowPresets = GtkExtensions.Box (
			new BoxStyle (Gtk.Orientation.Horizontal, SPACING),
			[
				Gtk.Label.New (Translations.GetString ("Preset:")),
				combo_preset,
				btn_save_preset,
				btn_delete_preset,
				btn_import,
				btn_export,
			]);

		// --- Row 2: Mode & Draw Mode bar ---
		combo_mode = new Gtk.ComboBoxText { Hexpand = true };
		foreach (ChannelMode m in ChannelMetadata.AllModes)
			combo_mode.AppendText (ChannelMetadata.GetModeDisplayName (m));
		combo_mode.OnChanged += HandleModeChanged;

		btn_spline = Gtk.ToggleButton.NewWithLabel (Translations.GetString ("Spline"));
		btn_linear = Gtk.ToggleButton.NewWithLabel (Translations.GetString ("Linear"));
		btn_pencil = Gtk.ToggleButton.NewWithLabel (Translations.GetString ("Pencil"));

		btn_spline.OnToggled += (_, _) => HandleDrawModeToggled (CurveDrawMode.Spline, btn_spline);
		btn_linear.OnToggled += (_, _) => HandleDrawModeToggled (CurveDrawMode.Linear, btn_linear);
		btn_pencil.OnToggled += (_, _) => HandleDrawModeToggled (CurveDrawMode.Pencil, btn_pencil);

		Gtk.Box drawModeGroup = GtkExtensions.Box (
			new BoxStyle (Gtk.Orientation.Horizontal, 0, AdwaitaStyles.Linked),
			[btn_spline, btn_linear, btn_pencil]);

		btn_smooth = Gtk.Button.NewWithLabel (Translations.GetString ("Smooth"));
		btn_smooth.TooltipText = Translations.GetString ("Smooth the freehand pencil curve");
		btn_smooth.OnClicked += (_, _) => HandleSmoothClicked ();

		Gtk.Box rowMode = GtkExtensions.Box (
			new BoxStyle (Gtk.Orientation.Horizontal, SPACING),
			[
				Gtk.Label.New (Translations.GetString ("Mode:")),
				combo_mode,
				drawModeGroup,
				btn_smooth,
			]);

		// --- Row 3: Advanced cross-channel mapping bar ---
		combo_adv_in = new Gtk.ComboBoxText { Hexpand = true };
		combo_adv_out = new Gtk.ComboBoxText { Hexpand = true };
		foreach (Channel ch in ChannelMetadata.AllChannels) {
			string label = ChannelMetadata.GetChannelDisplayName (ch);
			combo_adv_in.AppendText (label);
			combo_adv_out.AppendText (label);
		}
		combo_adv_in.OnChanged += HandleAdvancedChannelChanged;
		combo_adv_out.OnChanged += HandleAdvancedChannelChanged;

		combo_adv_blend = new Gtk.ComboBoxText ();
		combo_adv_blend.AppendText (Translations.GetString ("Replace"));
		combo_adv_blend.AppendText (Translations.GetString ("Offset (y=128)"));
		combo_adv_blend.AppendText (Translations.GetString ("Scale (y=128)"));
		combo_adv_blend.OnChanged += HandleAdvancedBlendChanged;

		box_advanced = GtkExtensions.Box (
			new BoxStyle (Gtk.Orientation.Horizontal, SPACING),
			[
				Gtk.Label.New (Translations.GetString ("In:")),
				combo_adv_in,
				Gtk.Label.New (Translations.GetString ("Out:")),
				combo_adv_out,
				Gtk.Label.New (Translations.GetString ("Blend:")),
				combo_adv_blend,
			]);

		// --- Row 4: Resizable Cairo Curve Graph ---
		drawing_area = new Gtk.DrawingArea {
			WidthRequest = 340,
			HeightRequest = 340,
			Hexpand = true,
			Vexpand = true,
			CanFocus = true,
		};
		drawing_area.SetDrawFunc ((_, context, width, height) => DrawGraph (context, width, height));

		Gtk.EventControllerMotion motionController = Gtk.EventControllerMotion.New ();
		motionController.OnMotion += HandlePointerMotion;
		motionController.OnLeave += (_, _) => HandlePointerLeave ();
		drawing_area.AddController (motionController);

		Gtk.GestureDrag dragController = Gtk.GestureDrag.New ();
		dragController.SetButton (0);
		dragController.OnDragBegin += HandleDragBegin;
		dragController.OnDragUpdate += HandleDragUpdate;
		dragController.OnDragEnd += (_, _) => {
			dragging_point_key = null;
			orig_drag_keys.Clear ();
		};
		drawing_area.AddController (dragController);

		// --- Row 5: Channel checkboxes & Histogram display selector ---
		box_channels = GtkExtensions.Box (new BoxStyle (Gtk.Orientation.Horizontal, SPACING), []);
		box_channels.Hexpand = true;

		combo_histogram = new Gtk.ComboBoxText ();
		combo_histogram.AppendText (Translations.GetString ("Out + In"));
		combo_histogram.AppendText (Translations.GetString ("Output"));
		combo_histogram.AppendText (Translations.GetString ("Input"));
		combo_histogram.AppendText (Translations.GetString ("Off"));
		combo_histogram.Active = 0;
		combo_histogram.OnChanged += (_, _) => {
			histogram_mode = combo_histogram.Active switch {
				0 => HistogramDisplayMode.OutputAndInput,
				1 => HistogramDisplayMode.OutputOnly,
				2 => HistogramDisplayMode.InputOnly,
				_ => HistogramDisplayMode.Off,
			};
			drawing_area.QueueDraw ();
		};

		Gtk.Box rowChannels = GtkExtensions.Box (
			new BoxStyle (Gtk.Orientation.Horizontal, SPACING),
			[
				box_channels,
				Gtk.Label.New (Translations.GetString ("Histogram:")),
				combo_histogram,
			]);

		// --- Row 6: Numeric point inspector, cursor readout & Reset ---
		spin_x = Gtk.SpinButton.NewWithRange (0, 255, 1);
		spin_x.SetActivatesDefaultImmediate (true);
		spin_x.OnValueChanged += (_, _) => HandleSpinPointChanged (isX: true);

		spin_y = Gtk.SpinButton.NewWithRange (0, 255, 1);
		spin_y.SetActivatesDefaultImmediate (true);
		spin_y.OnValueChanged += (_, _) => HandleSpinPointChanged (isX: false);

		label_coords = Gtk.Label.New (string.Empty);
		label_coords.Hexpand = true;
		label_coords.Halign = Gtk.Align.End;
		label_coords.AddCssClass (AdwaitaStyles.DimLabel);

		btn_reset = Gtk.Button.NewWithLabel (Translations.GetString ("Reset"));
		btn_reset.OnClicked += (_, _) => HandleResetClicked ();

		Gtk.Box rowInspector = GtkExtensions.Box (
			new BoxStyle (Gtk.Orientation.Horizontal, SPACING),
			[
				Gtk.Label.New ("X:"),
				spin_x,
				Gtk.Label.New ("Y:"),
				spin_y,
				label_coords,
				btn_reset,
			]);

		Gtk.Label labelTip = Gtk.Label.New (Translations.GetString ("Left-drag to add or move points • Right-click to remove a point (or smooth in Pencil mode)"));
		labelTip.AddCssClass (AdwaitaStyles.DimLabel);
		labelTip.Halign = Gtk.Align.Start;

		Gtk.Box content = this.GetContentAreaBox ();
		content.SetAllMargins (10);
		content.Spacing = SPACING;
		content.AppendMultiple ([
			rowPresets,
			rowMode,
			box_advanced,
			drawing_area,
			rowChannels,
			rowInspector,
			labelTip,
		]);

		this.AddCancelOkButtons ();
		this.SetDefaultResponse (Gtk.ResponseType.Ok);

		ReloadPresetsDropdown (selectName: null);
		SyncAllControlsFromData (recomputeInputHist: true);
	}

	private GraphLayout CurrentLayout
		=> GraphLayout.Compute (Math.Max (1, drawing_area.GetAllocatedWidth ()), Math.Max (1, drawing_area.GetAllocatedHeight ()));

	private void DrawGraph (Cairo.Context g, int width, int height)
	{
		bool darkMode = Adw.StyleManager.GetDefault ().Dark;
		GraphLayout layout = GraphLayout.Compute (width, height);
		CurvesGraphRenderer.Render (
			g,
			layout,
			darkMode,
			EffectData.Mode,
			EffectData.DrawMode,
			EffectData.AdvancedIn,
			EffectData.AdvancedOut,
			EffectData.AdvancedBlend,
			EffectData.ControlPoints,
			checked_channels,
			selected_channel,
			selected_point_key,
			hover_curve_pos,
			histogram_mode,
			input_histogram,
			output_histogram);
	}

	private void SyncAllControlsFromData (bool recomputeInputHist)
	{
		suppress_events = true;
		try {
			int modeIdx = Array.IndexOf (ChannelMetadata.AllModes, EffectData.Mode);
			combo_mode.Active = Math.Max (0, modeIdx);

			CurveDrawMode dm = EffectData.DrawMode;
			btn_spline.Active = dm == CurveDrawMode.Spline;
			btn_linear.Active = dm == CurveDrawMode.Linear;
			btn_pencil.Active = dm == CurveDrawMode.Pencil;
			btn_smooth.Sensitive = dm == CurveDrawMode.Pencil;

			box_advanced.Visible = EffectData.Mode == ChannelMode.Advanced;
			combo_adv_in.Active = Math.Max (0, Array.IndexOf (ChannelMetadata.AllChannels, EffectData.AdvancedIn));
			combo_adv_out.Active = Math.Max (0, Array.IndexOf (ChannelMetadata.AllChannels, EffectData.AdvancedOut));
			combo_adv_blend.Active = EffectData.AdvancedBlend switch {
				AdvancedBlendMode.Replace => 0,
				AdvancedBlendMode.Offset => 1,
				_ => 2,
			};

			RebuildChannelCheckboxes ();
		} finally {
			suppress_events = false;
		}

		if (recomputeInputHist)
			RecomputeInputHistogram ();

		UpdateSelectedPointFallback ();
		SyncSpinButtonsFromSelection ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void RebuildChannelCheckboxes ()
	{
		box_channels.RemoveAll ();
		channel_checks.Clear ();

		IReadOnlyList<Channel> channels = ChannelMetadata.GetChannels (EffectData.Mode, EffectData.AdvancedIn);
		checked_channels = new bool[channels.Count];
		for (int i = 0; i < channels.Count; i++)
			checked_channels[i] = true;

		selected_channel = 0;

		if (channels.Count <= 1) {
			Gtk.Label lbl = Gtk.Label.New (ChannelMetadata.GetChannelDisplayName (channels[0]));
			lbl.Halign = Gtk.Align.Start;
			box_channels.Append (lbl);
			return;
		}

		for (int i = 0; i < channels.Count; i++) {
			int channelIdx = i;
			Gtk.CheckButton chk = Gtk.CheckButton.NewWithLabel (ChannelMetadata.GetChannelShortName (channels[i]));
			chk.Active = true;
			chk.OnToggled += (_, _) => {
				if (suppress_events)
					return;

				if (!chk.Active && checked_channels.Count (static x => x) <= 1) {
					suppress_events = true;
					chk.Active = true;
					suppress_events = false;
					return;
				}

				checked_channels[channelIdx] = chk.Active;
				if (chk.Active) {
					selected_channel = channelIdx;
				} else if (selected_channel == channelIdx) {
					selected_channel = Array.IndexOf (checked_channels, true);
					if (selected_channel < 0)
						selected_channel = 0;
				}

				UpdateSelectedPointFallback ();
				SyncSpinButtonsFromSelection ();
				drawing_area.QueueDraw ();
			};
			channel_checks.Add (chk);
			box_channels.Append (chk);
		}
	}

	private void RecomputeInputHistogram ()
	{
		input_histogram = histogram_snapshot.ComputeInputHistogram (EffectData.Mode, EffectData.AdvancedIn);
	}

	private void UpdateOutputHistogramAndPreview (bool firePreview)
	{
		CurvesPlusPixelOp op = EffectData.BuildPixelOp ();
		if (input_histogram is not null)
			output_histogram = op.TransformHistogram (input_histogram, histogram_snapshot.SamplePixels);
		else
			output_histogram = null;

		drawing_area.QueueDraw ();

		if (firePreview)
			EffectData.FirePropertyChanged (nameof (EffectData.ControlPoints));
	}

	private void MarkCustomPreset ()
	{
		if (suppress_events)
			return;

		suppress_events = true;
		try {
			combo_preset.Active = presets.Count; // "(Custom)"
			btn_delete_preset.Sensitive = false;
		} finally {
			suppress_events = false;
		}
	}

	private void ReloadPresetsDropdown (string? selectName)
	{
		suppress_events = true;
		try {
			presets.Clear ();
			presets.AddRange (preset_manager.LoadAllPresets ());

			combo_preset.RemoveAll ();
			foreach (CurvesPlusPreset p in presets) {
				string label = p.IsBuiltIn ? p.Name : $"{p.Name} ★";
				combo_preset.AppendText (label);
			}
			combo_preset.AppendText (Translations.GetString ("(Custom)"));

			int idx = presets.Count;
			if (!string.IsNullOrEmpty (selectName)) {
				int found = presets.FindIndex (p => string.Equals (p.Name, selectName, StringComparison.OrdinalIgnoreCase));
				if (found >= 0)
					idx = found;
			} else if (EffectData.IsDefault) {
				idx = 0;
			}

			combo_preset.Active = idx;
			UpdateDeleteSensitivity ();
		} finally {
			suppress_events = false;
		}
	}

	private void UpdateDeleteSensitivity ()
	{
		int idx = combo_preset.Active;
		btn_delete_preset.Sensitive = idx >= 0 && idx < presets.Count && !presets[idx].IsBuiltIn && !string.IsNullOrEmpty (presets[idx].FilePath);
	}

	private void HandlePresetComboChanged (object? sender, EventArgs e)
	{
		if (suppress_events)
			return;

		int idx = combo_preset.Active;
		UpdateDeleteSensitivity ();
		if (idx < 0 || idx >= presets.Count)
			return;

		before_pencil_points = null;
		used_pencil = false;
		EffectData.ApplyPreset (presets[idx]);
		SyncAllControlsFromData (recomputeInputHist: true);
	}

	private void HandleModeChanged (object? sender, EventArgs e)
	{
		if (suppress_events)
			return;

		int idx = combo_mode.Active;
		if (idx < 0 || idx >= ChannelMetadata.AllModes.Length)
			return;

		before_pencil_points = null;
		used_pencil = false;
		EffectData.Mode = ChannelMetadata.AllModes[idx];
		MarkCustomPreset ();
		SyncAllControlsFromData (recomputeInputHist: true);
	}

	private void HandleDrawModeToggled (CurveDrawMode targetMode, Gtk.ToggleButton toggledButton)
	{
		if (suppress_events)
			return;

		if (!toggledButton.Active) {
			if (EffectData.DrawMode == targetMode) {
				suppress_events = true;
				toggledButton.Active = true;
				suppress_events = false;
			}
			return;
		}

		CurveDrawMode previousMode = EffectData.DrawMode;
		if (previousMode == targetMode)
			return;

		SortedList<int, int>[] current = EffectData.ControlPoints;

		if (targetMode == CurveDrawMode.Pencil) {
			before_pencil_points = [.. current.Select (list => new SortedList<int, int> (list))];
			used_pencil = false;
			SortedList<int, int>[] dense = new SortedList<int, int>[current.Length];
			for (int c = 0; c < current.Length; c++)
				dense[c] = CurveEvaluator.SampleToPencilPoints (current[c], previousMode);
			EffectData.ControlPoints = dense;
		} else if (previousMode == CurveDrawMode.Pencil) {
			if (used_pencil || before_pencil_points is null || before_pencil_points.Length != current.Length) {
				SortedList<int, int>[] simplified = new SortedList<int, int>[current.Length];
				for (int c = 0; c < current.Length; c++) {
					byte[] lut = CurveEvaluator.Evaluate (current[c], CurveDrawMode.Pencil);
					simplified[c] = CurveSimplifier.Simplify (lut, targetMode, tolerance: 2.0);
				}
				EffectData.ControlPoints = simplified;
			} else {
				EffectData.ControlPoints = [.. before_pencil_points.Select (list => new SortedList<int, int> (list))];
			}
			before_pencil_points = null;
			used_pencil = false;
		}

		EffectData.DrawMode = targetMode;
		suppress_events = true;
		try {
			btn_spline.Active = targetMode == CurveDrawMode.Spline;
			btn_linear.Active = targetMode == CurveDrawMode.Linear;
			btn_pencil.Active = targetMode == CurveDrawMode.Pencil;
			btn_smooth.Sensitive = targetMode == CurveDrawMode.Pencil;
		} finally {
			suppress_events = false;
		}

		MarkCustomPreset ();
		UpdateSelectedPointFallback ();
		SyncSpinButtonsFromSelection ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void HandleSmoothClicked ()
	{
		if (EffectData.DrawMode != CurveDrawMode.Pencil)
			return;

		SortedList<int, int>[] curves = EffectData.ControlPoints;
		for (int c = 0; c < curves.Length; c++) {
			if (c < checked_channels.Length && checked_channels[c])
				curves[c] = CurveEvaluator.SmoothPencilCurve (curves[c]);
		}
		used_pencil = true;
		MarkCustomPreset ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void HandleAdvancedChannelChanged (object? sender, EventArgs e)
	{
		if (suppress_events)
			return;

		int inIdx = combo_adv_in.Active;
		int outIdx = combo_adv_out.Active;
		if (inIdx >= 0 && inIdx < ChannelMetadata.AllChannels.Length)
			EffectData.AdvancedIn = ChannelMetadata.AllChannels[inIdx];
		if (outIdx >= 0 && outIdx < ChannelMetadata.AllChannels.Length)
			EffectData.AdvancedOut = ChannelMetadata.AllChannels[outIdx];

		MarkCustomPreset ();
		RecomputeInputHistogram ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void HandleAdvancedBlendChanged (object? sender, EventArgs e)
	{
		if (suppress_events)
			return;

		AdvancedBlendMode prevBlend = EffectData.AdvancedBlend;
		AdvancedBlendMode newBlend = combo_adv_blend.Active switch {
			0 => AdvancedBlendMode.Replace,
			1 => AdvancedBlendMode.Offset,
			_ => AdvancedBlendMode.Scale,
		};

		if (prevBlend == newBlend)
			return;

		// If the Advanced curve is still untouched default, swap to the new mode's neutral line.
		SortedList<int, int> cur = EffectData.ControlPoints[0];
		bool isReplaceDefault = cur.Count == 2 && cur.ContainsKey (0) && cur[0] == 0 && cur.ContainsKey (255) && cur[255] == 255;
		bool isModDefault = cur.Count == 2 && cur.ContainsKey (0) && cur[0] == 128 && cur.ContainsKey (255) && cur[255] == 128;

		EffectData.AdvancedBlend = newBlend;
		if ((prevBlend == AdvancedBlendMode.Replace && isReplaceDefault)
			|| (prevBlend != AdvancedBlendMode.Replace && isModDefault)) {
			EffectData.ResetMode (ChannelMode.Advanced);
		}

		MarkCustomPreset ();
		UpdateSelectedPointFallback ();
		SyncSpinButtonsFromSelection ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void HandleResetClicked ()
	{
		before_pencil_points = null;
		used_pencil = false;
		EffectData.ResetMode (EffectData.Mode);
		if (EffectData.DrawMode == CurveDrawMode.Pencil) {
			SortedList<int, int>[] cur = EffectData.ControlPoints;
			for (int c = 0; c < cur.Length; c++)
				cur[c] = CurveEvaluator.SampleToPencilPoints (cur[c], CurveDrawMode.Spline);
		}

		MarkCustomPreset ();
		UpdateSelectedPointFallback ();
		SyncSpinButtonsFromSelection ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void HandlePointerLeave ()
	{
		hover_curve_pos = null;
		label_coords.SetText (string.Empty);
		drawing_area.QueueDraw ();
	}

	private void HandlePointerMotion (
		Gtk.EventControllerMotion controller,
		Gtk.EventControllerMotion.MotionSignalArgs args)
	{
		GraphLayout layout = CurrentLayout;
		if (!layout.ContainsPlotPoint (args.X, args.Y)) {
			hover_curve_pos = null;
			label_coords.SetText (string.Empty);
			drawing_area.QueueDraw ();
			return;
		}

		PointI curvePos = layout.CanvasToCurve (args.X, args.Y);
		hover_curve_pos = curvePos;
		label_coords.SetText ($"({curvePos.X}, {curvePos.Y})");
		drawing_area.QueueDraw ();
	}

	private void HandleDragBegin (
		Gtk.GestureDrag controller,
		Gtk.GestureDrag.DragBeginSignalArgs args)
	{
		GraphLayout layout = CurrentLayout;
		if (!layout.ContainsPlotPoint (args.StartX, args.StartY))
			return;

		PointI curvePos = layout.CanvasToCurve (args.StartX, args.StartY);
		hover_curve_pos = curvePos;
		label_coords.SetText ($"({curvePos.X}, {curvePos.Y})");

		uint button = controller.GetCurrentMouseButton () switch {
			MouseButton.Left => 1,
			MouseButton.Right => 3,
			_ => 0,
		};

		if (EffectData.DrawMode == CurveDrawMode.Pencil) {
			if (button == 3) {
				HandleSmoothClicked ();
				return;
			}

			if (button == 1) {
				WritePencilSegment (curvePos, curvePos);
				last_pencil_pos = curvePos;
				used_pencil = true;
				MarkCustomPreset ();
				UpdateOutputHistogramAndPreview (firePreview: true);
			}
			return;
		}

		SortedList<int, int>[] curves = EffectData.ControlPoints;

		if (button == 3) {
			// Right-click deletes nearest interior control point on checked channels.
			if (TryFindNearestPoint (layout, args.StartX, args.StartY, curves, out int hitChan, out int hitKey)) {
				bool removed = false;
				for (int c = 0; c < curves.Length; c++) {
					if (!IsChannelChecked (c))
						continue;
					if (hitKey > 0 && hitKey < 255 && curves[c].Count > 2 && curves[c].Remove (hitKey))
						removed = true;
				}
				if (removed) {
					selected_channel = hitChan;
					UpdateSelectedPointFallback ();
					SyncSpinButtonsFromSelection ();
					MarkCustomPreset ();
					UpdateOutputHistogramAndPreview (firePreview: true);
				}
			}
			return;
		}

		if (button != 1)
			return;

		orig_drag_keys.Clear ();
		for (int c = 0; c < curves.Length; c++) {
			if (IsChannelChecked (c))
				orig_drag_keys.UnionWith (curves[c].Keys);
		}

		if (TryFindNearestPoint (layout, args.StartX, args.StartY, curves, out int snapChan, out int snapKey)) {
			selected_channel = snapChan;
			selected_point_key = snapKey;
			dragging_point_key = snapKey;
			orig_drag_keys.Remove (snapKey);
			SyncSpinButtonsFromSelection ();
			drawing_area.QueueDraw ();
			return;
		}

		// Add a new interior or endpoint control point across checked channels.
		int insertX = curvePos.X;
		for (int c = 0; c < curves.Length; c++) {
			if (IsChannelChecked (c))
				curves[c][insertX] = curvePos.Y;
		}

		dragging_point_key = insertX;
		selected_point_key = insertX;
		orig_drag_keys.Remove (insertX);
		SyncSpinButtonsFromSelection ();
		MarkCustomPreset ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void HandleDragUpdate (
		Gtk.GestureDrag controller,
		Gtk.GestureDrag.DragUpdateSignalArgs args)
	{
		if (controller.GetCurrentMouseButton () != MouseButton.Left)
			return;

		controller.GetStartPoint (out double startX, out double startY);
		double px = startX + args.OffsetX;
		double py = startY + args.OffsetY;

		GraphLayout layout = CurrentLayout;
		PointI curvePos = layout.CanvasToCurve (px, py);
		hover_curve_pos = curvePos;
		label_coords.SetText ($"({curvePos.X}, {curvePos.Y})");

		if (EffectData.DrawMode == CurveDrawMode.Pencil) {
			WritePencilSegment (last_pencil_pos, curvePos);
			last_pencil_pos = curvePos;
			used_pencil = true;
			MarkCustomPreset ();
			UpdateOutputHistogramAndPreview (firePreview: true);
			return;
		}

		if (dragging_point_key is not int oldKey)
			return;

		int newKey = oldKey switch {
			0 => 0,
			255 => 255,
			_ => Math.Clamp (curvePos.X, 1, 254),
		};

		// Keep endpoints and neighboring control points intact while dragging.
		if (newKey != oldKey && orig_drag_keys.Contains (newKey))
			newKey = oldKey;

		SortedList<int, int>[] curves = EffectData.ControlPoints;
		for (int c = 0; c < curves.Length; c++) {
			if (!IsChannelChecked (c))
				continue;

			if (oldKey != newKey && oldKey > 0 && oldKey < 255)
				curves[c].Remove (oldKey);

			curves[c][newKey] = curvePos.Y;
		}

		dragging_point_key = newKey;
		selected_point_key = newKey;
		SyncSpinButtonsFromSelection ();
		MarkCustomPreset ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void WritePencilSegment (PointI from, PointI to)
	{
		int x0 = Math.Clamp (from.X, 0, 255);
		int y0 = Math.Clamp (from.Y, 0, 255);
		int x1 = Math.Clamp (to.X, 0, 255);
		int y1 = Math.Clamp (to.Y, 0, 255);

		if (x0 > x1) {
			(x0, x1) = (x1, x0);
			(y0, y1) = (y1, y0);
		}

		SortedList<int, int>[] curves = EffectData.ControlPoints;
		int dx = x1 - x0;

		for (int c = 0; c < curves.Length; c++) {
			if (!IsChannelChecked (c))
				continue;

			SortedList<int, int> pts = curves[c];
			if (dx == 0) {
				pts[x0] = y1;
				continue;
			}

			for (int x = x0; x <= x1; x++) {
				double t = (double) (x - x0) / dx;
				pts[x] = Math.Clamp ((int) Math.Round (y0 + (y1 - y0) * t), 0, 255);
			}
		}
	}

	private bool TryFindNearestPoint (
		GraphLayout layout,
		double px,
		double py,
		SortedList<int, int>[] curves,
		out int hitChannel,
		out int hitKey)
	{
		const double maxDistSq = 10.0 * 10.0;
		double bestDistSq = maxDistSq;
		hitChannel = -1;
		hitKey = -1;

		for (int c = 0; c < curves.Length; c++) {
			if (!IsChannelChecked (c))
				continue;

			SortedList<int, int> pts = curves[c];
			for (int i = 0; i < pts.Count; i++) {
				int kx = pts.Keys[i];
				int vy = pts.Values[i];
				PointD canvasPt = layout.CurveToCanvas (kx, vy);
				double dx = canvasPt.X - px;
				double dy = canvasPt.Y - py;
				double d2 = dx * dx + dy * dy;
				if (d2 <= bestDistSq) {
					bestDistSq = d2;
					hitChannel = c;
					hitKey = kx;
				}
			}
		}

		return hitChannel >= 0;
	}

	private void HandleSpinPointChanged (bool isX)
	{
		if (suppress_events || EffectData.DrawMode == CurveDrawMode.Pencil)
			return;

		if (selected_point_key is not int oldKey)
			return;

		SortedList<int, int>[] curves = EffectData.ControlPoints;
		if (selected_channel < 0 || selected_channel >= curves.Length)
			return;

		int newX = (int) Math.Round (spin_x.Value);
		int newY = Math.Clamp ((int) Math.Round (spin_y.Value), 0, 255);

		if (oldKey == 0 || oldKey == 255) {
			newX = oldKey;
		} else {
			newX = Math.Clamp (newX, 1, 254);
			if (isX && newX != oldKey) {
				// Avoid colliding with another existing control point on selected channel.
				SortedList<int, int> primary = curves[selected_channel];
				if (primary.ContainsKey (newX)) {
					int step = newX > oldKey ? 1 : -1;
					while (newX > 0 && newX < 255 && primary.ContainsKey (newX))
						newX += step;
					if (newX <= 0 || newX >= 255 || primary.ContainsKey (newX)) {
						SyncSpinButtonsFromSelection ();
						return;
					}
				}
			}
		}

		for (int c = 0; c < curves.Length; c++) {
			if (!IsChannelChecked (c))
				continue;

			if (oldKey != newX && oldKey > 0 && oldKey < 255)
				curves[c].Remove (oldKey);

			curves[c][newX] = newY;
		}

		selected_point_key = newX;
		SyncSpinButtonsFromSelection ();
		MarkCustomPreset ();
		UpdateOutputHistogramAndPreview (firePreview: true);
	}

	private void UpdateSelectedPointFallback ()
	{
		SortedList<int, int>[] curves = EffectData.ControlPoints;
		if (selected_channel < 0 || selected_channel >= curves.Length || !IsChannelChecked (selected_channel)) {
			selected_channel = Array.IndexOf (checked_channels, true);
			if (selected_channel < 0)
				selected_channel = 0;
		}

		SortedList<int, int> activeCurve = curves[selected_channel];
		if (selected_point_key is int k && activeCurve.ContainsKey (k))
			return;

		selected_point_key = activeCurve.Count > 0 ? activeCurve.Keys[0] : null;
	}

	private void SyncSpinButtonsFromSelection ()
	{
		suppress_events = true;
		try {
			if (EffectData.DrawMode == CurveDrawMode.Pencil) {
				spin_x.Sensitive = false;
				spin_y.Sensitive = false;
				return;
			}

			SortedList<int, int>[] curves = EffectData.ControlPoints;
			if (selected_channel >= 0
				&& selected_channel < curves.Length
				&& selected_point_key is int key
				&& curves[selected_channel].TryGetValue (key, out int yVal)) {
				spin_x.Sensitive = key > 0 && key < 255;
				spin_y.Sensitive = true;
				spin_x.Value = key;
				spin_y.Value = yVal;
			} else {
				spin_x.Sensitive = false;
				spin_y.Sensitive = false;
			}
		} finally {
			suppress_events = false;
		}
	}

	private bool IsChannelChecked (int channelIndex)
		=> channelIndex >= 0 && channelIndex < checked_channels.Length && checked_channels[channelIndex];

	private async Task HandleSavePresetClicked ()
	{
		using Gtk.Dialog nameDialog = new () {
			Title = Translations.GetString ("Save Curves+ Preset"),
			TransientFor = this,
			Modal = true,
			Resizable = false,
			DefaultWidth = 340,
		};

		Gtk.Entry entry = new () {
			PlaceholderText = Translations.GetString ("Preset name"),
			Hexpand = true,
		};
		entry.SetActivatesDefault (true);

		Gtk.Box box = nameDialog.GetContentAreaBox ();
		box.SetAllMargins (12);
		box.Spacing = 8;
		box.Append (Gtk.Label.New (Translations.GetString ("Enter a name for the preset:")));
		box.Append (entry);

		nameDialog.AddCancelOkButtons ();
		nameDialog.SetDefaultResponse (Gtk.ResponseType.Ok);

		Gtk.ResponseType resp = await nameDialog.RunAsync ();
		string presetName = entry.GetText ();
		nameDialog.Destroy ();

		if (resp != Gtk.ResponseType.Ok)
			return;

		try {
			CurvesPlusPreset saved = preset_manager.SaveUserPreset (presetName, EffectData.ToPreset (presetName));
			ReloadPresetsDropdown (saved.Name);
		} catch (Exception ex) {
			await ShowErrorAsync (Translations.GetString ("Failed to save preset"), ex.Message);
		}
	}

	private void HandleDeletePresetClicked ()
	{
		int idx = combo_preset.Active;
		if (idx < 0 || idx >= presets.Count)
			return;

		CurvesPlusPreset target = presets[idx];
		if (preset_manager.DeleteUserPreset (target))
			ReloadPresetsDropdown (selectName: null);
	}

	private async Task HandleImportClicked ()
	{
		using Gtk.FileFilter curveFilter = Gtk.FileFilter.New ();
		curveFilter.Name = Translations.GetString ("Curve Presets (*.xml, *.acv, GIMP)");
		curveFilter.AddPattern ("*.xml");
		curveFilter.AddPattern ("*.acv");
		curveFilter.AddPattern ("*.curves");
		curveFilter.AddPattern ("*.crv");

		using Gtk.FileFilter allFilter = Gtk.FileFilter.New ();
		allFilter.Name = Translations.GetString ("All files");
		allFilter.AddPattern ("*");

		using Gio.ListStore filters = Gio.ListStore.New (Gtk.FileFilter.GetGType ());
		filters.Append (curveFilter);
		filters.Append (allFilter);

		using Gtk.FileDialog fileDialog = Gtk.FileDialog.New ();
		fileDialog.SetTitle (Translations.GetString ("Import Curve Preset"));
		fileDialog.SetFilters (filters);
		fileDialog.Modal = true;

		Gio.File? file = await fileDialog.OpenFileAsync (this);
		string? path = file?.GetPath ();
		if (string.IsNullOrEmpty (path))
			return;

		try {
			CurvesPlusPreset imported = PresetManager.ImportFromFile (path);
			before_pencil_points = null;
			used_pencil = false;
			EffectData.ApplyPreset (imported);
			MarkCustomPreset ();
			SyncAllControlsFromData (recomputeInputHist: true);
		} catch (Exception ex) {
			await ShowErrorAsync (Translations.GetString ("Failed to import preset"), ex.Message);
		}
	}

	private async Task HandleExportClicked ()
	{
		using Gtk.FileChooserNative fcd = Gtk.FileChooserNative.New (
			Translations.GetString ("Export Curves+ Preset"),
			this,
			Gtk.FileChooserAction.Save,
			Translations.GetString ("Export"),
			Translations.GetString ("Cancel"));

		using Gtk.FileFilter xmlFilter = Gtk.FileFilter.New ();
		xmlFilter.Name = Translations.GetString ("Curves+ XML Preset (*.xml)");
		xmlFilter.AddPattern ("*.xml");
		fcd.AddFilter (xmlFilter);
		fcd.SetCurrentName ("CurvesPlusPreset.xml");

		if (await fcd.RunAsync () != Gtk.ResponseType.Accept)
			return;

		string? path = fcd.GetFile ()?.GetPath ();
		if (string.IsNullOrEmpty (path))
			return;

		if (!path.EndsWith (".xml", StringComparison.OrdinalIgnoreCase))
			path += ".xml";

		try {
			PresetManager.ExportToXmlFile (path, EffectData.ToPreset (Path.GetFileNameWithoutExtension (path)));
		} catch (Exception ex) {
			await ShowErrorAsync (Translations.GetString ("Failed to export preset"), ex.Message);
		}
	}

	private async Task ShowErrorAsync (string heading, string body)
	{
		using Adw.MessageDialog dlg = Adw.MessageDialog.New (this, heading, body);
		const string okId = "ok";
		dlg.AddResponse (okId, Translations.GetString ("_OK"));
		dlg.DefaultResponse = okId;
		dlg.CloseResponse = okId;
		await dlg.RunAsync ();
		dlg.Destroy ();
	}
}
