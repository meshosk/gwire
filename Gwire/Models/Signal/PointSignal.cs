namespace Gwire.Models.Signal;

/// <summary>
/// One coil's signal at a point; Spectrum is meaningless for <see cref="SignalRole.Return"/>.
/// </summary>
public readonly record struct PointSignal(SignalRole Role, SignalSpectrum Spectrum);
