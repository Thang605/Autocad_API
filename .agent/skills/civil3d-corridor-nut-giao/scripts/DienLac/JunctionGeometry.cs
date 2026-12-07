internal static class JunctionGeometry
{
    // Both vectors point away from the junction. A vehicle enters opposite the host vector.
    internal static bool TurnsRightFromHost(double hostX, double hostY, double branchX, double branchY)
    {
        return hostX * branchY - hostY * branchX > 0;
    }

    internal static double CommonCutStation(bool stationsDecreaseAway, IEnumerable<double> tangentStations)
    {
        return stationsDecreaseAway ? tangentStations.Min() : tangentStations.Max();
    }
}
