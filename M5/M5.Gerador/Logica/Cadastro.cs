// gerado uma vez e depois so lido, por isso nao tem trava

using M5.Comum;

namespace M5.Gerador.Logica;

public sealed class Cadastro
{
    private readonly double[] _lat;
    private readonly double[] _lon;
    private readonly double[] _x;
    private readonly double[] _y;
    private readonly GradeCelulas _grade;

    public int Quantidade { get; }

    public Cadastro(int quantidade, int semente, double ladoGradeMetros)
    {
        if (quantidade <= 0) throw new ArgumentOutOfRangeException(nameof(quantidade));

        Quantidade = quantidade;
        _lat = new double[quantidade];
        _lon = new double[quantidade];
        _x = new double[quantidade];
        _y = new double[quantidade];
        _grade = new GradeCelulas(ladoGradeMetros);

        var sorteio = new Random(semente);

        for (int indice = 0; indice < quantidade; indice++)
        {
            int idCasa = indice + 1;

            double lat = Recorte.LatMin + sorteio.NextDouble() * (Recorte.LatMax - Recorte.LatMin);
            double lon = Recorte.LonMin + sorteio.NextDouble() * (Recorte.LonMax - Recorte.LonMin);
            var (x, y) = Geo.ParaMetros(lat, lon);

            _lat[indice] = lat;
            _lon[indice] = lon;
            _x[indice] = x;
            _y[indice] = y;
            _grade.Inserir(idCasa, x, y);
        }
    }
    
    public double Lat(int idCasa) => _lat[idCasa - 1];

    public double Lon(int idCasa) => _lon[idCasa - 1];

    public (double X, double Y) PosicaoMetros(int idCasa) => (_x[idCasa - 1], _y[idCasa - 1]);

    public int[] CasasNoCirculo(double lat, double lon, double raioMetros)
    {
        var (x, y) = Geo.ParaMetros(lat, lon);

        var ids = _grade.Vizinhos(x, y, raioMetros).ToArray();
        Array.Sort(ids);
        return ids;
    }

    public PacoteEvento CriarPacote(int idCasa, int codEvento, int numPct) =>
        new(idCasa, codEvento, Lat(idCasa), Lon(idCasa), DateTime.UtcNow, numPct);
}
