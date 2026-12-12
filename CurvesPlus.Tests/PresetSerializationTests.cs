using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Pinta.Effects.CurvesPlus.Core;
using Pinta.Effects.CurvesPlus.Presets;
using Xunit;

namespace Pinta.Effects.CurvesPlus.Tests;

public sealed class PresetSerializationTests
{
	[Fact]
	public void BuiltIn_Presets_All_16_Load_Cleanly()
	{
		PresetManager manager = new (Path.Combine (Path.GetTempPath (), "curvesplus-test-" + Guid.NewGuid ().ToString ("N")));
		IReadOnlyList<CurvesPlusPreset> builtIns = manager.LoadBuiltInPresets ();

		Assert.Equal (16, builtIns.Count);
		Assert.Contains (builtIns, p => p.Name == "Hot" && p.Mode == ChannelMode.Rgb);
		Assert.Contains (builtIns, p => p.Name == "Flip Hue" && p.Mode == ChannelMode.Hsv);
		Assert.Contains (builtIns, p => p.Name == "Lab Color Boost" && p.Mode == ChannelMode.Lab);
		Assert.Contains (builtIns, p => p.Name == "Oklab S-Curve" && p.Mode == ChannelMode.Oklab);
		Assert.Contains (builtIns, p => p.Name == "Selective Red Pop" && p.Mode == ChannelMode.Advanced && p.AdvancedBlend == AdvancedBlendMode.Scale);
	}

	[Fact]
	public void Xml_Serializer_Parses_Original_PaintNet_Xml_And_RoundTrips_Extended_Modes ()
	{
		const string pdnXml = """
			<?xml version="1.0"?>
			<CurvesPlusXMLFile xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
			  <CurveMode>Rgb</CurveMode>
			  <AdvancedCurveIn>A</AdvancedCurveIn>
			  <AdvancedCurveOut>A</AdvancedCurveOut>
			  <CurveDrawMode>Spline</CurveDrawMode>
			  <ControlPoints>
			    <Curve>
			      <Point X="0" Y="0" />
			      <Point X="255" Y="255" />
			    </Curve>
			    <Curve>
			      <Point X="0" Y="0" />
			      <Point X="167" Y="49" />
			      <Point X="255" Y="255" />
			    </Curve>
			    <Curve>
			      <Point X="0" Y="0" />
			      <Point X="229" Y="28" />
			      <Point X="255" Y="255" />
			    </Curve>
			  </ControlPoints>
			</CurvesPlusXMLFile>
			""";

		CurvesPlusPreset parsed = CurvesPlusXmlSerializer.Deserialize (pdnXml, "Hot");
		Assert.Equal (ChannelMode.Rgb, parsed.Mode);
		Assert.Equal (49, parsed.ControlPoints[1][167]);
		Assert.Equal (28, parsed.ControlPoints[2][229]);

		CurvesPlusPreset advancedOffset = new () {
			Name = "TestOffset",
			Mode = ChannelMode.Oklab,
			AdvancedIn = Channel.OklabL,
			AdvancedOut = Channel.OklabA,
			AdvancedBlend = AdvancedBlendMode.Offset,
			DrawMode = CurveDrawMode.Linear,
			ControlPoints = [
				new () { { 0, 0 }, { 128, 160 }, { 255, 255 } },
				new () { { 0, 128 }, { 255, 128 } },
				new () { { 0, 128 }, { 255, 128 } },
			],
		};

		string xmlOut = CurvesPlusXmlSerializer.Serialize (advancedOffset);
		CurvesPlusPreset roundTrip = CurvesPlusXmlSerializer.Deserialize (xmlOut, "TestOffset");
		Assert.Equal (ChannelMode.Oklab, roundTrip.Mode);
		Assert.Equal (AdvancedBlendMode.Offset, roundTrip.AdvancedBlend);
		Assert.Equal (CurveDrawMode.Linear, roundTrip.DrawMode);
		Assert.Equal (160, roundTrip.ControlPoints[0][128]);
	}

	[Fact]
	public void Acv_Importer_Reads_BigEndian_YX_Pairs_And_Composes_Master_And_Rgb ()
	{
		// Single Master curve in v4: (0,0), (x=64 -> y=192), (255,255)
		// Remember ACV stores (outputY, inputX)
		byte[] masterOnlyAcv = BuildAcvV4 (
			[
				[(0, 0), (192, 64), (255, 255)],
				[(0, 0), (255, 255)],
				[(0, 0), (255, 255)],
				[(0, 0), (255, 255)],
			]);

		CurvesPlusPreset masterPreset = AcvPresetImporter.Parse (masterOnlyAcv, "MasterOnly");
		Assert.Equal (ChannelMode.L, masterPreset.Mode);
		Assert.Equal (192, masterPreset.ControlPoints[0][64]);

		// Both Master (invert) AND Red (boost) -> composed RGB
		byte[] combinedAcv = BuildAcvV4 (
			[
				[(255, 0), (0, 255)],
				[(0, 0), (200, 128), (255, 255)],
				[(0, 0), (255, 255)],
				[(0, 0), (255, 255)],
			]);

		CurvesPlusPreset combinedPreset = AcvPresetImporter.Parse (combinedAcv, "Combined");
		Assert.Equal (ChannelMode.Rgb, combinedPreset.Mode);
		byte[] redLut = CurveEvaluator.Evaluate (combinedPreset.ControlPoints[0], combinedPreset.DrawMode);
		Assert.InRange (Math.Abs (redLut[128] - 55), 0, 3); // 255 - 200 = 55
	}

	[Fact]
	public void Gimp_Importer_Parses_Legacy_And_SExpression_Formats ()
	{
		const string legacyGimp = """
			# GIMP Curves File
			0 0 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 128 190 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 255 255
			0 0 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 255 255
			0 0 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 255 255
			0 0 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 255 255
			0 0 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 -1 255 255
			""";

		CurvesPlusPreset legacyPreset = GimpCurvesImporter.Parse (legacyGimp, "Legacy");
		Assert.Equal (ChannelMode.L, legacyPreset.Mode);
		Assert.Equal (190, legacyPreset.ControlPoints[0][128]);

		const string gimp210 = """
			# GIMP curves tool settings
			(GimpCurvesConfig "Warm"
			    (channel value)
			    (curve
			        (curve-type smooth)
			        (n-points 2)
			        (points 4 0.0 0.0 1.0 1.0))
			    (channel red)
			    (curve
			        (curve-type smooth)
			        (n-points 3)
			        (points 6 0.0 0.0 0.5 0.75 1.0 1.0))
			    (channel green)
			    (curve
			        (curve-type smooth)
			        (n-points 2)
			        (points 4 0.0 0.0 1.0 1.0))
			    (channel blue)
			    (curve
			        (curve-type smooth)
			        (n-points 3)
			        (points 6 0.0 0.0 0.5 0.25 1.0 1.0)))
			""";

		CurvesPlusPreset modernPreset = GimpCurvesImporter.Parse (gimp210, "Warm");
		Assert.Equal (ChannelMode.Rgb, modernPreset.Mode);
		Assert.InRange (Math.Abs (modernPreset.ControlPoints[0][128] - 191), 0, 1);
		Assert.InRange (Math.Abs (modernPreset.ControlPoints[2][128] - 64), 0, 1);
	}

	[Fact]
	public void PresetManager_Saves_Loads_And_Deletes_User_Presets ()
	{
		string tempDir = Path.Combine (Path.GetTempPath (), "curvesplus-user-presets-" + Guid.NewGuid ().ToString ("N"));
		try {
			PresetManager manager = new (tempDir);
			CurvesPlusPreset custom = new () {
				Name = "My Test/Preset",
				Mode = ChannelMode.Hsl,
				DrawMode = CurveDrawMode.Linear,
				ControlPoints = [
					new () { { 0, 0 }, { 255, 255 } },
					new () { { 0, 0 }, { 128, 200 }, { 255, 255 } },
					new () { { 0, 0 }, { 255, 255 } },
				],
			};

			CurvesPlusPreset saved = manager.SaveUserPreset (custom.Name, custom);
			Assert.False (saved.IsBuiltIn);
			Assert.True (File.Exists (saved.FilePath));

			IReadOnlyList<CurvesPlusPreset> userPresets = manager.LoadUserPresets ();
			Assert.Single (userPresets);
			Assert.Equal (200, userPresets[0].ControlPoints[1][128]);

			Assert.True (manager.DeleteUserPreset (saved));
			Assert.Empty (manager.LoadUserPresets ());
		} finally {
			if (Directory.Exists (tempDir))
				Directory.Delete (tempDir, recursive: true);
		}
	}

	private static byte[] BuildAcvV4 ((ushort Y, ushort X)[][] curves)
	{
		using MemoryStream ms = new ();
		WriteU16 (ms, 4);
		WriteU16 (ms, (ushort) curves.Length);
		foreach (var curve in curves) {
			WriteU16 (ms, (ushort) curve.Length);
			foreach ((ushort y, ushort x) in curve) {
				WriteU16 (ms, y);
				WriteU16 (ms, x);
			}
		}
		return ms.ToArray ();

		static void WriteU16 (Stream s, ushort v)
		{
			Span<byte> buf = stackalloc byte[2];
			BinaryPrimitives.WriteUInt16BigEndian (buf, v);
			s.Write (buf);
		}
	}
}
