// balde de fichas, cada parte gasta uma e elas voltam com o tempo ate o limite da rajada

namespace M5.Cep.Logica;

public sealed class TetoEnvio
{
    private readonly double _partesPorSegundo;
    private readonly double _rajada;
    private double _fichas;
    private DateTime? _ultimaHora;

    public TetoEnvio(int partesPorSegundo, int rajada)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(partesPorSegundo, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(rajada, 1);
        _partesPorSegundo = partesPorSegundo;
        _rajada = rajada;
        _fichas = rajada;
    }

    public TimeSpan Espera(DateTime agora)
    {
        Encher(agora);
        return _fichas >= 1 ? TimeSpan.Zero : TimeSpan.FromSeconds((1 - _fichas) / _partesPorSegundo);
    }

    public void Gastar(DateTime agora)
    {
        Encher(agora);
        _fichas -= 1;
    }

    private void Encher(DateTime agora)
    {
        if (_ultimaHora is DateTime ultima && agora > ultima)
            _fichas = Math.Min(_rajada, _fichas + (agora - ultima).TotalSeconds * _partesPorSegundo);
        if (_ultimaHora is null || agora > _ultimaHora)
            _ultimaHora = agora;
    }
}
