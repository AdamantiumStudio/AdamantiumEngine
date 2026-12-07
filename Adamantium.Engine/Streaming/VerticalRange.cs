namespace Adamantium.Engine.Streaming;

/// <summary>How low and how high what a cell holds reaches, along the partition's vertical axis - or out from a ball's
/// level of nought, for a partition of a ball.</summary>
public readonly record struct VerticalRange(double Low, double High);
