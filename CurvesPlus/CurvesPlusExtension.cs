using Pinta.Core;

namespace Pinta.Effects.CurvesPlus;

[Mono.Addins.Extension]
public sealed class CurvesPlusExtension : IExtension
{
	public void Initialize ()
	{
		PintaCore.Effects.RegisterAdjustment (new CurvesPlusEffect (PintaCore.Services));
	}

	public void Uninitialize ()
	{
		PintaCore.Effects.UnregisterInstanceOfAdjustment<CurvesPlusEffect> ();
	}
}
