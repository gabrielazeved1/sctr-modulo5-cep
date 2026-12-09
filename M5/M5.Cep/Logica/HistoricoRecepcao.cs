namespace M5.Cep.Logica;

public sealed record JanelaRecepcao(DateTime Inicio, DateTime Fim, int Segundos, long Recebidos, long Telemetria,
    long Quedas, long Retomadas, long Invalidos, long Perdidos, int MenorSegundo, int MaiorSegundo)
{
    public double MediaPorSegundo => Segundos == 0 ? 0 : (double)Recebidos / Segundos;
}

public sealed class HistoricoRecepcao
{
    private readonly TimeSpan _duracao;
    private readonly int _maximoJanelas;
    private readonly List<JanelaRecepcao> _fechadas = new();
    private JanelaRecepcao? _atual;
    private long _perdidosAnterior;

    public HistoricoRecepcao(TimeSpan duracao, int maximoJanelas)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(duracao, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximoJanelas, 1);
        _duracao = duracao;
        _maximoJanelas = maximoJanelas;
    }

    public void Registrar(DateTime fimDoSegundo, int telemetria, int quedas, int retomadas, int invalidos, long perdidosTotal)
    {
        DateTime inicio = new(fimDoSegundo.Ticks - fimDoSegundo.Ticks % _duracao.Ticks, fimDoSegundo.Kind);

        if (_atual is not null && _atual.Inicio != inicio)
            Fechar();

        long perdidos = Math.Max(0, perdidosTotal - _perdidosAnterior);
        _perdidosAnterior = perdidosTotal;
        int recebidos = telemetria + quedas + retomadas + invalidos;

        _atual = _atual is null
            ? new JanelaRecepcao(inicio, inicio + _duracao, 1, recebidos, telemetria, quedas, retomadas, invalidos,
                perdidos, recebidos, recebidos)
            : _atual with
            {
                Segundos = _atual.Segundos + 1,
                Recebidos = _atual.Recebidos + recebidos,
                Telemetria = _atual.Telemetria + telemetria,
                Quedas = _atual.Quedas + quedas,
                Retomadas = _atual.Retomadas + retomadas,
                Invalidos = _atual.Invalidos + invalidos,
                Perdidos = _atual.Perdidos + perdidos,
                MenorSegundo = Math.Min(_atual.MenorSegundo, recebidos),
                MaiorSegundo = Math.Max(_atual.MaiorSegundo, recebidos),
            };
    }

    public IReadOnlyList<JanelaRecepcao> Janelas()
    {
        var janelas = new List<JanelaRecepcao>(_fechadas.Count + 1);
        if (_atual is not null) janelas.Add(_atual);
        for (int i = _fechadas.Count - 1; i >= 0; i--) janelas.Add(_fechadas[i]);
        return janelas;
    }

    private void Fechar()
    {
        _fechadas.Add(_atual!);
        if (_fechadas.Count > _maximoJanelas) _fechadas.RemoveAt(0);
        _atual = null;
    }
}
