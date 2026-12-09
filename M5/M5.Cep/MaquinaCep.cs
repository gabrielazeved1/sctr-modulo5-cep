using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using M5.Cep.Logica;
using M5.Cep.Threads;
using M5.Comum;

namespace M5.Cep;

public enum EstadoCep
{
    E1Inicializacao,
    E2Erro,
    E3Pronto,
    E4Operando,
    E5Encerrando,
    E6Encerrado,
}

public sealed class MaquinaCep
{
    private readonly ConfiguracaoCep _config;
    private readonly Action<string> _avisar;
    private readonly bool _gravarLog;
    private readonly bool _logCompleto;
    private readonly Func<UdpClient> _abrirSocketEnvio;

    private readonly object _trava = new();
    private volatile EstadoCep _estado = EstadoCep.E1Inicializacao;

    private UdpClient? _socketRecepcao;
    private UdpClient? _socketEnvio;
    private T1Recepcao? _t1;
    private T2Regra1? _t2;
    private T3Regra2? _t3;
    private T4Envio? _t4;
    private RegistroLog? _log;

    // o numMsg fica aqui porque continua subindo depois de parar e iniciar de novo
    private long _numMsg;

    private readonly Action<string> _aoEnviar;

    private readonly ControleNumPct _controle;
    private readonly BlockingCollection<PacoteEvento> _filaQuedas = new();
    private readonly BlockingCollection<PacoteEvento> _filaRetomadas = new();

    private readonly TabelaAlarmes _tabela;
    private readonly BlockingCollection<MensagemSaida> _filaSaida = new();

    public MaquinaCep(ConfiguracaoCep config, Action<string> avisar,
        bool gravarLog = false, bool logCompleto = false, Func<UdpClient>? abrirSocketEnvio = null,
        Action<string>? aoEnviar = null)
    {
        _config = config;
        _avisar = avisar;
        _aoEnviar = aoEnviar ?? (_ => { });
        _gravarLog = gravarLog;
        _logCompleto = logCompleto;
        _abrirSocketEnvio = abrirSocketEnvio ?? (() => new UdpClient { EnableBroadcast = true });
        _controle = new ControleNumPct(config.CasasEsperadas, config.JanelaConferencia, config.JanelaPerdidos);
        _tabela = new TabelaAlarmes(config);
    }

    public EstadoCep Estado => _estado;

    public string IdSessao { get; private set; } = "";

    public string CausaErro { get; private set; } = "";

    public int PortaRecepcaoAberta => (_socketRecepcao?.Client.LocalEndPoint as IPEndPoint)?.Port ?? 0;

    public RetratoRecepcao? Retrato => _t1?.Retrato;

    public RetratoEnvio? RetratoEnvio => _t4?.Retrato ?? _envioAnterior;

    private RetratoEnvio? _envioAnterior;

    public IReadOnlyList<JanelaRecepcao> JanelasRecepcao =>
        _t1?.Retrato?.Janelas ?? (_t1 is null ? _janelasAnteriores : null) ?? Array.Empty<JanelaRecepcao>();

    private IReadOnlyList<JanelaRecepcao>? _janelasAnteriores;

    private MedidorProcessador? _medidor;

    public IReadOnlyList<ResumoAlarme> Alarmes() => _tabela.Alarmes();

    public IReadOnlyList<RegistroHistorico> Historico() => _tabela.Historico();

    public double? UltimaLatenciaMs => _tabela.UltimaLatenciaMs;

    public ResumoLatencia Latencias() => _tabela.Latencias();

    public ConfiguracaoCep Configuracao => _config;

    public void RegistrarNoLog(string linha)
    {
        lock (_trava)
            _log?.Escrever(linha);
    }

    public void Inicializar()
    {
        lock (_trava)
        {
            if (_estado != EstadoCep.E1Inicializacao) return;

            if (IdSessao.Length == 0)
                IdSessao = Guid.NewGuid().ToString();

            try
            {
                _socketRecepcao = new UdpClient(new IPEndPoint(IPAddress.Loopback, _config.PortaRecepcao));
                _socketRecepcao.Client.ReceiveBufferSize = _config.BufferRecepcaoBytes;
                _socketRecepcao.Client.ReceiveTimeout = 200;

                _socketEnvio = _abrirSocketEnvio();
            }
            catch (SocketException erro)
            {
                FecharSockets();
                IrParaErro($"falha ao abrir o socket: {erro.Message}");
                return;
            }

            _estado = EstadoCep.E3Pronto;
            _avisar($"5a: pronto (sessão {IdSessao}); recepção em 127.0.0.1:{_config.PortaRecepcao}; " +
                    $"envio ao m3 em {_config.EnderecoBroadcast}:{_config.PortaModuloTres}. comandos: iniciar | sair");
        }
    }

    public void TentarNovamente()
    {
        lock (_trava)
        {
            if (_estado != EstadoCep.E2Erro) return;
            _estado = EstadoCep.E1Inicializacao;
        }
        Inicializar();
    }

    public void Iniciar()
    {
        lock (_trava)
        {
            if (_estado != EstadoCep.E3Pronto) return;

            // ignora o que chegou com o 5a parado, senao os pulos de numPct virariam perdidos falsos
            _controle.Zerar();
            int descartados = EsvaziarBufferDoSocket();
            _tabela.ZerarLatencias();

            _log = _gravarLog ? new RegistroLog("recepcao") : null;
            _medidor = new MedidorProcessador();
            _t1 = new T1Recepcao(_config, _controle, _filaQuedas, _filaRetomadas, _log, _logCompleto, NotificarFalha,
                _medidor);
            _t2 = new T2Regra1(_tabela, _filaQuedas, _filaSaida, _config.EsperaT2, _config.TamanhoLote);
            _t3 = new T3Regra2(_tabela, _filaRetomadas, _filaSaida, _config.EsperaT2, _config.TamanhoLote);
            _t4 = new T4Envio(_config, IdSessao, () => Interlocked.Increment(ref _numMsg), _filaSaida,
                _socketEnvio!, AoEnviar, _avisar);
            _estado = EstadoCep.E4Operando;

            // a t4 sobe primeiro para o INICIO_SESSAO sair antes de tudo, e a t1 por ultimo, com as regras ja esperando
            _t4.Iniciar();
            _t2.Iniciar();
            _t3.Iniciar();
            _t1.Iniciar(_socketRecepcao!);

            _avisar($"5a: operando (descartados {descartados} pacotes acumulados enquanto estava parado)" +
                    (_log is null ? "" : $"; log em {_log.Caminho}"));
        }
    }

    private void AoEnviar(string linha)
    {
        _aoEnviar(linha);
        RegistrarNoLog($"{DateTime.Now:HH:mm:ss.fff};enviado;{linha.Trim()}");
    }

    private int EsvaziarBufferDoSocket()
    {
        var origem = new IPEndPoint(IPAddress.Any, 0);
        int descartados = 0;
        while (_socketRecepcao!.Available > 0)
        {
            _socketRecepcao.Receive(ref origem);
            descartados++;
        }
        return descartados;
    }

    public void Parar() => Encerrar(EstadoCep.E3Pronto, causa: null);

    public void Sair()
    {
        lock (_trava)
        {
            if (_estado == EstadoCep.E3Pronto || _estado == EstadoCep.E2Erro)
            {
                FecharSockets();
                _estado = EstadoCep.E6Encerrado;
                _avisar("5a: encerrado");
                return;
            }
        }
        Encerrar(EstadoCep.E6Encerrado, causa: null);
    }

    // precisa ser outra thread porque o encerramento espera a t1, e ela nao pode esperar a si mesma
    public void NotificarFalha(Exception erro)
    {
        lock (_trava)
            if (_estado != EstadoCep.E4Operando) return;

        new Thread(() => Encerrar(EstadoCep.E2Erro, $"falha no socket de recepção: {erro.Message}"))
        {
            IsBackground = true,
            Name = "tratamento de falha",
        }.Start();
    }

    private void Encerrar(EstadoCep destino, string? causa)
    {
        T1Recepcao? t1;
        T2Regra1? t2;
        T3Regra2? t3;
        T4Envio? t4;
        lock (_trava)
        {
            if (_estado != EstadoCep.E4Operando) return;
            _estado = EstadoCep.E5Encerrando;
            (t1, t2, t3, t4) = (_t1, _t2, _t3, _t4);
        }

        // a t1 para primeiro para nada novo entrar, depois as regras
        t1?.Parar();
        t2?.Parar();
        t3?.Parar();
        _janelasAnteriores = t1?.Retrato?.Janelas;

        lock (_trava)
        {
            while (_filaQuedas.TryTake(out _)) { }
            while (_filaRetomadas.TryTake(out _)) { }

            foreach (var fim in _tabela.EncerrarTodos(DateTime.UtcNow))
                _filaSaida.Add(fim);
        }

        // sem a trava porque a t4 grava no log, que usa a mesma trava
        t4?.Parar(_config.EsperaMaximaT4);
        if (t4 is not null) _envioAnterior = t4.Retrato;

        lock (_trava)
        {
            while (_filaSaida.TryTake(out _)) { }

            string resumo = MontarResumo(t1?.Retrato, _tabela.Latencias(), _envioAnterior, _medidor);
            foreach (var linha in resumo.Split('\n'))
                _log?.Escrever($"# {linha}");
            _avisar(resumo);

            _log?.Dispose();
            _log = null;
            (_t1, _t2, _t3, _t4) = (null, null, null, null);

            if (destino == EstadoCep.E3Pronto)
            {
                _estado = EstadoCep.E3Pronto;
                _avisar("5a: parado. comandos: iniciar | sair");
            }
            else if (destino == EstadoCep.E6Encerrado)
            {
                FecharSockets();
                _estado = EstadoCep.E6Encerrado;
                _avisar("5a: encerrado");
            }
            else
            {
                FecharSockets();
                IrParaErro(causa ?? "falha");
            }
        }
    }

    private string MontarResumo(RetratoRecepcao? retrato, ResumoLatencia latencias, RetratoEnvio? envio,
        MedidorProcessador? medidor)
    {
        if (retrato is null || retrato.Segundos == 0)
            return "5a: resumo da operação: menos de 1 s, nada medido";

        double perdidosPorcentagem = 100.0 * retrato.PerdidosTotal / Math.Max(1, retrato.RecebidosTotal + retrato.PerdidosTotal);
        var cultura = CultureInfo.GetCultureInfo("pt-BR");
        return string.Format(cultura,
            "5a: resumo da operação ({0:N0} s):\n" +
            "  recebidos {1:N0} (média {2:N0}/s; menor segundo {3:N0}, maior {4:N0})\n" +
            "  perdidos {5:N0} ({6:N3}%); inválidos {7:N0}\n" +
            "  máximos: fila de quedas {8:N0}, fila de retomadas {9:N0}, socket {10:N0} bytes\n" +
            "  alarmes {11:N0}; latência máxima {12:N1} ms, média {13:N1} ms\n" +
            "  enviados ao m3: {14:N0} mensagens, {15:N0} partes, {16:N0} erros\n" +
            "  processador: média {17:N1}% da máquina ({18} núcleos)",
            retrato.Segundos, retrato.RecebidosTotal, (double)retrato.RecebidosTotal / retrato.Segundos,
            retrato.MenorSegundo, retrato.MaiorSegundo,
            retrato.PerdidosTotal, perdidosPorcentagem, retrato.InvalidosTotal,
            retrato.MaximoFilaQuedas, retrato.MaximoFilaRetomadas, retrato.MaximoBytesNoSocket,
            latencias.Quantidade, latencias.MaximaMs, latencias.MediaMs,
            envio?.Mensagens ?? 0, envio?.Partes ?? 0, envio?.Erros ?? 0,
            medidor?.Media() ?? 0, medidor?.Nucleos ?? Environment.ProcessorCount);
    }

    // chamado com a trava pega
    private void IrParaErro(string causa)
    {
        CausaErro = causa;
        _estado = EstadoCep.E2Erro;
        _avisar($"5a: ERRO: {causa}. comandos: tentar | sair");
    }

    // chamado com a trava pega
    private void FecharSockets()
    {
        _socketRecepcao?.Dispose();
        _socketEnvio?.Dispose();
        _socketRecepcao = null;
        _socketEnvio = null;
    }
}
