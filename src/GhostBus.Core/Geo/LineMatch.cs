namespace GhostBus.Core.Geo;

/// <summary>Where a point falls on a route line.</summary>
/// <param name="AlongMetres">Distance travelled along the line.</param>
/// <param name="OffsetMetres">Distance between the point and the line.</param>
public readonly record struct LineMatch(double AlongMetres, double OffsetMetres);
