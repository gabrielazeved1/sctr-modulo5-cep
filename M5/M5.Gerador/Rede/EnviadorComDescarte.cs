// so para as medicoes, o pacote ja vem numerado e o 5a conta o pulo como perda

using M5.Comum;

namespace M5.Gerador.Rede;

public sealed class RegraDescarte
{
    private long _pacotes;
    private long _retomadas;
    private long _descartados;

    public int CadaPacotes { get; }

    public int CadaRetomadas { get; }

    public bool Ligada => CadaPacotes > 0 || CadaRetomadas > 0;

    public long Descartados => Interlocked.Read(ref _descartados);

    public RegraDescarte(int cadaPacotes, int cadaRetomadas)
    {
        CadaPacotes = Math.Max(0, cadaPacotes);
        CadaRetomadas = Math.Max(0, cadaRetomadas);
    }

    public bool Descartar(PacoteEvento pacote)
    {
        bool descartar = false;
        if (CadaPacotes > 0 && Interlocked.Increment(ref _pacotes) % CadaPacotes == 0)
            descartar = true;
        if (CadaRetomadas > 0 && pacote.CodEvento == CodEvento.Retomada
            && Interlocked.Increment(ref _retomadas) % CadaRetomadas == 0)
            descartar = true;
        if (descartar)
            Interlocked.Increment(ref _descartados);
        return descartar;
    }
}

public sealed class EnviadorComDescarte : IEnviador
{
    private readonly IEnviador _interno;
    private readonly RegraDescarte _regra;

    public EnviadorComDescarte(IEnviador interno, RegraDescarte regra)
    {
        _interno = interno;
        _regra = regra;
    }

    public void Enviar(PacoteEvento pacote)
    {
        if (!_regra.Descartar(pacote))
            _interno.Enviar(pacote);
    }

    public void Dispose() => _interno.Dispose();
}
