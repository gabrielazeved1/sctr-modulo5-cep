namespace M5.Gerador.Logica;

public enum ModoCasas
{
    Todas,
    Sorteadas,
    Vizinhas,
}

public sealed record PedidoEvento(double Lat, double Lon, double RaioMetros,
    ModoCasas Modo = ModoCasas.Todas, int K = 0);

public sealed record ResultadoEscolha(bool Aceito, string Motivo, int[] Casas, int CasasNoRaio)
{
    public static ResultadoEscolha Recusa(string motivo, int casasNoRaio) =>
        new(false, motivo, Array.Empty<int>(), casasNoRaio);
}

public sealed record ResultadoCriacao(bool Aceito, string Mensagem, int NumeroEvento = 0);

public static class EscolhaCasas
{
    public static ResultadoEscolha Escolher(Cadastro cadastro, PedidoEvento pedido,
        int maximoCasas, Random sorteio)
    {
        if (pedido.RaioMetros < 0)
            return ResultadoEscolha.Recusa("o raio não pode ser negativo", 0);

        int[] noCirculo = cadastro.CasasNoCirculo(pedido.Lat, pedido.Lon, pedido.RaioMetros);

        if (noCirculo.Length == 0)
            return ResultadoEscolha.Recusa("nenhuma casa no círculo", 0);

        switch (pedido.Modo)
        {
            case ModoCasas.Todas:
                if (noCirculo.Length > maximoCasas)
                    return ResultadoEscolha.Recusa(
                        $"o círculo tem {noCirculo.Length} casas; o máximo por evento é {maximoCasas}",
                        noCirculo.Length);
                return new ResultadoEscolha(true, "", noCirculo, noCirculo.Length);

            case ModoCasas.Sorteadas:
            case ModoCasas.Vizinhas:
                if (pedido.K <= 0)
                    return ResultadoEscolha.Recusa("k precisa ser maior que zero", noCirculo.Length);
                if (pedido.K > maximoCasas)
                    return ResultadoEscolha.Recusa(
                        $"k = {pedido.K}; o máximo por evento é {maximoCasas}", noCirculo.Length);
                if (pedido.K > noCirculo.Length)
                    return ResultadoEscolha.Recusa(
                        $"k = {pedido.K}, mas o círculo só tem {noCirculo.Length} casas", noCirculo.Length);

                int[] escolhidas = pedido.Modo == ModoCasas.Sorteadas
                    ? Sortear(noCirculo, pedido.K, sorteio)
                    : MaisProximas(cadastro, noCirculo, pedido, pedido.K);
                return new ResultadoEscolha(true, "", escolhidas, noCirculo.Length);

            default:
                return ResultadoEscolha.Recusa($"modo desconhecido: {pedido.Modo}", noCirculo.Length);
        }
    }

    private static int[] Sortear(int[] noCirculo, int k, Random sorteio)
    {
        int[] copia = (int[])noCirculo.Clone();
        for (int i = 0; i < k; i++)
        {
            int j = sorteio.Next(i, copia.Length);
            (copia[i], copia[j]) = (copia[j], copia[i]);
        }
        int[] escolhidas = copia[..k];
        Array.Sort(escolhidas);
        return escolhidas;
    }

    private static int[] MaisProximas(Cadastro cadastro, int[] noCirculo, PedidoEvento pedido, int k)
    {
        var (xCentro, yCentro) = M5.Comum.Geo.ParaMetros(pedido.Lat, pedido.Lon);

        int[] escolhidas = noCirculo
            .OrderBy(idCasa =>
            {
                var (x, y) = cadastro.PosicaoMetros(idCasa);
                return (x - xCentro) * (x - xCentro) + (y - yCentro) * (y - yCentro);
            })
            .Take(k)
            .ToArray();
        Array.Sort(escolhidas);
        return escolhidas;
    }
}
