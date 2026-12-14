namespace Gwire.Models.Signal;

/// <summary>
/// One coil's signal at a point and what it means.
/// </summary>
public readonly record struct PointSignal(SignalRole Role, SignalSpectrum Spectrum);
