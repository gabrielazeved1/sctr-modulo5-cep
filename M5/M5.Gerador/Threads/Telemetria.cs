using System.Diagnostics;
using System.Net.Sockets;
using M5.Comum;
using M5.Gerador.Logica;
using M5.Gerador.Rede;

namespace M5.Gerador.Threads;

public sealed class Telemetria
{
    private readonly Cadastro _cadastro;
    private readonly ContagemEventos _contagem;
    private readonly IEnviador[] _enviadores;
    private readonly TimeSpan _periodo;
    private readonly Action<Exception> _aoFalhar;
    private readonly Thread[] _threads;

    private readonly int[] _enviadosUltimoCiclo;

    private readonly ManualResetEventSlim _ligada = new(true);

    private readonly CancellationTokenSource _encerrar = new();

    public Telemetria(Cadastro cadastro, ContagemEventos contagem, IEnviador[] enviadores,
        TimeSpan periodo, Action<Exception> aoFalhar)
    {
        _cadastro = cadastro;
        _contagem = contagem;
        _enviadores = enviadores;
        _periodo = periodo;
        _aoFalhar = aoFalhar;
        _enviadosUltimoCiclo = new int[enviadores.Length];

        _threads = new Thread[enviadores.Length];
        for (int indice = 0; indice < enviadores.Length; indice++)
        {
            int indiceThread = indice;
            _threads[indice] = new Thread(() => Executar(indiceThread))
            {
                IsBackground = true,
                Name = $"telemetria {indice + 1}",
            };
        }
    }

    public bool Ligada => _ligada.IsSet;

    public int EnviadosUltimoCiclo
    {
        get
        {
            int total = 0;
            for (int indice = 0; indice < _enviadosUltimoCiclo.Length; indice++)
                total += Volatile.Read(ref _enviadosUltimoCiclo[indice]);
            return total;
        }
    }

    public void Iniciar()
    {
        foreach (var thread in _threads)
            thread.Start();
    }

    public void Ligar() => _ligada.Set();

    public void Desligar() => _ligada.Reset();

    public void Encerrar()
    {
        _encerrar.Cancel();
        foreach (var thread in _threads)
            thread.Join();
    }

    private void Executar(int indiceThread)
    {
        int quantidadeThreads = _enviadores.Length;
        int primeira = indiceThread * _cadastro.Quantidade / quantidadeThreads + 1;
        int ultima = (indiceThread + 1) * _cadastro.Quantidade / quantidadeThreads;
        int tamanhoFatia = ultima - primeira + 1;

        IEnviador enviador = _enviadores[indiceThread];
        CancellationToken encerrar = _encerrar.Token;

        // o periodo k comeca em k × 10 s do mesmo relogio, assim o atraso nao acumula
        var relogio = Stopwatch.StartNew();
        long numeroPeriodo = 0;

        try
        {
            while (!encerrar.IsCancellationRequested)
            {
                // recomeca a contagem ao religar, senao a thread mandaria uma rajada
                bool estavaDesligada = !_ligada.IsSet;
                _ligada.Wait(encerrar);
                if (estavaDesligada)
                {
                    relogio.Restart();
                    numeroPeriodo = 0;
                }

                if (relogio.Elapsed - _periodo * numeroPeriodo > _periodo)
                    numeroPeriodo = (long)(relogio.Elapsed / _periodo);

                TimeSpan comeco = _periodo * numeroPeriodo;
                int proxima = 0;
                int enviados = 0;

                while (proxima < tamanhoFatia && _ligada.IsSet && !encerrar.IsCancellationRequested)
                {
                    double fracao = (relogio.Elapsed - comeco) / _periodo;
                    int devidas = (int)Math.Min(tamanhoFatia, tamanhoFatia * fracao);

                    for (; proxima < devidas; proxima++)
                    {
                        int idCasa = primeira + proxima;
                        if (_contagem.EnviarSeNormal(idCasa, numPct =>
                                enviador.Enviar(_cadastro.CriarPacote(idCasa, CodEvento.Telemetria, numPct))))
                            enviados++;
                    }

                    Thread.Sleep(1);
                }

                if (proxima == tamanhoFatia)
                    Volatile.Write(ref _enviadosUltimoCiclo[indiceThread], enviados);

                numeroPeriodo++;
                TimeSpan resto = _periodo * numeroPeriodo - relogio.Elapsed;
                if (resto > TimeSpan.Zero && _ligada.IsSet)
                    encerrar.WaitHandle.WaitOne(resto);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (SocketException erro)
        {
            _aoFalhar(erro);
        }
    }
}
