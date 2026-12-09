using System.Diagnostics;

namespace M5.Comum;

public sealed class MedidorProcessador
{
    private readonly object _trava = new();
    private readonly Process _processo = Process.GetCurrentProcess();
    private readonly Stopwatch _relogio = Stopwatch.StartNew();
    private readonly TimeSpan _processadorInicial;
    private TimeSpan _processadorAnterior;
    private TimeSpan _relogioAnterior;

    public int Nucleos { get; } = Environment.ProcessorCount;

    public MedidorProcessador()
    {
        _processadorInicial = _processadorAnterior = _processo.TotalProcessorTime;
        _relogioAnterior = TimeSpan.Zero;
    }

    public double Ler()
    {
        lock (_trava)
        {
            TimeSpan processador = _processo.TotalProcessorTime;
            TimeSpan agora = _relogio.Elapsed;
            double uso = Porcentagem(processador - _processadorAnterior, agora - _relogioAnterior);
            _processadorAnterior = processador;
            _relogioAnterior = agora;
            return uso;
        }
    }

    public double Media()
    {
        lock (_trava)
            return Porcentagem(_processo.TotalProcessorTime - _processadorInicial, _relogio.Elapsed);
    }

    private double Porcentagem(TimeSpan processador, TimeSpan relogio)
    {
        if (relogio <= TimeSpan.Zero) return 0;
        double uso = 100.0 * processador.TotalSeconds / (relogio.TotalSeconds * Nucleos);
        return Math.Clamp(uso, 0, 100);
    }
}
