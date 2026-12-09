namespace M5.Comum;

// as casas a ate R de um ponto estao na celula dele ou nas 8 em volta
public sealed class GradeCelulas
{
    private readonly double _lado;

    private readonly Dictionary<(int Coluna, int Linha), List<(int Id, double X, double Y)>> _celulas = new();

    public GradeCelulas(double ladoMetros)
    {
        if (ladoMetros <= 0) throw new ArgumentOutOfRangeException(nameof(ladoMetros));
        _lado = ladoMetros;
    }

    public double Lado => _lado;

    private (int Coluna, int Linha) CalcularCelula(double x, double y) =>
        ((int)Math.Floor(x / _lado), (int)Math.Floor(y / _lado));

    public void Inserir(int id, double x, double y)
    {
        var celula = CalcularCelula(x, y);

        if (!_celulas.TryGetValue(celula, out var casasDaCelula))
        {
            casasDaCelula = new List<(int, double, double)>();
            _celulas[celula] = casasDaCelula;
        }
        casasDaCelula.Add((id, x, y));
    }

    public bool Remover(int id, double x, double y) =>
        _celulas.TryGetValue(CalcularCelula(x, y), out var casasDaCelula)
        && casasDaCelula.RemoveAll(casa => casa.Id == id) > 0;

    public IEnumerable<int> Vizinhos(double x, double y, double raio)
    {
        var (colunaCentro, linhaCentro) = CalcularCelula(x, y);

        int alcance = (int)Math.Ceiling(raio / _lado);

        double raioAoQuadrado = raio * raio;

        for (int coluna = colunaCentro - alcance; coluna <= colunaCentro + alcance; coluna++)
            for (int linha = linhaCentro - alcance; linha <= linhaCentro + alcance; linha++)
                if (_celulas.TryGetValue((coluna, linha), out var casasDaCelula))
                    foreach (var casa in casasDaCelula)
                    {
                        double dx = casa.X - x;
                        double dy = casa.Y - y;
                        if (dx * dx + dy * dy <= raioAoQuadrado)
                            yield return casa.Id;
                    }
    }
}
