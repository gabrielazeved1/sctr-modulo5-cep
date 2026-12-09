using System.Text;
using M5.Comum;

namespace M5.Testes;

public class PacoteEventoTestes
{
    [Fact]
    public void Json_usa_os_nomes_do_formato_combinado()
    {
        var pacote = new PacoteEvento(1021, CodEvento.Queda, -18.919463, -48.277123,
            new DateTime(2026, 10, 28, 18, 30, 0, DateTimeKind.Utc), 48213);
        var json = Encoding.UTF8.GetString(pacote.ParaBytes());

        foreach (var campo in new[] { "\"idCasa\"", "\"codEvento\"", "\"lat\"", "\"lon\"", "\"timestamp\"", "\"numPct\"" })
            Assert.Contains(campo, json);
    }

    [Fact]
    public void Ida_e_volta_preserva_o_pacote()
    {
        var pacote = new PacoteEvento(7, CodEvento.Retomada, -18.92, -48.27, DateTime.UtcNow, 3);
        Assert.True(PacoteEvento.TentarLer(pacote.ParaBytes(), out var lido));
        Assert.Equal(pacote, lido);
    }

    [Theory]
    [InlineData("isso não é json")]
    [InlineData("{\"idCasa\":1,\"codEvento\":9,\"lat\":0,\"lon\":0,\"timestamp\":\"2026-10-28T18:30:00Z\",\"numPct\":1}")]
    public void Pacote_invalido_e_recusado(string texto)
    {
        Assert.False(PacoteEvento.TentarLer(Encoding.UTF8.GetBytes(texto), out var lido));
        Assert.Null(lido);
    }

    private const string Valido =
        "{\"idCasa\":1021,\"codEvento\":1,\"lat\":-18.919,\"lon\":-48.277,\"timestamp\":\"2026-10-28T18:30:00.123Z\",\"numPct\":5}";

    [Fact]
    public void Pacote_completo_continua_valido()
    {
        Assert.True(PacoteEvento.TentarLer(Encoding.UTF8.GetBytes(Valido), out var lido, maximoIdCasa: 300_000));
        Assert.Equal(1021, lido!.IdCasa);
    }

    [Fact]
    public void Json_vazio_e_recusado()
    {
        Assert.False(PacoteEvento.TentarLer("{}"u8, out _));
    }

    [Theory]
    [InlineData("idCasa")]
    [InlineData("codEvento")]
    [InlineData("lat")]
    [InlineData("lon")]
    [InlineData("timestamp")]
    [InlineData("numPct")]
    public void Pacote_sem_um_dos_campos_e_recusado(string campo)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(Valido)!.AsObject();
        json.Remove(campo);
        Assert.False(PacoteEvento.TentarLer(Encoding.UTF8.GetBytes(json.ToJsonString()), out _));
    }

    [Theory]
    [InlineData("\"idCasa\":1021", "\"idCasa\":0")]
    [InlineData("\"idCasa\":1021", "\"idCasa\":300001")]
    [InlineData("\"numPct\":5", "\"numPct\":0")]
    [InlineData("\"idCasa\":1021", "\"idCasa\":\"abc\"")]
    [InlineData("\"lat\":-18.919", "\"lat\":null")]
    [InlineData("2026-10-28T18:30:00.123Z", "ontem")]
    public void Pacote_com_valor_fora_da_faixa_ou_tipo_errado_e_recusado(string trecho, string trocarPor)
    {
        string texto = Valido.Replace(trecho, trocarPor);
        Assert.False(PacoteEvento.TentarLer(Encoding.UTF8.GetBytes(texto), out _, maximoIdCasa: 300_000));
    }
}

public class GeoTestes
{
    [Fact]
    public void Um_milesimo_de_grau_de_latitude_tem_cerca_de_111_metros()
    {
        double distancia = Geo.Distancia(-18.919, -48.277, -18.918, -48.277);
        Assert.InRange(distancia, 111.0, 111.7);
    }

    [Fact]
    public void Conversao_para_metros_e_de_volta_e_exata()
    {
        var (x, y) = Geo.ParaMetros(-18.9302, -48.2881);
        var (lat, lon) = Geo.ParaGraus(x, y);

        Assert.Equal(-18.9302, lat, 9);
        Assert.Equal(-48.2881, lon, 9);
    }

    [Fact]
    public void Recorte_tem_cerca_de_5_3_por_4_5_km()
    {
        double largura = Geo.Distancia(Recorte.LatCentro, Recorte.LonMin, Recorte.LatCentro, Recorte.LonMax);
        double altura = Geo.Distancia(Recorte.LatMin, Recorte.LonCentro, Recorte.LatMax, Recorte.LonCentro);
        Assert.InRange(largura, 5200, 5300);
        Assert.InRange(altura, 4400, 4500);
    }
}

public class GradeCelulasTestes
{
    [Fact]
    public void Acha_so_as_vizinhas_dentro_do_raio()
    {
        var grade = new GradeCelulas(100);
        grade.Inserir(1, 0, 0);
        grade.Inserir(2, 60, 0);
        grade.Inserir(3, 99, 10);
        grade.Inserir(4, 150, 0);
        grade.Inserir(5, -70, -70);

        var ids = grade.Vizinhos(0, 0, 100).OrderBy(id => id).ToArray();
        Assert.Equal(new[] { 1, 2, 3, 5 }, ids);
    }

    [Fact]
    public void Raio_maior_que_a_celula_tambem_funciona()
    {
        var grade = new GradeCelulas(100);
        grade.Inserir(1, 250, 0);
        Assert.Contains(1, grade.Vizinhos(0, 0, 300));
        Assert.DoesNotContain(1, grade.Vizinhos(0, 0, 200));
    }

    [Fact]
    public void Remover_tira_a_casa()
    {
        var grade = new GradeCelulas(100);
        grade.Inserir(1, 10, 10);
        Assert.True(grade.Remover(1, 10, 10));
        Assert.Empty(grade.Vizinhos(10, 10, 50));
    }
}

public class RegistroLogTestes
{
    [Fact]
    public void Grava_as_linhas_no_arquivo()
    {
        string pasta = Path.Combine(Path.GetTempPath(), "m5_testes_" + Guid.NewGuid());
        string caminho;
        using (var log = new RegistroLog("teste", pasta))
        {
            log.Escrever("linha 1");
            log.Escrever("linha 2");
            caminho = log.Caminho;
        }

        Assert.Equal(new[] { "linha 1", "linha 2" }, File.ReadAllLines(caminho));
        Directory.Delete(pasta, recursive: true);
    }
}

public class RegistroLogLimpezaTestes
{
    [Fact]
    public void Guarda_so_os_10_arquivos_mais_recentes()
    {
        string pasta = Path.Combine(Path.GetTempPath(), "m5_testes_" + Guid.NewGuid());
        Directory.CreateDirectory(pasta);

        for (int i = 10; i <= 20; i++)
            File.WriteAllText(Path.Combine(pasta, $"teste_20200101_0000{i}.log"), "");

        string novo;
        using (var log = new RegistroLog("teste", pasta, manterUltimos: 10))
            novo = log.Caminho;

        var restantes = Directory.GetFiles(pasta, "teste_*.log");
        Assert.Equal(10, restantes.Length);
        Assert.Contains(novo, restantes);
        Assert.DoesNotContain(Path.Combine(pasta, "teste_20200101_000010.log"), restantes);
        Directory.Delete(pasta, recursive: true);
    }
}

public class MedidorProcessadorTestes
{
    [Fact]
    public void Uso_fica_entre_0_e_100_e_sobe_com_trabalho()
    {
        var medidor = new MedidorProcessador();
        medidor.Ler();

        var fim = DateTime.UtcNow.AddMilliseconds(300);
        Parallel.For(0, 2, _ =>
        {
            double soma = 0;
            while (DateTime.UtcNow < fim)
                soma += Math.Sqrt(soma + 1);
        });
        double uso = medidor.Ler();

        Assert.InRange(uso, 0.1, 100);
        Assert.InRange(medidor.Media(), 0.1, 100);
        Assert.True(medidor.Nucleos >= 1);
    }
}
