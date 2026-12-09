namespace M5.Comum;

// projecao plana, num recorte de 5 km o erro é desprezivel
public static class Geo
{
    public const double MetrosPorGrau = 111_320.0;

    private static readonly double CossenoLatCentro = Math.Cos(Recorte.LatCentro * Math.PI / 180.0);

    public static (double X, double Y) ParaMetros(double lat, double lon) =>
        ((lon - Recorte.LonCentro) * MetrosPorGrau * CossenoLatCentro,
         (lat - Recorte.LatCentro) * MetrosPorGrau);

    public static (double Lat, double Lon) ParaGraus(double x, double y) =>
        (Recorte.LatCentro + y / MetrosPorGrau,
         Recorte.LonCentro + x / (MetrosPorGrau * CossenoLatCentro));

    public static double Distancia(double lat1, double lon1, double lat2, double lon2)
    {
        var (x1, y1) = ParaMetros(lat1, lon1);
        var (x2, y2) = ParaMetros(lat2, lon2);
        return Math.Sqrt((x1 - x2) * (x1 - x2) + (y1 - y2) * (y1 - y2));
    }
}
