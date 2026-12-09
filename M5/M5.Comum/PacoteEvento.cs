using System.Text.Json;
using System.Text.Json.Serialization;

namespace M5.Comum;

public static class CodEvento
{
    public const int Telemetria = 0;
    public const int Queda = 1;
    public const int Retomada = 2;

    public static bool Valido(int codigo) => codigo is Telemetria or Queda or Retomada;
}

// os nomes do json sao o formato combinado e nao podem mudar
public sealed record PacoteEvento(
    [property: JsonRequired, JsonPropertyName("idCasa")] int IdCasa,
    [property: JsonRequired, JsonPropertyName("codEvento")] int CodEvento,
    [property: JsonRequired, JsonPropertyName("lat")] double Lat,
    [property: JsonRequired, JsonPropertyName("lon")] double Lon,
    [property: JsonRequired, JsonPropertyName("timestamp")] DateTime Timestamp,
    [property: JsonRequired, JsonPropertyName("numPct")] int NumPct)
{
    public byte[] ParaBytes() => JsonSerializer.SerializeToUtf8Bytes(this);

    public static bool TentarLer(ReadOnlySpan<byte> dados, out PacoteEvento? pacote,
        int maximoIdCasa = int.MaxValue)
    {
        pacote = null;
        try
        {
            pacote = JsonSerializer.Deserialize<PacoteEvento>(dados);
        }
        catch (JsonException)
        {
            return false;
        }

        bool valido = pacote is not null
            && M5.Comum.CodEvento.Valido(pacote.CodEvento)
            && pacote.IdCasa >= 1 && pacote.IdCasa <= maximoIdCasa
            && pacote.NumPct >= 1;

        if (!valido)
        {
            pacote = null;
            return false;
        }
        return true;
    }
}
