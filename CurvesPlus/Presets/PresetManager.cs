using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Pinta.Effects.CurvesPlus.Presets;

public sealed class PresetManager
{
	private const string BuiltInResourcePrefix = "CurvesPlus.Presets.BuiltIn.";

	public string UserPresetDirectory { get; }

	public PresetManager (string? userPresetDirectory = null)
	{
		UserPresetDirectory = userPresetDirectory ?? GetDefaultUserPresetDirectory ();
	}

	public static string GetDefaultUserPresetDirectory ()
	{
		string configHome = Environment.GetFolderPath (Environment.SpecialFolder.ApplicationData);
		if (string.IsNullOrWhiteSpace (configHome))
			configHome = Path.Combine (Environment.GetFolderPath (Environment.SpecialFolder.UserProfile), ".config");

		return Path.Combine (configHome, "Pinta", "CurvesPlus", "Presets");
	}

	public IReadOnlyList<CurvesPlusPreset> LoadAllPresets ()
	{
		List<CurvesPlusPreset> presets = [CurvesPlusPreset.CreateDefault ()];
		presets.AddRange (LoadBuiltInPresets ());
		presets.AddRange (LoadUserPresets ());
		return presets;
	}

	public IReadOnlyList<CurvesPlusPreset> LoadBuiltInPresets ()
	{
		Assembly assembly = typeof (PresetManager).Assembly;
		List<CurvesPlusPreset> builtIns = [];

		foreach (string resourceName in assembly.GetManifestResourceNames ().OrderBy (static n => n, StringComparer.OrdinalIgnoreCase)) {
			if (!resourceName.StartsWith (BuiltInResourcePrefix, StringComparison.Ordinal) || !resourceName.EndsWith (".xml", StringComparison.OrdinalIgnoreCase))
				continue;

			string name = resourceName.Substring (BuiltInResourcePrefix.Length);
			name = name[..^4]; // strip ".xml"

			using Stream? stream = assembly.GetManifestResourceStream (resourceName);
			if (stream is null)
				continue;

			using StreamReader reader = new (stream);
			string xml = reader.ReadToEnd ();
			CurvesPlusPreset preset = CurvesPlusXmlSerializer.Deserialize (xml, name);
			preset.IsBuiltIn = true;
			builtIns.Add (preset);
		}

		return builtIns;
	}

	public IReadOnlyList<CurvesPlusPreset> LoadUserPresets ()
	{
		if (!Directory.Exists (UserPresetDirectory))
			return [];

		List<CurvesPlusPreset> userPresets = [];
		foreach (string file in Directory.GetFiles (UserPresetDirectory, "*.xml").OrderBy (static f => f, StringComparer.OrdinalIgnoreCase)) {
			try {
				CurvesPlusPreset preset = CurvesPlusXmlSerializer.LoadFromFile (file);
				preset.IsBuiltIn = false;
				userPresets.Add (preset);
			} catch {
				// Ignore malformed user preset files rather than crashing the dialog.
			}
		}
		return userPresets;
	}

	public CurvesPlusPreset SaveUserPreset (string name, CurvesPlusPreset preset)
	{
		string safeName = SanitizePresetName (name);
		Directory.CreateDirectory (UserPresetDirectory);
		string path = Path.Combine (UserPresetDirectory, safeName + ".xml");

		CurvesPlusPreset copy = preset.Clone ();
		copy.Name = safeName;
		copy.IsBuiltIn = false;
		copy.FilePath = path;

		CurvesPlusXmlSerializer.SaveToFile (path, copy);
		return copy;
	}

	public bool DeleteUserPreset (CurvesPlusPreset preset)
	{
		if (preset.IsBuiltIn || string.IsNullOrEmpty (preset.FilePath) || !File.Exists (preset.FilePath))
			return false;

		File.Delete (preset.FilePath);
		return true;
	}

	public static CurvesPlusPreset ImportFromFile (string path)
	{
		string ext = Path.GetExtension (path);
		if (string.Equals (ext, ".acv", StringComparison.OrdinalIgnoreCase))
			return AcvPresetImporter.LoadFromFile (path);

		if (string.Equals (ext, ".xml", StringComparison.OrdinalIgnoreCase))
			return CurvesPlusXmlSerializer.LoadFromFile (path);

		string content = File.ReadAllText (path);
		string trimmed = content.TrimStart ();
		string name = Path.GetFileNameWithoutExtension (path);

		if (trimmed.StartsWith ('<'))
			return CurvesPlusXmlSerializer.Deserialize (content, name);

		return GimpCurvesImporter.Parse (content, name);
	}

	public static void ExportToXmlFile (string path, CurvesPlusPreset preset)
		=> CurvesPlusXmlSerializer.SaveToFile (path, preset);

	public static string SanitizePresetName (string rawName)
	{
		string trimmed = string.IsNullOrWhiteSpace (rawName) ? "Untitled Preset" : rawName.Trim ();
		char[] invalid = Path.GetInvalidFileNameChars ();
		string cleaned = new ([.. trimmed.Select (ch => invalid.Contains (ch) ? '_' : ch)]);
		return string.IsNullOrWhiteSpace (cleaned) ? "Untitled Preset" : cleaned;
	}
}
