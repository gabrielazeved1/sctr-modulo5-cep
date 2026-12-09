namespace M5.Cep.Logica;

public enum TipoEnvio
{
    InicioSessao,
    Alarme,
    Atualizacao,
    Fim,
    Sessao,
}

public sealed record EnvioPronto(TipoEnvio Tipo, MensagemSaida? Mensagem, IReadOnlyList<int> IdsAlarmesAtivos);

public sealed class FilaSaida
{
    private sealed class SituacaoAlarme
    {
        public required MensagemSaida Ultima;
        public DateTime UltimoEnvio;
        public MensagemSaida? Pendente;
    }

    private readonly TimeSpan _intervaloAtualizacao;
    private readonly TimeSpan _periodoEstado;

    private readonly SortedDictionary<int, SituacaoAlarme> _alarmes = new();
    private readonly Queue<EnvioPronto> _imediatas = new();
    private DateTime _proximaSessao = DateTime.MaxValue;

    public FilaSaida(TimeSpan intervaloAtualizacao, TimeSpan periodoEstado)
    {
        _intervaloAtualizacao = intervaloAtualizacao;
        _periodoEstado = periodoEstado;
    }

    public IReadOnlyList<int> AlarmesAtivos => _alarmes.Keys.ToList();

    public bool TemPendencias => _imediatas.Count > 0 || _alarmes.Values.Any(alarme => alarme.Pendente is not null);

    public void IniciarSessao(DateTime agora)
    {
        _imediatas.Enqueue(new EnvioPronto(TipoEnvio.InicioSessao, null, Array.Empty<int>()));
        _proximaSessao = agora + _periodoEstado;
    }

    public void Receber(MensagemSaida mensagem, DateTime agora)
    {
        switch (mensagem.Tipo)
        {
            case TipoMensagem.Alarme:
                _alarmes[mensagem.IdAlarme] = new SituacaoAlarme { Ultima = mensagem, UltimoEnvio = agora };
                _imediatas.Enqueue(new EnvioPronto(TipoEnvio.Alarme, mensagem, Array.Empty<int>()));
                break;

            case TipoMensagem.Atualizacao:
                if (_alarmes.TryGetValue(mensagem.IdAlarme, out var situacao))
                    situacao.Pendente = mensagem;
                break;

            case TipoMensagem.Fim:
                // o FIM descarta a atualizacao que estava esperando
                _alarmes.Remove(mensagem.IdAlarme);
                _imediatas.Enqueue(new EnvioPronto(TipoEnvio.Fim, mensagem, Array.Empty<int>()));
                break;
        }
    }

    public List<EnvioPronto> Prontas(DateTime agora)
    {
        var prontas = new List<EnvioPronto>();
        while (_imediatas.Count > 0)
            prontas.Add(_imediatas.Dequeue());

        foreach (var situacao in _alarmes.Values)
        {
            TimeSpan semMensagem = agora - situacao.UltimoEnvio;

            if (situacao.Pendente is not null && semMensagem >= _intervaloAtualizacao)
            {
                prontas.Add(new EnvioPronto(TipoEnvio.Atualizacao, situacao.Pendente, Array.Empty<int>()));
                situacao.Ultima = situacao.Pendente;
                situacao.Pendente = null;
                situacao.UltimoEnvio = agora;
            }
            else if (situacao.Pendente is null && semMensagem >= _periodoEstado)
            {
                // alarme parado ha 10 s é reenviado inteiro, caso alguma parte tenha se perdido
                var reenvio = situacao.Ultima with { Tipo = TipoMensagem.Atualizacao };
                prontas.Add(new EnvioPronto(TipoEnvio.Atualizacao, reenvio, Array.Empty<int>()));
                situacao.UltimoEnvio = agora;
            }
        }

        if (agora >= _proximaSessao)
        {
            prontas.Add(new EnvioPronto(TipoEnvio.Sessao, null, AlarmesAtivos));
            _proximaSessao += _periodoEstado;
            if (_proximaSessao <= agora) _proximaSessao = agora + _periodoEstado;
        }

        return prontas;
    }
}
