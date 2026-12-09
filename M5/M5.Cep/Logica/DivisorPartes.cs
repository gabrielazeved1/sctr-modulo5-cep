using M5.Comum;

namespace M5.Cep.Logica;

public static class DivisorPartes
{
    public static List<MensagemAlarmeM3> Dividir(MensagemAlarmeM3 modelo, IReadOnlyList<CasaM3> casas, int tamanhoMaximo)
    {
        // conta parte e totalPartes com 3 digitos para nunca medir menos que o tamanho real
        var vazio = modelo with { Parte = 999, TotalPartes = 999, IdsCasas = Array.Empty<int>(), Casas = Array.Empty<CasaM3>() };
        int tamanhoBase = MensagensM3.ParaBytes(vazio).Length;

        var grupos = new List<List<CasaM3>>();
        var grupoAtual = new List<CasaM3>();
        int tamanhoAtual = tamanhoBase;

        foreach (var casa in casas)
        {
            int virgulas = grupoAtual.Count == 0 ? 0 : 2;
            int acrescimo = casa.Id.ToString().Length + MensagensM3.ParaBytes(casa).Length + virgulas;

            if (grupoAtual.Count > 0 && tamanhoAtual + acrescimo > tamanhoMaximo)
            {
                grupos.Add(grupoAtual);
                grupoAtual = new List<CasaM3>();
                tamanhoAtual = tamanhoBase;
                acrescimo -= virgulas;
            }

            grupoAtual.Add(casa);
            tamanhoAtual += acrescimo;
        }
        grupos.Add(grupoAtual);

        int total = grupos.Count;
        return grupos
            .Select((grupo, indice) => modelo with
            {
                Parte = indice + 1,
                TotalPartes = total,
                IdsCasas = grupo.Select(casa => casa.Id).ToArray(),
                Casas = grupo.ToArray(),
            })
            .ToList();
    }
}
