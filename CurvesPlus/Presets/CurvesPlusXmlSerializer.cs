using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Pinta.Effects.CurvesPlus.Core;

namespace Pinta.Effects.CurvesPlus.Presets;

public static class CurvesPlusXmlSerializer
{
	private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";
	private static readonly XNamespace Xsd = "http://www.w3.org/2001/XMLSchema";

	public static string Serialize (CurvesPlusPreset preset)
	{
		XElement controlPointsElement = new ("ControlPoints");
		foreach (SortedList<int, int> curve in preset.ControlPoints) {
			XElement curveElement = new ("Curve");
			for (int i = 0; i < curve.Count; i++) {
				curveElement.Add (new XElement ("Point",
					new XAttribute ("X", curve.Keys[i].ToString (CultureInfo.InvariantCulture)),
					new XAttribute ("Y", curve.Values[i].ToString (CultureInfo.InvariantCulture))));
			}
			controlPointsElement.Add (curveElement);
		}

		XElement root = new ("CurvesPlusXMLFile",
			new XAttribute (XNamespace.Xmlns + "xsi", Xsi),
			new XAttribute (XNamespace.Xmlns + "xsd", Xsd),
			new XElement ("CurveMode", preset.Mode.ToString ()),
			new XElement ("AdvancedCurveIn", preset.AdvancedIn.ToString ()),
			new XElement ("AdvancedCurveOut", preset.AdvancedOut.ToString ()),
			new XElement ("CurveDrawMode", preset.DrawMode.ToString ()),
			controlPointsElement);

		if (preset.AdvancedBlend != AdvancedBlendMode.Replace)
			root.Add (new XElement ("AdvancedBlendMode", preset.AdvancedBlend.ToString ()));

		XDocument doc = new (new XDeclaration ("1.0", "utf-8", null), root);
		using StringWriter writer = new ();
		doc.Save (writer);
		return writer.ToString ();
	}

	public static void SaveToFile (string path, CurvesPlusPreset preset)
	{
		string xml = Serialize (preset);
		File.WriteAllText (path, xml);
	}

	public static CurvesPlusPreset Deserialize (string xml, string name = "Imported")
	{
		XDocument doc = XDocument.Parse (xml);
		XElement root = doc.Root ?? throw new InvalidDataException ("XML preset has no root element.");
		if (!string.Equals (root.Name.LocalName, "CurvesPlusXMLFile", StringComparison.OrdinalIgnoreCase))
			throw new InvalidDataException ($"Unexpected XML root element '{root.Name.LocalName}'.");

		ChannelMode mode = ParseEnum (root.Element ("CurveMode")?.Value, ChannelMode.L);
		Channel advIn = ParseEnum (root.Element ("AdvancedCurveIn")?.Value, Channel.A);
		Channel advOut = ParseEnum (root.Element ("AdvancedCurveOut")?.Value, Channel.A);
		CurveDrawMode drawMode = ParseEnum (root.Element ("CurveDrawMode")?.Value, CurveDrawMode.Spline);
		AdvancedBlendMode advBlend = ParseEnum (root.Element ("AdvancedBlendMode")?.Value, AdvancedBlendMode.Replace);

		List<SortedList<int, int>> parsedCurves = [];
		XElement? cpElement = root.Element ("ControlPoints");
		if (cpElement is not null) {
			foreach (XElement curveElem in cpElement.Elements ()) {
				SortedList<int, int> points = [];
				foreach (XElement ptElem in curveElem.Elements ("Point")) {
					if (TryReadPoint (ptElem, out int x, out int y))
						points[Math.Clamp (x, 0, 255)] = Math.Clamp (y, 0, 255);
				}
				if (points.Count == 0) {
					points[0] = (mode == ChannelMode.Advanced && advBlend != AdvancedBlendMode.Replace) ? 128 : 0;
					points[255] = (mode == ChannelMode.Advanced && advBlend != AdvancedBlendMode.Replace) ? 128 : 255;
				}
				parsedCurves.Add (points);
			}
		}

		int expectedChannels = ChannelMetadata.GetChannelCount (mode);
		SortedList<int, int>[] normalized = new SortedList<int, int>[expectedChannels];
		SortedList<int, int>[] defaults = CurveEvaluator.CreateDefaultCurves (mode, advBlend);
		for (int c = 0; c < expectedChannels; c++)
			normalized[c] = c < parsedCurves.Count ? parsedCurves[c] : defaults[c];

		return new CurvesPlusPreset {
			Name = name,
			Mode = mode,
			AdvancedIn = advIn,
			AdvancedOut = advOut,
			AdvancedBlend = advBlend,
			DrawMode = drawMode,
			ControlPoints = normalized,
		};
	}

	public static CurvesPlusPreset LoadFromFile (string path)
	{
		string xml = File.ReadAllText (path);
		string name = Path.GetFileNameWithoutExtension (path);
		CurvesPlusPreset preset = Deserialize (xml, name);
		preset.FilePath = path;
		return preset;
	}

	private static bool TryReadPoint (XElement element, out int x, out int y)
	{
		string? xText = element.Attribute ("X")?.Value ?? element.Element ("X")?.Value;
		string? yText = element.Attribute ("Y")?.Value ?? element.Element ("Y")?.Value;
		if (int.TryParse (xText, NumberStyles.Integer, CultureInfo.InvariantCulture, out x)
			&& int.TryParse (yText, NumberStyles.Integer, CultureInfo.InvariantCulture, out y))
			return true;

		x = 0;
		y = 0;
		return false;
	}

	private static TEnum ParseEnum<TEnum> (string? text, TEnum fallback) where TEnum : struct, Enum
	{
		if (!string.IsNullOrWhiteSpace (text) && Enum.TryParse (text.Trim (), ignoreCase: true, out TEnum value))
			return value;
		return fallback;
	}
}
