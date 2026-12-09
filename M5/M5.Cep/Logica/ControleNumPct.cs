// so a t1 usa, por isso nao tem trava

using M5.Comum;

namespace M5.Cep.Logica;

public enum ResultadoNumPct
{
    PrimeiraVez,
    EmSequencia,
    Pulou,
    Reinicio,
    Repetido,
}

public sealed class ControleNumPct
{
    private readonly int[] _ultimoNumPct;
    private readonly long[] _ultimaChegada;
    private readonly bool[] _ultimoFoiQueda;

    private readonly TimeSpan _janelaOuvidas;
    private readonly TimeSpan _janelaPerdidos;

    private readonly Queue<(TimeSpan Quando, long Quantidade)> _perdasRecentes = new();
    private long _perdidosNaJanela;

    public long PerdidosTotal { get; private set; }

    public int CasasSemEnergia { get; private set; }

    public ControleNumPct(int quantidadeCasas, TimeSpan janelaOuvidas, TimeSpan janelaPerdidos)
    {
        _ultimoNumPct = new int[quantidadeCasas];
        _ultimaChegada = new long[quantidadeCasas];
        _ultimoFoiQueda = new bool[quantidadeCasas];
        _janelaOuvidas = janelaOuvidas;
        _janelaPerdidos = janelaPerdidos;
    }

    public ResultadoNumPct Registrar(int idCasa, int codEvento, int numPct, TimeSpan chegada)
    {
        int indice = idCasa - 1;
        int ultimo = _ultimoNumPct[indice];

        ResultadoNumPct resultado;
        if (ultimo == 0)
            resultado = ResultadoNumPct.PrimeiraVez;
        else if (numPct < ultimo)
            resultado = ResultadoNumPct.Reinicio;
        else if (numPct == ultimo)
            resultado = ResultadoNumPct.Repetido;
        else if (numPct == ultimo + 1)
            resultado = ResultadoNumPct.EmSequencia;
        else
        {
            resultado = ResultadoNumPct.Pulou;
            long perdidos = numPct - ultimo - 1;
            PerdidosTotal += perdidos;
            _perdasRecentes.Enqueue((chegada, perdidos));
            _perdidosNaJanela += perdidos;
        }

        _ultimoNumPct[indice] = numPct;
        _ultimaChegada[indice] = chegada.Ticks;

        bool eQueda = codEvento == CodEvento.Queda;
        if (eQueda && !_ultimoFoiQueda[indice]) CasasSemEnergia++;
        else if (!eQueda && _ultimoFoiQueda[indice]) CasasSemEnergia--;
        _ultimoFoiQueda[indice] = eQueda;

        return resultado;
    }

    public long PerdidosNaJanela(TimeSpan agora)
    {
        while (_perdasRecentes.Count > 0 && agora - _perdasRecentes.Peek().Quando > _janelaPerdidos)
            _perdidosNaJanela -= _perdasRecentes.Dequeue().Quantidade;
        return _perdidosNaJanela;
    }

    public int CasasOuvidas(TimeSpan agora)
    {
        long limite = (agora - _janelaOuvidas).Ticks;
        int ouvidas = 0;
        for (int indice = 0; indice < _ultimoNumPct.Length; indice++)
            if (_ultimoNumPct[indice] > 0 && !_ultimoFoiQueda[indice] && _ultimaChegada[indice] >= limite)
                ouvidas++;
        return ouvidas;
    }

    public void Zerar()
    {
        Array.Clear(_ultimoNumPct);
        Array.Clear(_ultimaChegada);
        Array.Clear(_ultimoFoiQueda);
        _perdasRecentes.Clear();
        _perdidosNaJanela = 0;
        PerdidosTotal = 0;
        CasasSemEnergia = 0;
    }
}
