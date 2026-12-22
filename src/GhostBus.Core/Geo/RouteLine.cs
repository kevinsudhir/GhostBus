namespace GhostBus.Core.Geo;

/// <summary>The path a bus follows, measured in metres from its first point.</summary>
public sealed class RouteLine
{
    /// <summary>Passes this much further away than the closest one are still considered.</summary>
    private const double OffsetToleranceMetres = 50;

    /// <summary>GPS noise can make a bus appear to move back by up to this much.</summary>
    private const double BackwardsToleranceMetres = 200;

    /// <summary>Matches closer together than this belong to the same pass along a street.</summary>
    private const double SamePassMetres = 200;

    private readonly GeoPoint[] _points;
    private readonly double[] _cumulativeMetres;

    public RouteLine(IReadOnlyList<GeoPoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < 2)
        {
            throw new ArgumentException("A route line needs at least two points.", nameof(points));
        }

        _points = [.. points];
        _cumulativeMetres = new double[_points.Length];
        for (var i = 1; i < _points.Length; i++)
        {
            _cumulativeMetres[i] = _cumulativeMetres[i - 1] + GeoMath.DistanceMetres(_points[i - 1], _points[i]);
        }
    }

    public IReadOnlyList<GeoPoint> Points => _points;

    public IReadOnlyList<double> CumulativeMetres => _cumulativeMetres;

    public double LengthMetres => _cumulativeMetres[^1];

    /// <summary>
    /// Finds where a point falls on the line. A route can use the same street more than once,
    /// so <paramref name="previousAlong"/> selects the pass that continues the journey.
    /// </summary>
    public LineMatch Nearest(GeoPoint point, double? previousAlong = null)
    {
        var passes = FindPasses(point);
        if (previousAlong is not { } previous)
        {
            return passes.MinBy(pass => pass.AlongMetres);
        }

        var ahead = passes.Where(pass => pass.AlongMetres >= previous - BackwardsToleranceMetres).ToList();
        return ahead.Count > 0
            ? ahead.MinBy(pass => pass.AlongMetres)
            : passes.MinBy(pass => pass.OffsetMetres);
    }

    /// <summary>The position a given distance along the line, kept within its two ends.</summary>
    public GeoPoint PointAt(double alongMetres)
    {
        var along = Math.Clamp(alongMetres, 0, LengthMetres);
        var found = Array.BinarySearch(_cumulativeMetres, along);
        if (found >= 0)
        {
            return _points[found];
        }

        var end = ~found;
        var start = end - 1;
        var fraction = (along - _cumulativeMetres[start]) / (_cumulativeMetres[end] - _cumulativeMetres[start]);

        return new GeoPoint(
            double.Lerp(_points[start].Lat, _points[end].Lat, fraction),
            double.Lerp(_points[start].Lon, _points[end].Lon, fraction));
    }

    /// <summary>One match for each separate time the line passes close to the point.</summary>
    private List<LineMatch> FindPasses(GeoPoint point)
    {
        var closest = FindClosestApproaches(point);
        var limit = closest.Min(match => match.OffsetMetres) + OffsetToleranceMetres;

        var passes = new List<LineMatch>();
        foreach (var match in closest.Where(match => match.OffsetMetres <= limit).OrderBy(match => match.OffsetMetres))
        {
            if (passes.TrueForAll(pass => Math.Abs(pass.AlongMetres - match.AlongMetres) >= SamePassMetres))
            {
                passes.Add(match);
            }
        }

        return passes;
    }

    /// <summary>Every place where the line stops approaching the point and starts moving away.</summary>
    private List<LineMatch> FindClosestApproaches(GeoPoint point)
    {
        var approaches = new List<LineMatch>();
        var lastSegment = _points.Length - 2;
        var stillApproaching = true;

        for (var i = 0; i <= lastSegment; i++)
        {
            var (fraction, offset) = Project(point, _points[i], _points[i + 1]);
            var closestIsInside = fraction is > 0 and < 1;
            var closestIsStart = fraction <= 0 && stillApproaching;
            var closestIsLineEnd = fraction >= 1 && i == lastSegment;

            if (closestIsInside || closestIsStart || closestIsLineEnd)
            {
                var along = double.Lerp(_cumulativeMetres[i], _cumulativeMetres[i + 1], fraction);
                approaches.Add(new LineMatch(along, offset));
            }

            stillApproaching = fraction >= 1;
        }

        return approaches;
    }

    /// <summary>
    /// Projects a point onto a segment using a flat map centred on the point.
    /// This is accurate to well under a metre at city distances.
    /// </summary>
    private static (double Fraction, double OffsetMetres) Project(GeoPoint point, GeoPoint start, GeoPoint end)
    {
        var metresPerDegreeLat = double.DegreesToRadians(1) * GeoMath.EarthRadiusMetres;
        var metresPerDegreeLon = metresPerDegreeLat * Math.Cos(double.DegreesToRadians(point.Lat));

        var startX = (start.Lon - point.Lon) * metresPerDegreeLon;
        var startY = (start.Lat - point.Lat) * metresPerDegreeLat;
        var segmentX = (end.Lon - start.Lon) * metresPerDegreeLon;
        var segmentY = (end.Lat - start.Lat) * metresPerDegreeLat;

        var lengthSquared = (segmentX * segmentX) + (segmentY * segmentY);
        var fraction = lengthSquared == 0
            ? 0
            : Math.Clamp(-((startX * segmentX) + (startY * segmentY)) / lengthSquared, 0, 1);

        var offsetX = startX + (fraction * segmentX);
        var offsetY = startY + (fraction * segmentY);

        return (fraction, Math.Sqrt((offsetX * offsetX) + (offsetY * offsetY)));
    }
}
