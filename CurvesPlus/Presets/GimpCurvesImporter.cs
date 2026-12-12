using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Pinta.Effects.CurvesPlus.Core;

namespace Pinta.Effects.CurvesPlus.Presets;

public static class GimpCurvesImporter
{
	public static CurvesPlusPreset LoadFromFile (string path)
	{
		string content = File.ReadAllText (path);
		return Parse (content, Path.GetFileNameWithoutExtension (path));
	}

	public static CurvesPlusPreset Parse (string content, string name = "GIMP Curve")
	{
		string trimmed = content.TrimStart ();
		if (trimmed.StartsWith ("# GIMP Curves File", StringComparison.OrdinalIgnoreCase))
			return ParseLegacyGimpFile (content, name);

		if (trimmed.Contains ("GimpCurvesConfig", StringComparison.OrdinalIgnoreCase)
			|| trimmed.StartsWith ("(", StringComparison.Ordinal))
			return ParseGimpSExpressionFile (content, name);

		throw new InvalidDataException ("Unrecognized GIMP curves file format.");
	}

	private static CurvesPlusPreset ParseLegacyGimpFile (string content, string name)
	{
		List<SortedList<int, int>> channels = [];
		string[] lines = content.Split (new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

		foreach (string rawLine in lines) {
			string line = rawLine.Trim ();
			if (line.Length == 0 || line.StartsWith ('#'))
				continue;

			string[] parts = line.Split ((char[]?) null, StringSplitOptions.RemoveEmptyEntries);
			SortedList<int, int> points = [];

			for (int i = 0; i + 1 < parts.Length; i += 2) {
				if (!int.TryParse (parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
					|| !int.TryParse (parts[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
					continue;

				if (x < 0 || y < 0)
					continue;

				points[Math.Clamp (x, 0, 255)] = Math.Clamp (y, 0, 255);
			}

			if (points.Count == 0) {
				points[0] = 0;
				points[255] = 255;
			}

			channels.Add (points);
			if (channels.Count == 5)
				break;
		}

		if (channels.Count < 4)
			throw new InvalidDataException ("Legacy GIMP Curves file must contain at least 4 channels (Value, Red, Green, Blue).");

		return SelectModeFromGimpChannels (channels, CurveDrawMode.Spline, name);
	}

	private static CurvesPlusPreset ParseGimpSExpressionFile (string content, string name)
	{
		List<SExprNode> nodes = ParseSExpressions (content);
		if (nodes.Count == 0)
			throw new InvalidDataException ("No S-expression data found in GIMP curves file.");

		SortedList<int, int>[] channelCurves = new SortedList<int, int>[5];
		for (int i = 0; i < 5; i++)
			channelCurves[i] = CurveEvaluator.CreateDefaultCurve ();

		bool[] channelIsFree = new bool[5];
		int currentChannel = 0;

		foreach (SExprNode node in nodes)
			VisitNode (node, ref currentChannel, channelCurves, channelIsFree);

		bool anyFree = channelIsFree.Any (static f => f);
		CurveDrawMode drawMode = anyFree ? CurveDrawMode.Pencil : CurveDrawMode.Spline;
		return SelectModeFromGimpChannels (channelCurves, drawMode, name);
	}

	private static void VisitNode (
		SExprNode node,
		ref int currentChannel,
		SortedList<int, int>[] channelCurves,
		bool[] channelIsFree)
	{
		if (node.Children.Count == 0)
			return;

		string? head = node.Children[0].Atom?.ToLowerInvariant ();

		if (head == "channel" && node.Children.Count >= 2) {
			string? ch = node.Children[1].Atom?.ToLowerInvariant ();
			currentChannel = ch switch {
				"value" => 0,
				"red" => 1,
				"green" => 2,
				"blue" => 3,
				"alpha" => 4,
				_ => currentChannel,
			};
			return;
		}

		if (head == "curve-type" && node.Children.Count >= 2) {
			string? ct = node.Children[1].Atom?.ToLowerInvariant ();
			if (ct == "free")
				channelIsFree[currentChannel] = true;
			return;
		}

		if (head == "points") {
			List<double> nums = ExtractNumbers (node.Children.Skip (1));
			// Format: (points <count> x0 y0 x1 y1 ...)
			int startIdx = (nums.Count >= 3 && Math.Abs (nums[0] - Math.Round (nums[0])) < 1e-9 && (nums.Count - 1) == (int) Math.Round (nums[0]))
				? 1
				: 0;

			if (nums.Count - startIdx >= 2) {
				bool normalized = IsNormalizedScale (nums.Skip (startIdx));
				SortedList<int, int> pts = [];
				for (int i = startIdx; i + 1 < nums.Count; i += 2) {
					int x = ToByteCoord (nums[i], normalized);
					int y = ToByteCoord (nums[i + 1], normalized);
					pts[x] = y;
				}
				if (pts.Count > 0)
					channelCurves[currentChannel] = pts;
			}
			return;
		}

		if (head == "samples") {
			List<double> nums = ExtractNumbers (node.Children.Skip (1));
			int startIdx = (nums.Count == 257 && Math.Abs (nums[0] - 256) < 1e-9) ? 1 : 0;
			int count = nums.Count - startIdx;
			if (count >= 2) {
				bool normalized = IsNormalizedScale (nums.Skip (startIdx));
				SortedList<int, int> samples = [];
				for (int i = 0; i < count; i++) {
					int x = count == 256 ? i : (int) Math.Round (i * 255.0 / (count - 1));
					int y = ToByteCoord (nums[startIdx + i], normalized);
					samples[Math.Clamp (x, 0, 255)] = y;
				}
				channelCurves[currentChannel] = samples;
				channelIsFree[currentChannel] = true;
			}
			return;
		}

		foreach (SExprNode child in node.Children)
			VisitNode (child, ref currentChannel, channelCurves, channelIsFree);
	}

	private static CurvesPlusPreset SelectModeFromGimpChannels (
		IReadOnlyList<SortedList<int, int>> channels,
		CurveDrawMode drawMode,
		string name)
	{
		bool valueChanged = !CurveEvaluator.IsIdentityLut (CurveEvaluator.Evaluate (channels[0], drawMode));
		bool rgbChanged = !CurveEvaluator.IsIdentityLut (CurveEvaluator.Evaluate (channels[1], drawMode))
			|| !CurveEvaluator.IsIdentityLut (CurveEvaluator.Evaluate (channels[2], drawMode))
			|| !CurveEvaluator.IsIdentityLut (CurveEvaluator.Evaluate (channels[3], drawMode));
		bool alphaChanged = channels.Count > 4
			&& !CurveEvaluator.IsIdentityLut (CurveEvaluator.Evaluate (channels[4], drawMode));

		if (alphaChanged && !valueChanged && !rgbChanged) {
			return new CurvesPlusPreset {
				Name = name,
				Mode = ChannelMode.A,
				DrawMode = drawMode,
				ControlPoints = [new SortedList<int, int> (channels[4])],
			};
		}

		return AcvPresetImporter.BuildPresetFromValueAndRgb (channels, drawMode, name);
	}

	private static List<double> ExtractNumbers (IEnumerable<SExprNode> nodes)
	{
		List<double> result = [];
		foreach (SExprNode n in nodes) {
			if (n.Atom is not null && double.TryParse (n.Atom, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
				result.Add (val);
		}
		return result;
	}

	private static bool IsNormalizedScale (IEnumerable<double> values)
	{
		double max = 0.0;
		bool hasFractional = false;
		foreach (double v in values) {
			if (v > max) max = v;
			if (v > 0.0 && v < 1.0)
				hasFractional = true;
		}
		return hasFractional || max <= 1.0001;
	}

	private static int ToByteCoord (double value, bool normalized)
		=> normalized
			? Math.Clamp ((int) Math.Round (value * 255.0), 0, 255)
			: Math.Clamp ((int) Math.Round (value), 0, 255);

	private sealed class SExprNode
	{
		public string? Atom { get; init; }
		public List<SExprNode> Children { get; } = [];
	}

	private static List<SExprNode> ParseSExpressions (string text)
	{
		List<SExprNode> roots = [];
		Stack<SExprNode> stack = new ();
		int i = 0;

		while (i < text.Length) {
			char ch = text[i];
			if (char.IsWhiteSpace (ch)) {
				i++;
				continue;
			}

			if (ch == '#') {
				while (i < text.Length && text[i] != '\n')
					i++;
				continue;
			}

			if (ch == '(') {
				SExprNode listNode = new ();
				if (stack.Count > 0)
					stack.Peek ().Children.Add (listNode);
				else
					roots.Add (listNode);
				stack.Push (listNode);
				i++;
				continue;
			}

			if (ch == ')') {
				if (stack.Count > 0)
					stack.Pop ();
				i++;
				continue;
			}

			string atom;
			if (ch == '"') {
				i++;
				int start = i;
				while (i < text.Length && text[i] != '"') {
					if (text[i] == '\\' && i + 1 < text.Length)
						i += 2;
					else
						i++;
				}
				atom = text.Substring (start, i - start);
				if (i < text.Length && text[i] == '"')
					i++;
			} else {
				int start = i;
				while (i < text.Length && !char.IsWhiteSpace (text[i]) && text[i] != '(' && text[i] != ')')
					i++;
				atom = text.Substring (start, i - start);
			}

			SExprNode atomNode = new () { Atom = atom };
			if (stack.Count > 0)
				stack.Peek ().Children.Add (atomNode);
			else
				roots.Add (atomNode);
		}

		return roots;
	}
}
