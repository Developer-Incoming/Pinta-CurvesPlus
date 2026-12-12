using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using Pinta.Effects.CurvesPlus.Core;

namespace Pinta.Effects.CurvesPlus.Presets;

public static class AcvPresetImporter
{
	public static CurvesPlusPreset LoadFromFile (string path)
	{
		byte[] bytes = File.ReadAllBytes (path);
		return Parse (bytes, Path.GetFileNameWithoutExtension (path));
	}

	public static CurvesPlusPreset Parse (ReadOnlySpan<byte> data, string name = "Photoshop Curve")
	{
		if (data.Length < 4)
			throw new InvalidDataException ("ACV file is too short.");

		int offset = 0;
		ushort version = ReadUInt16BigEndian (data, ref offset);
		if (version != 1 && version != 4)
			throw new InvalidDataException ($"Unsupported Photoshop ACV version {version}.");

		ushort curveCount = ReadUInt16BigEndian (data, ref offset);
		if (curveCount == 0 || curveCount > 32)
			throw new InvalidDataException ($"Invalid ACV curve count: {curveCount}.");

		List<SortedList<int, int>> curves = new (curveCount);
		for (int c = 0; c < curveCount; c++) {
			ushort pointCount = ReadUInt16BigEndian (data, ref offset);
			SortedList<int, int> points = [];

			for (int p = 0; p < pointCount; p++) {
				// Photoshop .acv stores (output Y, input X) in big-endian uint16 pairs.
				ushort yRaw = ReadUInt16BigEndian (data, ref offset);
				ushort xRaw = ReadUInt16BigEndian (data, ref offset);

				if (version == 1 && (xRaw > 255 || yRaw > 255))
					continue;

				int x = Math.Clamp ((int) xRaw, 0, 255);
				int y = Math.Clamp ((int) yRaw, 0, 255);
				points[x] = y;
			}

			if (points.Count == 0) {
				points[0] = 0;
				points[255] = 255;
			}
			curves.Add (points);
		}

		return BuildPresetFromValueAndRgb (curves, CurveDrawMode.Spline, name);
	}

	internal static CurvesPlusPreset BuildPresetFromValueAndRgb (
		IReadOnlyList<SortedList<int, int>> curves,
		CurveDrawMode drawMode,
		string name)
	{
		SortedList<int, int> master = curves.Count > 0 ? curves[0] : CurveEvaluator.CreateDefaultCurve ();
		bool masterChanged = !IsIdentityCurve (master, drawMode);

		if (curves.Count >= 4) {
			bool rgbChanged = !IsIdentityCurve (curves[1], drawMode)
				|| !IsIdentityCurve (curves[2], drawMode)
				|| !IsIdentityCurve (curves[3], drawMode);

			if (rgbChanged) {
				SortedList<int, int>[] rgbCurves;
				if (!masterChanged) {
					rgbCurves = [
						new SortedList<int, int> (curves[1]),
						new SortedList<int, int> (curves[2]),
						new SortedList<int, int> (curves[3]),
					];
				} else {
					byte[] masterLut = CurveEvaluator.Evaluate (master, drawMode);
					rgbCurves = new SortedList<int, int>[3];
					for (int c = 0; c < 3; c++) {
						byte[] channelLut = CurveEvaluator.Evaluate (curves[c + 1], drawMode);
						byte[] composed = new byte[CurveEvaluator.EntryCount];
						for (int x = 0; x < CurveEvaluator.EntryCount; x++)
							composed[x] = masterLut[channelLut[x]];

						rgbCurves[c] = drawMode == CurveDrawMode.Pencil
							? CurveSimplifier.Simplify (composed, CurveDrawMode.Pencil)
							: CurveSimplifier.Simplify (composed, CurveDrawMode.Spline, tolerance: 1.5);
					}
				}

				return new CurvesPlusPreset {
					Name = name,
					Mode = ChannelMode.Rgb,
					DrawMode = drawMode,
					ControlPoints = rgbCurves,
				};
			}
		}

		return new CurvesPlusPreset {
			Name = name,
			Mode = ChannelMode.L,
			DrawMode = drawMode,
			ControlPoints = [new SortedList<int, int> (master)],
		};
	}

	private static bool IsIdentityCurve (SortedList<int, int> points, CurveDrawMode drawMode)
		=> CurveEvaluator.IsIdentityLut (CurveEvaluator.Evaluate (points, drawMode));

	private static ushort ReadUInt16BigEndian (ReadOnlySpan<byte> data, ref int offset)
	{
		if (offset + 2 > data.Length)
			throw new InvalidDataException ("Unexpected end of ACV file.");

		ushort value = BinaryPrimitives.ReadUInt16BigEndian (data.Slice (offset, 2));
		offset += 2;
		return value;
	}
}
