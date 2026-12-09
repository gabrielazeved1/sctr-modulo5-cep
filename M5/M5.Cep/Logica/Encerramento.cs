using M5.Comum;

namespace M5.Cep.Logica;

public static class Encerramento
{
    public static MensagemSaida? Retomada(Agrupamento agrupamento, int idCasa, double porcentagem, DateTime agora)
    {
        Alarme? alarme = agrupamento.AlarmeAtivoDaCasa(idCasa);
        if (alarme is null)
            return null;
        if (!alarme.MarcarRetomada(idCasa))
            return null;

        agrupamento.TirarDaGrade(idCasa);

        if (alarme.Retomadas * 100.0 >= porcentagem * alarme.CasasAfetadas)
        {
            alarme.Estado = EstadoAlarme.A5Encerrado;
            var fim = alarme.CriarMensagem(TipoMensagem.Fim, regra: 2, CodEvento.Retomada, agora);
            agrupamento.RemoverGrupo(alarme);
            return fim;
        }

        agrupamento.MarcarAlteradoPorRetomada(alarme);
        return null;
    }
}
