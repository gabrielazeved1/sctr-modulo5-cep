using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using M5.Cep.Logica;
using M5.Comum;

namespace M5.Cep.Threads;

public sealed record RetratoEnvio(long Mensagens, long Partes, long Erros);

public sealed class T4Envio
{
    private readonly ConfiguracaoCep _config;
    private readonly string _idSessao;
    private readonly Func<long> _proximoNumMsg;
    private readonly BlockingCollection<MensagemSaida> _filaSaida;
    private readonly UdpClient _socket;
    private readonly IPEndPoint _destino;
    private readonly Action<string> _aoEnviar;
    private readonly Action<string> _avisar;
    private readonly FilaSaida _fila;
    private readonly TetoEnvio _teto;
    private readonly Action<byte[]> _enviarParte;
    private readonly CancellationTokenSource _parar = new();
    private readonly Thread _thread;

    private long _mensagens, _partes, _erros;

    // lido por outra thread ao parar, e comeca true porque o INICIO_SESSAO ainda vai sair
    private bool _temPendencias = true;

    public T4Envio(ConfiguracaoCep config, string idSessao, Func<long> proximoNumMsg,
        BlockingCollection<MensagemSaida> filaSaida, UdpClient socket, Action<string> aoEnviar, Action<string> avisar,
        Action<byte[]>? enviarParte = null)
    {
        _config = config;
        _idSessao = idSessao;
        _proximoNumMsg = proximoNumMsg;
        _filaSaida = filaSaida;
        _socket = socket;
        _destino = new IPEndPoint(IPAddress.Parse(config.EnderecoBroadcast), config.PortaModuloTres);
        _enviarParte = enviarParte ?? (bytes => _socket.Send(bytes, bytes.Length, _destino));
        _aoEnviar = aoEnviar;
        _avisar = avisar;
        _fila = new FilaSaida(config.IntervaloAtualizacao, config.PeriodoEstado);
        _teto = new TetoEnvio(config.PartesPorSegundo, config.RajadaPartes);
        _thread = new Thread(Executar) { IsBackground = true, Name = "t4 envio" };
    }

    public RetratoEnvio Retrato => new(Interlocked.Read(ref _mensagens), Interlocked.Read(ref _partes), Interlocked.Read(ref _erros));

    public void Iniciar()
    {
        _fila.IniciarSessao(DateTime.UtcNow);
        _thread.Start();
    }

    public void Parar(TimeSpan esperaMaxima)
    {
        SpinWait.SpinUntil(() => _filaSaida.Count == 0 && !Volatile.Read(ref _temPendencias), esperaMaxima);
        _parar.Cancel();
        if (_thread.IsAlive) _thread.Join();
    }

    private void Executar()
    {
        while (!_parar.IsCancellationRequested)
        {
            if (_filaSaida.TryTake(out var mensagem, TimeSpan.FromMilliseconds(100)))
            {
                _fila.Receber(mensagem, DateTime.UtcNow);
                while (_filaSaida.TryTake(out var outra))
                    _fila.Receber(outra, DateTime.UtcNow);
            }

            foreach (var envio in _fila.Prontas(DateTime.UtcNow))
                Enviar(envio);

            Volatile.Write(ref _temPendencias, _fila.TemPendencias);
        }
    }

    private void Enviar(EnvioPronto envio)
    {
        long numMsg = _proximoNumMsg();
        DateTime agora = DateTime.UtcNow;
        List<byte[]> partes;
        string descricao;

        switch (envio.Tipo)
        {
            case TipoEnvio.Alarme:
            case TipoEnvio.Atualizacao:
                var mensagem = envio.Mensagem!;
                string tipo = envio.Tipo == TipoEnvio.Alarme ? TipoM3.Alarme : TipoM3.Atualizacao;
                var modelo = new MensagemAlarmeM3(tipo, _idSessao, mensagem.IdAlarme, numMsg, 0, 0,
                    mensagem.Regra, mensagem.CodEvento, mensagem.QtdPacotes, Array.Empty<int>(), Array.Empty<CasaM3>(),
                    Math.Round(mensagem.CentroLat, 5), Math.Round(mensagem.CentroLon, 5), (int)mensagem.RaioMetros, agora);
                var casas = mensagem.Casas.Select(casa => CasaM3.De(casa.Id, casa.Lat, casa.Lon)).ToList();
                partes = DivisorPartes.Dividir(modelo, casas, _config.TamanhoMaximoParteBytes)
                    .Select(parte => MensagensM3.ParaBytes(parte)).ToList();
                descricao = $"{(envio.Tipo == TipoEnvio.Alarme ? "ALARME" : "ATUALIZAÇÃO")} #{mensagem.IdAlarme}" +
                            $" (regra {mensagem.Regra}): {casas.Count} casas";
                if (envio.Tipo == TipoEnvio.Alarme && mensagem.LatenciaMs is double latencia)
                    descricao += $" | latência {latencia:0.0} ms";
                break;

            case TipoEnvio.Fim:
                partes = new() { MensagensM3.ParaBytes(new MensagemFimM3(TipoM3.Fim, _idSessao,
                    envio.Mensagem!.IdAlarme, numMsg, 1, 1, envio.Mensagem.Regra, agora)) };
                descricao = $"FIM #{envio.Mensagem.IdAlarme} (regra {envio.Mensagem.Regra})";
                break;

            case TipoEnvio.InicioSessao:
                partes = new() { MensagensM3.ParaBytes(new MensagemInicioSessaoM3(TipoM3.InicioSessao, _idSessao, numMsg, 1, 1, agora)) };
                descricao = "INICIO_SESSAO";
                break;

            default:
                partes = new() { MensagensM3.ParaBytes(new MensagemSessaoM3(TipoM3.Sessao, _idSessao, numMsg, 1, 1,
                    envio.IdsAlarmesAtivos.ToArray(), agora)) };
                descricao = $"SESSAO_CEP: {envio.IdsAlarmesAtivos.Count} alarmes ativos";
                break;
        }

        // se uma parte falhar as outras continuam, o m3 aproveita o que chegar
        int comErro = 0;
        string? causa = null;
        foreach (var bytes in partes)
        {
            EsperarTeto();
            try
            {
                _enviarParte(bytes);
            }
            catch (SocketException erro)
            {
                comErro++;
                causa ??= erro.Message;
            }
        }

        int enviadas = partes.Count - comErro;
        Interlocked.Add(ref _partes, enviadas);
        Interlocked.Add(ref _erros, comErro);
        if (enviadas > 0)
        {
            Interlocked.Increment(ref _mensagens);
            _aoEnviar($">> enviado {descricao} | numMsg {numMsg} | {enviadas} parte(s)");
        }
        if (comErro > 0)
            _avisar($"5a: aviso: {comErro} de {partes.Count} parte(s) com erro ao enviar ao módulo 3 ({causa})");
    }

    private void EsperarTeto()
    {
        TimeSpan espera;
        while ((espera = _teto.Espera(DateTime.UtcNow)) > TimeSpan.Zero)
            Thread.Sleep(Math.Max(1, (int)Math.Ceiling(espera.TotalMilliseconds)));
        _teto.Gastar(DateTime.UtcNow);
    }
}
