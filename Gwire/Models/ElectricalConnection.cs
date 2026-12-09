using Gwire.Models.Base;
using Gwire.Models.Pairs;
using System.Numerics;

namespace Gwire.Models;

/// <summary>
/// A physical internal connection shared by path tracing and signal calculation.
/// A null Pair represents a wire, contact, or a resistive segment of a potentiometer
/// (then Potentiometer is set).
/// </summary>
public record ElectricalConnection(ConnectionPoint From, ConnectionPoint To, ConnectionPair? Pair = null, double Resistance = 0,
    Potentiometer? Potentiometer = null)
{
    public Complex? GetImpedance(double frequency) => Pair is null
        ? new Complex(Resistance, 0) : Pair.GetImpedance(frequency);

    /// <summary>
    /// Share of the signal this element passes from one of its points to the other, given the
    /// impedance from its output to Ground: Z_after / (Z + Z_after). Wires pass everything.
    /// </summary>
    public Complex GetTransfer(double frequency, Complex impedanceAfter) =>
        GetTransfer(GetImpedance(frequency) ?? Complex.Zero, impedanceAfter);

    /// <summary>
    /// Share of the signal an impedance passes, given the impedance after it: Z_after / (Z + Z_after).
    /// </summary>
    public static Complex GetTransfer(Complex impedance, Complex impedanceAfter)
    {
        if (impedance.Magnitude < 1e-9)
        {
            return Complex.One;
        }
        var total = impedance + impedanceAfter;
        return total.Magnitude > 0 ? impedanceAfter / total : Complex.Zero;
    }
}
