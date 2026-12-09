using System.Text.Json;
using System.Text.Json.Serialization;

namespace M5.Comum;

public static class TipoM3
{
    public const string Alarme = "ALARME_CEP";
    public const string Atualizacao = "ATUALIZACAO_CEP";
    public const string Fim = "FIM_ALARME_CEP";
    public const string InicioSessao = "INICIO_SESSAO_CEP";
    public const string Sessao = "SESSAO_CEP";
}

public sealed record CasaM3(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("lat")] double Lat,
    [property: JsonPropertyName("lon")] double Lon)
{
    public static CasaM3 De(int id, double lat, double lon) =>
        new(id, Math.Round(lat, 6), Math.Round(lon, 6));
}

public sealed record MensagemAlarmeM3(
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("idSessao")] string IdSessao,
    [property: JsonPropertyName("idAlarme")] int IdAlarme,
    [property: JsonPropertyName("numMsg")] long NumMsg,
    [property: JsonPropertyName("parte")] int Parte,
    [property: JsonPropertyName("totalPartes")] int TotalPartes,
    [property: JsonPropertyName("regra")] int Regra,
    [property: JsonPropertyName("codEvento")] int CodEvento,
    [property: JsonPropertyName("qtdPacotes")] int QtdPacotes,
    [property: JsonPropertyName("idsCasas")] int[] IdsCasas,
    [property: JsonPropertyName("casas")] CasaM3[] Casas,
    [property: JsonPropertyName("centroLat")] double CentroLat,
    [property: JsonPropertyName("centroLon")] double CentroLon,
    [property: JsonPropertyName("raioM")] int RaioM,
    [property: JsonPropertyName("timestamp")] DateTime Timestamp);

public sealed record MensagemFimM3(
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("idSessao")] string IdSessao,
    [property: JsonPropertyName("idAlarme")] int IdAlarme,
    [property: JsonPropertyName("numMsg")] long NumMsg,
    [property: JsonPropertyName("parte")] int Parte,
    [property: JsonPropertyName("totalPartes")] int TotalPartes,
    [property: JsonPropertyName("regra")] int Regra,
    [property: JsonPropertyName("timestamp")] DateTime Timestamp);

public sealed record MensagemInicioSessaoM3(
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("idSessao")] string IdSessao,
    [property: JsonPropertyName("numMsg")] long NumMsg,
    [property: JsonPropertyName("parte")] int Parte,
    [property: JsonPropertyName("totalPartes")] int TotalPartes,
    [property: JsonPropertyName("timestamp")] DateTime Timestamp);

public sealed record MensagemSessaoM3(
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("idSessao")] string IdSessao,
    [property: JsonPropertyName("numMsg")] long NumMsg,
    [property: JsonPropertyName("parte")] int Parte,
    [property: JsonPropertyName("totalPartes")] int TotalPartes,
    [property: JsonPropertyName("idsAlarmesAtivos")] int[] IdsAlarmesAtivos,
    [property: JsonPropertyName("timestamp")] DateTime Timestamp);

public static class MensagensM3
{
    public static byte[] ParaBytes<T>(T mensagem) => JsonSerializer.SerializeToUtf8Bytes(mensagem);

    public static string? LerTipo(ReadOnlySpan<byte> dados)
    {
        try
        {
            var reader = new Utf8JsonReader(dados);
            using var documento = JsonDocument.ParseValue(ref reader);
            return documento.RootElement.TryGetProperty("tipo", out var tipo) && tipo.ValueKind == JsonValueKind.String
                ? tipo.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static T? Ler<T>(ReadOnlySpan<byte> dados) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(dados);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
