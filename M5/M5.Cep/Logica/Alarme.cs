// nao tem trava propria, quem protege é a TabelaAlarmes

using M5.Comum;

namespace M5.Cep.Logica;

public enum EstadoAlarme
{
    A1Candidato,
    A2Alarmando,
    A3Ativo,
    A4Atualizando,
    A5Encerrado,
    A6Descartado,
}

public enum TipoMensagem
{
    Alarme,
    Atualizacao,
    Fim,
}

public sealed record CasaAlarme(int Id, double Lat, double Lon);

// regra 1 vem das quedas, 2 das retomadas e 0 quando o 5a para
public sealed record MensagemSaida(
    TipoMensagem Tipo,
    int IdAlarme,
    int Regra,
    int CodEvento,
    IReadOnlyList<CasaAlarme> Casas,
    int QtdPacotes,
    double CentroLat,
    double CentroLon,
    double RaioMetros,
    DateTime Instante,
    double? LatenciaMs);

public sealed class Alarme
{
    private readonly Dictionary<int, CasaAlarme> _afetadas = new();

    private readonly HashSet<int> _retomadas = new();

    public long Ordem { get; }

    public EstadoAlarme Estado { get; set; } = EstadoAlarme.A1Candidato;

    public int IdAlarme { get; set; }

    public DateTime Inicio { get; private set; } = DateTime.MaxValue;

    public int QtdPacotes { get; set; }

    public DateTime Alarmado { get; set; }

    public Alarme(long ordem) => Ordem = ordem;

    public int CasasAfetadas => _afetadas.Count;

    public int CasasNaListaAtual => _afetadas.Count - _retomadas.Count;

    public int Retomadas => _retomadas.Count;

    public IEnumerable<CasaAlarme> TodasAfetadas => _afetadas.Values;

    public bool Cheio(int maximoCasas) => _afetadas.Count >= maximoCasas;

    public bool Contem(int idCasa) => _afetadas.ContainsKey(idCasa);

    public bool NaListaAtual(int idCasa) => _afetadas.ContainsKey(idCasa) && !_retomadas.Contains(idCasa);

    public void IncluirCasa(CasaAlarme casa, DateTime timestamp)
    {
        _afetadas[casa.Id] = casa;
        if (timestamp < Inicio) Inicio = timestamp;
    }

    public void AjustarInicio(DateTime inicioOutroGrupo)
    {
        if (inicioOutroGrupo < Inicio) Inicio = inicioOutroGrupo;
    }

    public bool MarcarRetomada(int idCasa) => _afetadas.ContainsKey(idCasa) && _retomadas.Add(idCasa);

    public void DesmarcarRetomada(int idCasa) => _retomadas.Remove(idCasa);

    public IReadOnlyList<CasaAlarme> ListaAtual() =>
        _afetadas.Values.Where(casa => !_retomadas.Contains(casa.Id)).OrderBy(casa => casa.Id).ToList();

    public (double Lat, double Lon, double RaioMetros) CentroERaio()
    {
        var lista = ListaAtual();
        if (lista.Count == 0) return (0, 0, 0);

        double latCentro = lista.Average(casa => casa.Lat);
        double lonCentro = lista.Average(casa => casa.Lon);
        double raio = lista.Max(casa => Geo.Distancia(latCentro, lonCentro, casa.Lat, casa.Lon));
        return (latCentro, lonCentro, Math.Ceiling(raio));
    }

    public MensagemSaida CriarMensagem(TipoMensagem tipo, int regra, int codEvento, DateTime agora,
        double? latenciaMs = null)
    {
        if (tipo == TipoMensagem.Fim)
            return new MensagemSaida(tipo, IdAlarme, regra, codEvento, Array.Empty<CasaAlarme>(),
                QtdPacotes, 0, 0, 0, agora, null);

        var (lat, lon, raio) = CentroERaio();
        return new MensagemSaida(tipo, IdAlarme, regra, codEvento, ListaAtual(), QtdPacotes,
            lat, lon, raio, agora, latenciaMs);
    }
}
