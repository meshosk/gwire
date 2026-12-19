namespace Gwire.Models.Signal;

/// <summary>
/// One coil's signal at a point.
/// </summary>
public readonly record struct PointSignal(SignalSpectrum Spectrum);
