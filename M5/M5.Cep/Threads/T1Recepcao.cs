using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using M5.Cep.Logica;
using M5.Comum;

namespace M5.Cep.Threads;

public sealed record RetratoRecepcao(
    TimeSpan Instante,
    int TelemetriaNoSegundo,
    int QuedasNoSegundo,
    int RetomadasNoSegundo,
    int InvalidosNoSegundo,
    long InvalidosTotal,
    long PerdidosTotal,
    long PerdidosNaJanela,
    int CasasOuvidas,
    int CasasSemEnergia,
    int FilaQuedas,
    int FilaRetomadas,
    IReadOnlyList<int> RecebidosUltimos60,
    int BytesNoSocket = 0,
    double Processador = 0,
    int Segundos = 0,
    long RecebidosTotal = 0,
    int MenorSegundo = 0,
    int MaiorSegundo = 0,
    int MaximoFilaQuedas = 0,
    int MaximoFilaRetomadas = 0,
    int MaximoBytesNoSocket = 0,
    IReadOnlyList<JanelaRecepcao>? Janelas = null)
{
    public int RecebidosNoSegundo => TelemetriaNoSegundo + QuedasNoSegundo + RetomadasNoSegundo + InvalidosNoSegundo;
}

public sealed class T1Recepcao
{
    private readonly ConfiguracaoCep _config;
    private readonly ControleNumPct _controle;
    private readonly BlockingCollection<PacoteEvento> _filaQuedas;
    private readonly BlockingCollection<PacoteEvento> _filaRetomadas;
    private readonly RegistroLog? _log;
    private readonly bool _logCompleto;
    private readonly Action<Exception> _aoFalhar;

    private UdpClient? _socket;
    private Thread? _thread;
    private readonly CancellationTokenSource _parar = new();

    private readonly int[] _noSegundo = new int[3];
    private int _invalidosNoSegundo;
    private long _invalidosTotal;

    private readonly Queue<int> _ultimos60 = new();

    private readonly HistoricoRecepcao _historico;

    private readonly MedidorProcessador? _medidor;
    private int _segundos;
    private long _recebidosTotal;
    private int _menorSegundo = int.MaxValue;
    private int _maiorSegundo;
    private int _maximoFilaQuedas;
    private int _maximoFilaRetomadas;
    private int _maximoBytesNoSocket;

    // a troca é atomica, quem le pega o retrato velho ou o novo inteiro
    private RetratoRecepcao? _retrato;

    public T1Recepcao(ConfiguracaoCep config, ControleNumPct controle,
        BlockingCollection<PacoteEvento> filaQuedas, BlockingCollection<PacoteEvento> filaRetomadas,
        RegistroLog? log, bool logCompleto, Action<Exception> aoFalhar, MedidorProcessador? medidor = null)
    {
        _medidor = medidor;
        _config = config;
        _historico = new HistoricoRecepcao(config.DuracaoJanelaHistorico, config.JanelasHistorico);
        _controle = controle;
        _filaQuedas = filaQuedas;
        _filaRetomadas = filaRetomadas;
        _log = log;
        _logCompleto = logCompleto;
        _aoFalhar = aoFalhar;
    }

    public RetratoRecepcao? Retrato => Volatile.Read(ref _retrato);

    public void Iniciar(UdpClient socket)
    {
        _socket = socket;
        _log?.Escrever("chegada;idCasa;codEvento;numPct;timestamp");
        _log?.Escrever("# por segundo: hora;segundo;recebidos;telemetria;perdidos_10s;perdidos_total;" +
                       "invalidos_total;fila_quedas;fila_retomadas;bytes_socket;processador_%");
        _thread = new Thread(Executar) { IsBackground = true, Name = "t1 recepcao" };
        _thread.Start();
    }

    public void Parar()
    {
        _parar.Cancel();
        _thread?.Join();
    }

    public void TratarDatagrama(ReadOnlySpan<byte> dados, TimeSpan chegada)
    {
        string? horaLog = _log is null ? null : DateTime.Now.ToString("HH:mm:ss.fff");

        if (!PacoteEvento.TentarLer(dados, out var pacote, _config.CasasEsperadas))
        {
            _invalidosNoSegundo++;
            _invalidosTotal++;
            _log?.Escrever($"{horaLog};invalido;{dados.Length} bytes");
            return;
        }

        _controle.Registrar(pacote!.IdCasa, pacote.CodEvento, pacote.NumPct, chegada);
        _noSegundo[pacote.CodEvento]++;

        if (pacote.CodEvento == CodEvento.Queda)
            _filaQuedas.Add(pacote);
        else if (pacote.CodEvento == CodEvento.Retomada)
            _filaRetomadas.Add(pacote);

        if (_log is not null && (_logCompleto || pacote.CodEvento != CodEvento.Telemetria))
            _log.Escrever($"{horaLog};{pacote.IdCasa};{pacote.CodEvento};{pacote.NumPct};{pacote.Timestamp.ToLocalTime():O}");
    }

    public RetratoRecepcao PublicarRetrato(TimeSpan agora)
    {
        int recebidos = _noSegundo.Sum() + _invalidosNoSegundo;
        _ultimos60.Enqueue(recebidos);
        if (_ultimos60.Count > 60) _ultimos60.Dequeue();

        int bytesNoSocket = BytesNoSocket();
        int filaQuedas = _filaQuedas.Count, filaRetomadas = _filaRetomadas.Count;
        double processador = _medidor?.Ler() ?? 0;
        _segundos++;
        _recebidosTotal += recebidos;
        _menorSegundo = Math.Min(_menorSegundo, recebidos);
        _maiorSegundo = Math.Max(_maiorSegundo, recebidos);
        _maximoFilaQuedas = Math.Max(_maximoFilaQuedas, filaQuedas);
        _maximoFilaRetomadas = Math.Max(_maximoFilaRetomadas, filaRetomadas);
        _maximoBytesNoSocket = Math.Max(_maximoBytesNoSocket, bytesNoSocket);
        _historico.Registrar(DateTime.Now, _noSegundo[CodEvento.Telemetria], _noSegundo[CodEvento.Queda],
            _noSegundo[CodEvento.Retomada], _invalidosNoSegundo, _controle.PerdidosTotal);

        var retrato = new RetratoRecepcao(
            Instante: agora,
            TelemetriaNoSegundo: _noSegundo[CodEvento.Telemetria],
            QuedasNoSegundo: _noSegundo[CodEvento.Queda],
            RetomadasNoSegundo: _noSegundo[CodEvento.Retomada],
            InvalidosNoSegundo: _invalidosNoSegundo,
            InvalidosTotal: _invalidosTotal,
            PerdidosTotal: _controle.PerdidosTotal,
            PerdidosNaJanela: _controle.PerdidosNaJanela(agora),
            CasasOuvidas: _controle.CasasOuvidas(agora),
            CasasSemEnergia: _controle.CasasSemEnergia,
            FilaQuedas: filaQuedas,
            FilaRetomadas: filaRetomadas,
            RecebidosUltimos60: _ultimos60.ToArray(),
            BytesNoSocket: bytesNoSocket,
            Processador: processador,
            Segundos: _segundos,
            RecebidosTotal: _recebidosTotal,
            MenorSegundo: _menorSegundo,
            MaiorSegundo: _maiorSegundo,
            MaximoFilaQuedas: _maximoFilaQuedas,
            MaximoFilaRetomadas: _maximoFilaRetomadas,
            MaximoBytesNoSocket: _maximoBytesNoSocket,
            Janelas: _historico.Janelas());

        _log?.Escrever($"{DateTime.Now:HH:mm:ss.fff};segundo;{recebidos};{retrato.TelemetriaNoSegundo};" +
                       $"{retrato.PerdidosNaJanela};{retrato.PerdidosTotal};{retrato.InvalidosTotal};" +
                       $"{filaQuedas};{filaRetomadas};{bytesNoSocket};" +
                       processador.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
        _log?.Descarregar();

        Array.Clear(_noSegundo);
        _invalidosNoSegundo = 0;

        Volatile.Write(ref _retrato, retrato);
        return retrato;
    }

    private int BytesNoSocket()
    {
        try
        {
            return _socket?.Available ?? 0;
        }
        catch (ObjectDisposedException)
        {
            return 0;
        }
    }

    private void Executar()
    {
        var relogio = Stopwatch.StartNew();
        var proximoSegundo = TimeSpan.FromSeconds(1);
        var origem = new IPEndPoint(IPAddress.Any, 0);

        while (!_parar.IsCancellationRequested)
        {
            if (relogio.Elapsed >= proximoSegundo)
            {
                PublicarRetrato(relogio.Elapsed);
                proximoSegundo += TimeSpan.FromSeconds(1);
            }

            byte[] dados;
            try
            {
                dados = _socket!.Receive(ref origem);
            }
            catch (SocketException erro) when (erro.SocketErrorCode == SocketError.TimedOut)
            {
                continue;
            }
            catch (SocketException erro)
            {
                if (!_parar.IsCancellationRequested) _aoFalhar(erro);
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            TratarDatagrama(dados, relogio.Elapsed);
        }
    }
}
