// a t2 e a t3 mexem aqui ao mesmo tempo, entao tudo passa pela trava e a tela so le copias

using M5.Comum;

namespace M5.Cep.Logica;

public sealed record ResumoAlarme(int IdAlarme, int CasasAfetadas, int CasasNaListaAtual, int Retomadas, int QtdPacotes,
    double CentroLat, double CentroLon, double RaioMetros, DateTime Desde);

public sealed record RegistroHistorico(int IdAlarme, int Casas, DateTime Inicio, DateTime Fim, string Motivo);

public sealed record ResumoLatencia(int Quantidade, double MaximaMs, double MediaMs);

public sealed class TabelaAlarmes
{
    private readonly object _trava = new();
    private readonly Agrupamento _agrupamento;
    private readonly double _porcentagem;

    private readonly List<RegistroHistorico> _historico = new();
    private double? _ultimaLatenciaMs;

    private int _quantidadeAlarmes;
    private double _somaLatenciasMs;
    private double _maximaLatenciaMs;

    public TabelaAlarmes(ConfiguracaoCep config)
    {
        _agrupamento = new Agrupamento(config);
        _porcentagem = config.PorcentagemRetomadas;
    }

    public List<MensagemSaida> Queda(PacoteEvento pacote, DateTime agora)
    {
        lock (_trava)
        {
            var mensagens = _agrupamento.Queda(pacote.IdCasa, pacote.Lat, pacote.Lon, pacote.Timestamp, agora);
            foreach (var mensagem in mensagens)
            {
                if (mensagem.Tipo != TipoMensagem.Alarme || mensagem.LatenciaMs is not double latencia) continue;
                _ultimaLatenciaMs = latencia;
                _quantidadeAlarmes++;
                _somaLatenciasMs += latencia;
                _maximaLatenciaMs = Math.Max(_maximaLatenciaMs, latencia);
            }
            return mensagens;
        }
    }

    public MensagemSaida? Retomada(PacoteEvento pacote, DateTime agora)
    {
        lock (_trava)
        {
            Alarme? alarme = _agrupamento.AlarmeAtivoDaCasa(pacote.IdCasa);
            var mensagem = Encerramento.Retomada(_agrupamento, pacote.IdCasa, _porcentagem, agora);
            if (mensagem?.Tipo == TipoMensagem.Fim && alarme is not null)
                _historico.Add(new RegistroHistorico(alarme.IdAlarme, alarme.CasasAfetadas, alarme.Alarmado, agora,
                    $"retomadas ({_porcentagem:0}%)"));
            return mensagem;
        }
    }

    public List<MensagemSaida> Atualizacoes(DateTime agora)
    {
        lock (_trava)
            return _agrupamento.Atualizacoes(agora);
    }

    public void Expirar(DateTime agora)
    {
        lock (_trava)
            _agrupamento.Expirar(agora);
    }

    // candidatos somem sem aviso porque nunca foram enviados ao m3
    public List<MensagemSaida> EncerrarTodos(DateTime agora)
    {
        lock (_trava)
        {
            var ativos = _agrupamento.Grupos.Where(grupo => grupo.Estado == EstadoAlarme.A3Ativo).ToList();
            var fins = ativos.Select(grupo => grupo.CriarMensagem(TipoMensagem.Fim, regra: 0, codEvento: 0, agora)).ToList();
            foreach (var grupo in ativos)
                _historico.Add(new RegistroHistorico(grupo.IdAlarme, grupo.CasasAfetadas, grupo.Alarmado, agora, "parada do 5a"));
            _agrupamento.Limpar();
            return fins;
        }
    }

    public IReadOnlyList<ResumoAlarme> Alarmes()
    {
        lock (_trava)
            return _agrupamento.Grupos
                .Where(grupo => grupo.Estado == EstadoAlarme.A3Ativo)
                .OrderBy(grupo => grupo.IdAlarme)
                .Select(grupo =>
                {
                    var (lat, lon, raio) = grupo.CentroERaio();
                    return new ResumoAlarme(grupo.IdAlarme, grupo.CasasAfetadas, grupo.CasasNaListaAtual,
                        grupo.Retomadas, grupo.QtdPacotes, lat, lon, raio, grupo.Alarmado);
                })
                .ToList();
    }

    public IReadOnlyList<RegistroHistorico> Historico()
    {
        lock (_trava)
            return Enumerable.Reverse(_historico).ToList();
    }

    public double? UltimaLatenciaMs
    {
        get { lock (_trava) return _ultimaLatenciaMs; }
    }

    public ResumoLatencia Latencias()
    {
        lock (_trava)
            return new ResumoLatencia(_quantidadeAlarmes, _maximaLatenciaMs,
                _quantidadeAlarmes == 0 ? 0 : _somaLatenciasMs / _quantidadeAlarmes);
    }

    public void ZerarLatencias()
    {
        lock (_trava)
            (_quantidadeAlarmes, _somaLatenciasMs, _maximaLatenciaMs) = (0, 0, 0);
    }

    public int Candidatos()
    {
        lock (_trava)
            return _agrupamento.Grupos.Count(grupo => grupo.Estado == EstadoAlarme.A1Candidato);
    }
}
