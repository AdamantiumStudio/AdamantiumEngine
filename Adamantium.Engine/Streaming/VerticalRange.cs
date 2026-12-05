namespace Adamantium.Engine.Streaming;

/// <summary>How low and how high what a cell holds reaches, along the partition's vertical axis.</summary>
internal readonly record struct VerticalRange(double Low, double High);
