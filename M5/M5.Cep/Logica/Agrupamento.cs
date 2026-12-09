// dbscan incremental, cada queda nova é encaixada nos grupos que ja existem sem recalcular tudo

using M5.Comum;

namespace M5.Cep.Logica;

public sealed class Agrupamento
{
    private readonly int _casasParaAlarme;
    private readonly double _raio;
    private readonly TimeSpan _janela;
    private readonly int _minimoVizinhas;
    private readonly int _maximoCasas;

    private readonly GradeCelulas _grade;
    private readonly Dictionary<int, (double X, double Y)> _naGrade = new();

    private readonly Dictionary<int, (CasaAlarme Casa, DateTime Timestamp)> _recentes = new();

    // guarda tambem as casas que ja voltaram, para saber quando uma delas cai de novo
    private readonly Dictionary<int, Alarme> _grupoDaCasa = new();

    private readonly List<Alarme> _grupos = new();

    private readonly Dictionary<Alarme, int> _alterados = new();

    private long _proximaOrdem = 1;
    private int _proximoIdAlarme = 1;

    public Agrupamento(ConfiguracaoCep config)
    {
        _casasParaAlarme = config.CasasParaAlarme;
        _raio = config.RaioVizinhancaMetros;
        _janela = config.JanelaTempo;
        _minimoVizinhas = config.MinimoVizinhas;
        _maximoCasas = config.MaximoCasasPorAlarme;
        _grade = new GradeCelulas(config.RaioVizinhancaMetros);
    }

    public IReadOnlyList<Alarme> Grupos => _grupos;

    public int QuedasRecentes => _recentes.Count;

    public Alarme? AlarmeAtivoDaCasa(int idCasa) =>
        _grupoDaCasa.TryGetValue(idCasa, out var grupo) && grupo.Estado == EstadoAlarme.A3Ativo ? grupo : null;

    public List<MensagemSaida> Queda(int idCasa, double lat, double lon, DateTime timestamp, DateTime agora)
    {
        var mensagens = new List<MensagemSaida>();

        Expirar(timestamp);

        if (_grupoDaCasa.TryGetValue(idCasa, out var grupoDaCasa))
        {
            grupoDaCasa.QtdPacotes++;
            if (grupoDaCasa.Estado == EstadoAlarme.A3Ativo && !grupoDaCasa.NaListaAtual(idCasa))
            {
                grupoDaCasa.DesmarcarRetomada(idCasa);
                ColocarNaGrade(idCasa, lat, lon);
                _alterados[grupoDaCasa] = 1;
            }
            return mensagens;
        }

        if (_recentes.ContainsKey(idCasa))
            return mensagens;

        var casa = new CasaAlarme(idCasa, lat, lon);
        ColocarNaGrade(idCasa, lat, lon);
        _recentes[idCasa] = (casa, timestamp);
        List<int> vizinhasDeC = Vizinhas(idCasa);

        var novasCentrais = new List<int>();
        if (vizinhasDeC.Count >= _minimoVizinhas) novasCentrais.Add(idCasa);
        foreach (int vizinha in vizinhasDeC)
            if (vizinha != idCasa && ContarVizinhas(vizinha, _minimoVizinhas + 1) == _minimoVizinhas)
                novasCentrais.Add(vizinha);

        var alcancaveis = new HashSet<Alarme>();
        foreach (int vizinha in vizinhasDeC)
            if (vizinha != idCasa && _grupoDaCasa.TryGetValue(vizinha, out var grupo) && EhCentral(vizinha))
                alcancaveis.Add(grupo);

        var uniao = new HashSet<Alarme>();
        foreach (int central in novasCentrais)
        {
            if (_grupoDaCasa.TryGetValue(central, out var grupoDaCentral)) uniao.Add(grupoDaCentral);
            foreach (int vizinha in Vizinhas(central))
                if (vizinha != central && _grupoDaCasa.TryGetValue(vizinha, out var grupo) && EhCentral(vizinha))
                    uniao.Add(grupo);
        }

        alcancaveis.RemoveWhere(AlarmeCheio);
        uniao.RemoveWhere(AlarmeCheio);
        var envolvidos = alcancaveis.Union(uniao).OrderBy(grupo => grupo.Ordem).ToList();

        // alarmes nunca se juntam porque o m3 ja desenhou cada um
        var alarmeAlvo = envolvidos.FirstOrDefault(grupo => grupo.Estado == EstadoAlarme.A3Ativo);
        if (alarmeAlvo is not null)
        {
            MoverParaGrupo(casa, timestamp, alarmeAlvo);
            alarmeAlvo.QtdPacotes++;
            UnirCandidatos(alarmeAlvo, uniao);
            AbsorverRuido(alarmeAlvo, novasCentrais);
            _alterados[alarmeAlvo] = 1;
            return mensagens;
        }

        var candidatoAlvo = envolvidos.FirstOrDefault(grupo => grupo.Estado == EstadoAlarme.A1Candidato);
        if (candidatoAlvo is not null)
        {
            UnirCandidatos(candidatoAlvo, uniao);
            MoverParaGrupo(casa, timestamp, candidatoAlvo);
            candidatoAlvo.QtdPacotes++;
            AbsorverRuido(candidatoAlvo, novasCentrais);
            if (DeveVirarAlarme(candidatoAlvo))
                AbrirAlarme(candidatoAlvo, timestamp, agora, mensagens);
            return mensagens;
        }

        if (novasCentrais.Count > 0)
        {
            var novo = new Alarme(_proximaOrdem++);
            _grupos.Add(novo);

            var casasDoGrupo = new HashSet<int>();
            foreach (int central in novasCentrais)
            {
                if (_recentes.ContainsKey(central)) casasDoGrupo.Add(central);
                foreach (int vizinha in Vizinhas(central))
                    if (_recentes.ContainsKey(vizinha)) casasDoGrupo.Add(vizinha);
            }
            foreach (int id in casasDoGrupo)
            {
                var (casaRecente, timestampRecente) = _recentes[id];
                MoverParaGrupo(casaRecente, timestampRecente, novo);
                novo.QtdPacotes++;
            }

            if (DeveVirarAlarme(novo))
                AbrirAlarme(novo, timestamp, agora, mensagens);
            return mensagens;
        }

        return mensagens;
    }

    public void Expirar(DateTime referencia)
    {
        // copia antes porque o laco remove itens da lista
        foreach (var (id, queda) in _recentes.ToList())
            if (referencia - queda.Timestamp > _janela)
            {
                _recentes.Remove(id);
                TirarDaGrade(id);
            }

        foreach (var grupo in _grupos.ToList())
            if (grupo.Estado == EstadoAlarme.A1Candidato && referencia - grupo.Inicio > _janela)
            {
                grupo.Estado = EstadoAlarme.A6Descartado;
                RemoverGrupo(grupo);
            }
    }

    public List<MensagemSaida> Atualizacoes(DateTime agora)
    {
        var mensagens = new List<MensagemSaida>();
        foreach (var (grupo, regra) in _alterados.OrderBy(item => item.Key.IdAlarme))
        {
            if (grupo.Estado != EstadoAlarme.A3Ativo) continue;
            grupo.Estado = EstadoAlarme.A4Atualizando;
            int codEvento = regra == 2 ? CodEvento.Retomada : CodEvento.Queda;
            mensagens.Add(grupo.CriarMensagem(TipoMensagem.Atualizacao, regra, codEvento, agora));
            grupo.Estado = EstadoAlarme.A3Ativo;
        }
        _alterados.Clear();
        return mensagens;
    }

    public void Limpar()
    {
        _alterados.Clear();
        foreach (var (id, posicao) in _naGrade.ToList())
            _grade.Remover(id, posicao.X, posicao.Y);
        _naGrade.Clear();
        _recentes.Clear();
        _grupoDaCasa.Clear();
        _grupos.Clear();
    }

    internal void TirarDaGrade(int idCasa)
    {
        if (_naGrade.Remove(idCasa, out var posicao))
            _grade.Remover(idCasa, posicao.X, posicao.Y);
    }

    internal void MarcarAlteradoPorRetomada(Alarme grupo) => _alterados[grupo] = 2;

    internal void RemoverGrupo(Alarme grupo)
    {
        _alterados.Remove(grupo);
        foreach (var casa in grupo.TodasAfetadas)
        {
            TirarDaGrade(casa.Id);
            _grupoDaCasa.Remove(casa.Id);
        }
        _grupos.Remove(grupo);
    }

    private void ColocarNaGrade(int idCasa, double lat, double lon)
    {
        if (_naGrade.ContainsKey(idCasa)) return;
        var (x, y) = Geo.ParaMetros(lat, lon);
        _grade.Inserir(idCasa, x, y);
        _naGrade[idCasa] = (x, y);
    }

    private List<int> Vizinhas(int idCasa)
    {
        var (x, y) = _naGrade[idCasa];
        return _grade.Vizinhos(x, y, _raio).ToList();
    }

    private int ContarVizinhas(int idCasa, int limite)
    {
        var (x, y) = _naGrade[idCasa];
        return _grade.Vizinhos(x, y, _raio).Take(limite).Count();
    }

    private bool EhCentral(int idCasa) =>
        _naGrade.ContainsKey(idCasa) && ContarVizinhas(idCasa, _minimoVizinhas) >= _minimoVizinhas;

    private bool AlarmeCheio(Alarme grupo) =>
        grupo.Estado == EstadoAlarme.A3Ativo && grupo.Cheio(_maximoCasas);

    private void MoverParaGrupo(CasaAlarme casa, DateTime timestamp, Alarme grupo)
    {
        _recentes.Remove(casa.Id);
        grupo.IncluirCasa(casa, timestamp);
        _grupoDaCasa[casa.Id] = grupo;
    }

    private void UnirCandidatos(Alarme destino, HashSet<Alarme> uniao)
    {
        var candidatos = uniao
            .Where(grupo => grupo != destino && grupo.Estado == EstadoAlarme.A1Candidato)
            .OrderBy(grupo => grupo.Ordem);

        foreach (var candidato in candidatos)
        {
            if (destino.CasasAfetadas + candidato.CasasAfetadas > _maximoCasas)
                continue;

            foreach (var casa in candidato.TodasAfetadas.ToList())
            {
                destino.IncluirCasa(casa, destino.Inicio);
                _grupoDaCasa[casa.Id] = destino;
            }
            destino.AjustarInicio(candidato.Inicio);
            destino.QtdPacotes += candidato.QtdPacotes;
            candidato.Estado = EstadoAlarme.A6Descartado;
            _grupos.Remove(candidato);
        }
    }

    // sem isso uma queda isolada que chegou cedo ficaria fora do grupo
    private void AbsorverRuido(Alarme grupo, List<int> novasCentrais)
    {
        foreach (int central in novasCentrais)
        {
            if (!_grupoDaCasa.TryGetValue(central, out var grupoDaCentral) || grupoDaCentral != grupo)
                continue;

            foreach (int vizinha in Vizinhas(central))
                if (_recentes.TryGetValue(vizinha, out var ruido) && grupo.CasasAfetadas < _maximoCasas)
                {
                    MoverParaGrupo(ruido.Casa, ruido.Timestamp, grupo);
                    grupo.QtdPacotes++;
                }
        }
    }

    private bool DeveVirarAlarme(Alarme candidato) =>
        candidato.CasasAfetadas >= _casasParaAlarme || Continuacao(candidato);

    private bool Continuacao(Alarme candidato)
    {
        foreach (var casa in candidato.TodasAfetadas)
        {
            if (!EhCentral(casa.Id)) continue;
            foreach (int vizinha in Vizinhas(casa.Id))
                if (_grupoDaCasa.TryGetValue(vizinha, out var grupo) && AlarmeCheio(grupo) && EhCentral(vizinha))
                    return true;
        }
        return false;
    }

    private void AbrirAlarme(Alarme grupo, DateTime timestampQueda, DateTime agora, List<MensagemSaida> mensagens)
    {
        grupo.Estado = EstadoAlarme.A2Alarmando;
        grupo.IdAlarme = _proximoIdAlarme++;
        grupo.Alarmado = agora;
        double latenciaMs = (agora - timestampQueda).TotalMilliseconds;
        mensagens.Add(grupo.CriarMensagem(TipoMensagem.Alarme, regra: 1, CodEvento.Queda, agora, latenciaMs));
        grupo.Estado = EstadoAlarme.A3Ativo;
    }
}
