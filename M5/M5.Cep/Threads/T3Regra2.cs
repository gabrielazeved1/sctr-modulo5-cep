using System.Collections.Concurrent;
using M5.Cep.Logica;
using M5.Comum;

namespace M5.Cep.Threads;

public sealed class T3Regra2
{
    private readonly TabelaAlarmes _tabela;
    private readonly BlockingCollection<PacoteEvento> _filaRetomadas;
    private readonly BlockingCollection<MensagemSaida> _filaSaida;
    private readonly TimeSpan _espera;
    private readonly int _tamanhoLote;
    private readonly CancellationTokenSource _parar = new();
    private readonly Thread _thread;

    public T3Regra2(TabelaAlarmes tabela, BlockingCollection<PacoteEvento> filaRetomadas,
        BlockingCollection<MensagemSaida> filaSaida, TimeSpan espera, int tamanhoLote)
    {
        _tamanhoLote = tamanhoLote;
        _tabela = tabela;
        _filaRetomadas = filaRetomadas;
        _filaSaida = filaSaida;
        _espera = espera;
        _thread = new Thread(Executar) { IsBackground = true, Name = "t3 regra 2" };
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
            if (!_filaRetomadas.TryTake(out var retomada, _espera))
                continue;

            int tratadas = 0;
            do
            {
                var fim = _tabela.Retomada(retomada, DateTime.UtcNow);
                if (fim is not null)
                    _filaSaida.Add(fim);
            }
            while (++tratadas < _tamanhoLote && _filaRetomadas.TryTake(out retomada));

            foreach (var mensagem in _tabela.Atualizacoes(DateTime.UtcNow))
                _filaSaida.Add(mensagem);
        }
    }
}
