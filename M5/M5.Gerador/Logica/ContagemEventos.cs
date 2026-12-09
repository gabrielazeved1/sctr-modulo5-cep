namespace M5.Gerador.Logica;

public sealed class ContagemEventos
{
    // 64 travas, a casa usa a (idCasa - 1) mod 64, entao threads em casas diferentes quase nunca se esperam
    private const int QuantidadeTravas = 64;

    private readonly int[] _contagem;
    private readonly int[] _numPct;
    private readonly object[] _travas;

    private int _casasEmEvento;

    public int CasasEmEvento => Volatile.Read(ref _casasEmEvento);

    public ContagemEventos(int quantidadeCasas)
    {
        _contagem = new int[quantidadeCasas];
        _numPct = new int[quantidadeCasas];

        _travas = new object[QuantidadeTravas];
        for (int i = 0; i < QuantidadeTravas; i++)
            _travas[i] = new object();
    }

    private object TravaDa(int idCasa) => _travas[(idCasa - 1) % QuantidadeTravas];

    public bool EnviarSeNormal(int idCasa, Action<int> enviar)
    {
        lock (TravaDa(idCasa))
        {
            int indice = idCasa - 1;
            if (_contagem[indice] > 0)
                return false;

            _numPct[indice]++;
            enviar(_numPct[indice]);
            return true;
        }
    }

    public bool Entrar(int idCasa, Action<int> enviar)
    {
        lock (TravaDa(idCasa))
        {
            int indice = idCasa - 1;
            _contagem[indice]++;
            if (_contagem[indice] != 1)
                return false;

            Interlocked.Increment(ref _casasEmEvento);
            _numPct[indice]++;
            enviar(_numPct[indice]);
            return true;
        }
    }

    public bool Sair(int idCasa, Action<int> enviar)
    {
        lock (TravaDa(idCasa))
        {
            int indice = idCasa - 1;
            if (_contagem[indice] == 0)
                return false;

            _contagem[indice]--;
            if (_contagem[indice] != 0)
                return false;

            Interlocked.Decrement(ref _casasEmEvento);
            _numPct[indice]++;
            enviar(_numPct[indice]);
            return true;
        }
    }

    public void ZerarContagens()
    {
        for (int idCasa = 1; idCasa <= _contagem.Length; idCasa++)
            lock (TravaDa(idCasa))
                _contagem[idCasa - 1] = 0;
            Volatile.Write(ref _casasEmEvento, 0);
    }

    public int Contagem(int idCasa)
    {
        lock (TravaDa(idCasa))
            return _contagem[idCasa - 1];
    }

    public int NumPct(int idCasa)
    {
        lock (TravaDa(idCasa))
            return _numPct[idCasa - 1];
    }
}
