using System.Collections.Concurrent;
using M5.Cep.Logica;
using M5.Comum;

namespace M5.Cep.Threads;

public sealed class T2Regra1
{
    private readonly TabelaAlarmes _tabela;
    private readonly BlockingCollection<PacoteEvento> _filaQuedas;
    private readonly BlockingCollection<MensagemSaida> _filaSaida;
    private readonly TimeSpan _espera;
    private readonly int _tamanhoLote;
    private readonly CancellationTokenSource _parar = new();
    private readonly Thread _thread;

    public T2Regra1(TabelaAlarmes tabela, BlockingCollection<PacoteEvento> filaQuedas,
        BlockingCollection<MensagemSaida> filaSaida, TimeSpan espera, int tamanhoLote)
    {
        _tamanhoLote = tamanhoLote;
        _tabela = tabela;
        _filaQuedas = filaQuedas;
        _filaSaida = filaSaida;
        _espera = espera;
        _thread = new Thread(Executar) { IsBackground = true, Name = "t2 regra 1" };
    }

    public void Iniciar() => _thread.Start();

    public void Parar()
    {
        _parar.Cancel();
        if (_thread.IsAlive) _thread.Join();
    }

    private void Executar()
    {
        while (!_parar.IsCancellationRequested)
        {
            if (_filaQuedas.TryTake(out var queda, _espera))
            {
                int tratadas = 0;
                do
                {
                    foreach (var mensagem in _tabela.Queda(queda, DateTime.UtcNow))
                        _filaSaida.Add(mensagem);
                }
                while (++tratadas < _tamanhoLote && _filaQuedas.TryTake(out queda));

                foreach (var mensagem in _tabela.Atualizacoes(DateTime.UtcNow))
                    _filaSaida.Add(mensagem);
            }
            else
            {
                _tabela.Expirar(DateTime.UtcNow);
            }
        }
    }
}
