using Avalonia.Media.Imaging;
using M5.Comum;

namespace M5.Gerador.Tela;

public sealed record PedacoRuas(int Zoom, int X, int Y, double LatNorte, double LatSul, double LonOeste, double LonLeste)
{
    public string Url => $"https://tile.openstreetmap.org/{Zoom}/{X}/{Y}.png";

    public string Caminho(string pasta) => Path.Combine(pasta, "osm", Zoom.ToString(), X.ToString(), $"{Y}.png");
}

public static class MosaicoRuas
{
    public static PedacoRuas Pedaco(int zoom, int x, int y) =>
        new(zoom, x, y, Latitude(zoom, y), Latitude(zoom, y + 1), Longitude(zoom, x), Longitude(zoom, x + 1));

    public static (double X, double Y) Posicao(double lat, double lon, int zoom)
    {
        double n = 1 << zoom;
        double latRad = lat * Math.PI / 180;
        double x = (lon + 180) / 360 * n;
        double y = (1 - Math.Log(Math.Tan(latRad) + 1 / Math.Cos(latRad)) / Math.PI) / 2 * n;
        return (x, y);
    }

    public static IReadOnlyList<PedacoRuas> CobrirRecorte(int zoom)
    {
        var (xOeste, yNorte) = Posicao(Recorte.LatMax, Recorte.LonMin, zoom);
        var (xLeste, ySul) = Posicao(Recorte.LatMin, Recorte.LonMax, zoom);
        var pedacos = new List<PedacoRuas>();
        for (int y = (int)Math.Floor(yNorte); y <= (int)Math.Floor(ySul); y++)
            for (int x = (int)Math.Floor(xOeste); x <= (int)Math.Floor(xLeste); x++)
                pedacos.Add(Pedaco(zoom, x, y));
        return pedacos;
    }

    private static double Longitude(int zoom, int x) => x / (double)(1 << zoom) * 360 - 180;

    private static double Latitude(int zoom, int y) =>
        Math.Atan(Math.Sinh(Math.PI * (1 - 2 * y / (double)(1 << zoom)))) * 180 / Math.PI;
}

public static class RuasOsm
{
    // o openstreetmap pede um identificador do programa
    private static readonly HttpClient Cliente = CriarCliente();

    public static async Task<IReadOnlyList<(PedacoRuas Pedaco, string Caminho)>> BaixarAsync(string pasta, int zoom,
        CancellationToken cancelar = default)
    {
        var guardadas = new List<(PedacoRuas, string)>();
        foreach (var pedaco in MosaicoRuas.CobrirRecorte(zoom))
        {
            string caminho = pedaco.Caminho(pasta);
            try
            {
                if (!File.Exists(caminho))
                {
                    byte[] bytes = await Cliente.GetByteArrayAsync(pedaco.Url, cancelar);
                    Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
                    await File.WriteAllBytesAsync(caminho, bytes, cancelar);
                }
                guardadas.Add((pedaco, caminho));
            }
            catch (Exception)
            {
            }
        }
        return guardadas;
    }

    public static IReadOnlyList<(PedacoRuas Pedaco, Bitmap Imagem)> Abrir(IEnumerable<(PedacoRuas Pedaco, string Caminho)> guardadas)
    {
        var abertas = new List<(PedacoRuas, Bitmap)>();
        foreach (var (pedaco, caminho) in guardadas)
        {
            try
            {
                abertas.Add((pedaco, new Bitmap(caminho)));
            }
            catch (Exception)
            {
            }
        }
        return abertas;
    }

    private static HttpClient CriarCliente()
    {
        var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        cliente.DefaultRequestHeaders.UserAgent.ParseAdd("M5-SCTR-trabalho-academico/1.0");
        return cliente;
    }
}
