using System.Net.Sockets;
using M5.Gerador.Logica;
using M5.Gerador.Rede;
using M5.Gerador.Threads;

namespace M5.Gerador;

public enum EstadoGerador
{
    G1Inicializacao,
    G2Erro,
    G3Operando,
    G4Encerrando,
    G5Encerrado,
}

public sealed class MaquinaGerador
{
    private readonly ConfiguracaoGerador _config;
    private readonly Func<IEnviador> _criarEnviador;
    private readonly Action<string> _avisar;

    private readonly object _trava = new();

    private Cadastro? _cadastro;
    private ContagemEventos? _contagem;
    private IEnviador[] _enviadoresTelemetria = Array.Empty<IEnviador>();
    private Telemetria? _telemetria;
    private GeradorAleatorio? _geradorAleatorio;

    private readonly Dictionary<int, Evento> _eventos = new();
    private int _ultimoNumeroEvento;

    private volatile EstadoGerador _estado = EstadoGerador.G1Inicializacao;

    public MaquinaGerador(ConfiguracaoGerador config, Func<IEnviador> criarEnviador, Action<string> avisar)
    {
        _config = config;
        _avisar = avisar;

        Descarte = new RegraDescarte(config.DescartarCadaPacotes, config.DescartarCadaRetomadas);
        _criarEnviador = Descarte.Ligada
            ? () => new EnviadorComDescarte(criarEnviador(), Descarte)
            : criarEnviador;
    }

    public RegraDescarte Descarte { get; }

    public EstadoGerador Estado => _estado;

    public string CausaErro { get; private set; } = "";

    public bool TelemetriaLigada => _telemetria?.Ligada ?? false;

    public int TelemetriaUltimoCiclo => _telemetria?.EnviadosUltimoCiclo ?? 0;

    public int CasasEmEvento => _contagem?.CasasEmEvento ?? 0;

    public ConfiguracaoGerador Configuracao => _config;

    public int CasasNoCirculo(double lat, double lon, double raioMetros) =>
        _cadastro?.CasasNoCirculo(lat, lon, raioMetros).Length ?? 0;

    public (bool Aceito, int CasasNoRaio, string Motivo) AvaliarPedido(PedidoEvento pedido)
    {
        if (_estado != EstadoGerador.G3Operando) return (false, 0, "o 5b não está operando");
        int casas = CasasNoCirculo(pedido.Lat, pedido.Lon, pedido.RaioMetros);
        if (EventosAtivos().Count >= _config.MaximoEventosAtivos)
            return (false, casas, $"limite de {_config.MaximoEventosAtivos} eventos ativos");
        if (casas == 0) return (false, 0, "nenhuma casa no círculo");
        if (pedido.Modo == ModoCasas.Todas)
            return casas > _config.MaximoCasasPorEvento
                ? (false, casas, $"acima de {_config.MaximoCasasPorEvento:N0} casas")
                : (true, casas, "");
        if (pedido.K <= 0) return (false, casas, "k precisa ser maior que zero");
        if (pedido.K > _config.MaximoCasasPorEvento) return (false, casas, $"k acima de {_config.MaximoCasasPorEvento:N0}");
        if (pedido.K > casas) return (false, casas, $"k maior que as {casas:N0} casas do círculo");
        return (true, casas, "");
    }

    public bool GerandoAleatorios => _geradorAleatorio?.EstaGerando ?? false;

    public void Inicializar()
    {
        lock (_trava)
        {
            if (_estado != EstadoGerador.G1Inicializacao)
                return;

            if (_cadastro is null)
            {
                _avisar($"5b: gerando o cadastro de {_config.QuantidadeCasas:N0} casas...");
                _cadastro = new Cadastro(_config.QuantidadeCasas, _config.SementeCadastro, _config.LadoGradeMetros);
                _contagem = new ContagemEventos(_config.QuantidadeCasas);
            }
            else
            {
                // o numPct continua de onde parou para o 5a nao achar que o 5b reiniciou
                _contagem!.ZerarContagens();
            }

            var enviadores = new List<IEnviador>();
            try
            {
                for (int i = 0; i < _config.ThreadsTelemetria; i++)
                    enviadores.Add(_criarEnviador());
            }
            catch (SocketException erro)
            {
                enviadores.ForEach(enviador => enviador.Dispose());
                IrParaErro($"falha ao abrir o socket: {erro.Message}");
                return;
            }

            _enviadoresTelemetria = enviadores.ToArray();
            _telemetria = new Telemetria(_cadastro, _contagem!, _enviadoresTelemetria,
                _config.PeriodoTelemetria, NotificarFalha);

            _estado = EstadoGerador.G3Operando;
            _telemetria.Iniciar();
            _avisar($"5b: operando; telemetria ligada ({_config.ThreadsTelemetria} threads, " +
                    $"a cada {_config.PeriodoTelemetria.TotalSeconds:0} s, porta {_config.PortaDestino})");
        }
    }

    public void TentarNovamente()
    {
        lock (_trava)
        {
            if (_estado != EstadoGerador.G2Erro) return;
            _estado = EstadoGerador.G1Inicializacao;
        }
        Inicializar();
    }

    public void LigarTelemetria()
    {
        lock (_trava)
            if (_estado == EstadoGerador.G3Operando) _telemetria?.Ligar();
    }

    public void DesligarTelemetria()
    {
        lock (_trava)
            if (_estado == EstadoGerador.G3Operando) _telemetria?.Desligar();
    }

    public ResultadoCriacao CriarEvento(PedidoEvento pedido)
    {
        Evento evento;
        lock (_trava)
        {
            if (_estado != EstadoGerador.G3Operando)
                return new ResultadoCriacao(false, "o 5b não está operando");
            if (_eventos.Count >= _config.MaximoEventosAtivos)
                return new ResultadoCriacao(false, $"já há {_config.MaximoEventosAtivos} eventos ativos");

            ResultadoEscolha escolha = EscolhaCasas.Escolher(_cadastro!, pedido,
                _config.MaximoCasasPorEvento, Random.Shared);
            if (!escolha.Aceito)
                return new ResultadoCriacao(false, escolha.Motivo);

            int numero = ++_ultimoNumeroEvento;
            evento = new Evento(numero, pedido, escolha.Casas, escolha.CasasNoRaio,
                _cadastro!, _contagem!, _criarEnviador, AoTerminarEvento, NotificarFalha);
            _eventos.Add(numero, evento);
            evento.Iniciar();
        }
        return new ResultadoCriacao(true, $"evento #{evento.Numero} criado ({evento.DescricaoCasas()})", evento.Numero);
    }

    public bool ApagarEvento(int numero)
    {
        lock (_trava)
        {
            if (!_eventos.TryGetValue(numero, out var evento)) return false;
            evento.PedirApagar();
            return true;
        }
    }

    public int ApagarTodos()
    {
        lock (_trava)
        {
            foreach (var evento in _eventos.Values)
                evento.PedirApagar();
            return _eventos.Count;
        }
    }

    public IReadOnlyList<Evento> EventosAtivos()
    {
        lock (_trava)
            return _eventos.Values.OrderBy(evento => evento.Numero).ToList();
    }

    public ResultadoCriacao IniciarAleatorio(PedidoAleatorio pedido)
    {
        lock (_trava)
        {
            if (_estado != EstadoGerador.G3Operando)
                return new ResultadoCriacao(false, "o 5b não está operando");
            if (_geradorAleatorio?.EstaGerando == true)
                return new ResultadoCriacao(false, "o gerador aleatório já está rodando");

            _geradorAleatorio = new GeradorAleatorio(pedido, _cadastro!, CriarEvento, _avisar, Random.Shared);
            _geradorAleatorio.Iniciar();
            return new ResultadoCriacao(true,
                $"gerador aleatório: {pedido.QuantidadeEventos} eventos e {pedido.QuedasIsoladas} quedas isoladas, " +
                $"1 a cada {pedido.Intervalo.TotalSeconds:0.##} s");
        }
    }

    private void AoTerminarEvento(Evento evento)
    {
        lock (_trava)
            _eventos.Remove(evento.Numero);
    }

    public void Sair()
    {
        List<Evento> eventos;
        lock (_trava)
        {
            if (_estado == EstadoGerador.G2Erro || _estado == EstadoGerador.G1Inicializacao)
            {
                _estado = EstadoGerador.G5Encerrado;
                return;
            }
            if (_estado != EstadoGerador.G3Operando) return;

            _estado = EstadoGerador.G4Encerrando;
            eventos = _eventos.Values.ToList();
        }

        // sem a trava porque a maquina vai esperar as threads
        _avisar($"5b: encerrando; apagando {eventos.Count} evento(s)...");
        _geradorAleatorio?.Parar();
        _telemetria?.Encerrar();
        foreach (var evento in eventos) evento.PedirApagar();
        foreach (var evento in eventos) evento.EsperarTerminar();

        lock (_trava)
        {
            FecharSockets();
            _estado = EstadoGerador.G5Encerrado;
        }
        _avisar("5b: encerrado");
    }

    // precisa ser outra thread porque quem avisou é uma das threads que vao ser esperadas
    private void NotificarFalha(Exception erro)
    {
        lock (_trava)
        {
            if (_estado != EstadoGerador.G3Operando) return;
            _estado = EstadoGerador.G4Encerrando;
        }
        new Thread(() => TratarFalha(erro)) { IsBackground = true, Name = "tratamento de falha" }.Start();
    }

    private void TratarFalha(Exception erro)
    {
        List<Evento> eventos;
        lock (_trava)
            eventos = _eventos.Values.ToList();

        _geradorAleatorio?.Parar();
        _telemetria?.Encerrar();
        foreach (var evento in eventos) evento.Cancelar();
        foreach (var evento in eventos) evento.EsperarTerminar();

        lock (_trava)
        {
            FecharSockets();
            IrParaErro($"falha no socket: {erro.Message}");
        }
    }

    // chamado com a trava pega
    private void IrParaErro(string causa)
    {
        CausaErro = causa;
        _estado = EstadoGerador.G2Erro;
        _avisar($"5b: ERRO: {causa}. comandos: tentar | sair");
    }

    // chamado com a trava pega
    private void FecharSockets()
    {
        foreach (var enviador in _enviadoresTelemetria)
            enviador.Dispose();
        _enviadoresTelemetria = Array.Empty<IEnviador>();
        _telemetria = null;
        _geradorAleatorio = null;
        _eventos.Clear();
    }
}
