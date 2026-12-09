using System.Text;
using M5.Comum;

namespace M5.Testes;

public class MensagensM3Testes
{
    private static readonly DateTime Hora = new(2026, 10, 29, 18, 30, 0, DateTimeKind.Utc);
    private const string Sessao = "c1a7e3b2-6d0f-4a8e-9b51-2f6c0d9e7a14";

    private static string[] Campos(byte[] json)
    {
        using var documento = System.Text.Json.JsonDocument.Parse(json);
        return documento.RootElement.EnumerateObject().Select(campo => campo.Name).ToArray();
    }

    [Fact]
    public void Alarme_tem_os_campos_do_formato_combinado()
    {
        var alarme = new MensagemAlarmeM3(TipoM3.Alarme, Sessao, 7, 41, 1, 1, 1, CodEvento.Queda, 3,
            new[] { 1021 }, new[] { CasaM3.De(1021, -18.919463, -48.277123) }, -18.91946, -48.27713, 85, Hora);

        Assert.Equal(new[] { "tipo", "idSessao", "idAlarme", "numMsg", "parte", "totalPartes", "regra", "codEvento",
            "qtdPacotes", "idsCasas", "casas", "centroLat", "centroLon", "raioM", "timestamp" }, Campos(MensagensM3.ParaBytes(alarme)));

        string json = Encoding.UTF8.GetString(MensagensM3.ParaBytes(alarme));
        Assert.Contains("{\"id\":1021,\"lat\":-18.919463,\"lon\":-48.277123}", json);
        Assert.Contains("\"tipo\":\"ALARME_CEP\"", json);
        Assert.Contains("\"timestamp\":\"2026-10-29T18:30:00Z\"", json);
    }

    [Fact]
    public void Fim_inicio_e_sessao_tem_os_campos_do_formato_combinado()
    {
        Assert.Equal(new[] { "tipo", "idSessao", "idAlarme", "numMsg", "parte", "totalPartes", "regra", "timestamp" },
            Campos(MensagensM3.ParaBytes(new MensagemFimM3(TipoM3.Fim, Sessao, 7, 212, 1, 1, 2, Hora))));
        Assert.Equal(new[] { "tipo", "idSessao", "numMsg", "parte", "totalPartes", "timestamp" },
            Campos(MensagensM3.ParaBytes(new MensagemInicioSessaoM3(TipoM3.InicioSessao, Sessao, 1, 1, 1, Hora))));
        Assert.Equal(new[] { "tipo", "idSessao", "numMsg", "parte", "totalPartes", "idsAlarmesAtivos", "timestamp" },
            Campos(MensagensM3.ParaBytes(new MensagemSessaoM3(TipoM3.Sessao, Sessao, 120, 1, 1, new[] { 7, 8 }, Hora))));
    }

    [Fact]
    public void Coordenadas_das_casas_vao_com_6_casas_decimais()
    {
        var casa = CasaM3.De(1, -18.91946312345, -48.27712398765);
        Assert.Equal(-18.919463, casa.Lat);
        Assert.Equal(-48.277124, casa.Lon);
    }

    [Fact]
    public void Le_o_tipo_e_a_mensagem_de_volta()
    {
        var fim = new MensagemFimM3(TipoM3.Fim, Sessao, 7, 212, 1, 1, 0, Hora);
        byte[] bytes = MensagensM3.ParaBytes(fim);

        Assert.Equal(TipoM3.Fim, MensagensM3.LerTipo(bytes));
        Assert.Equal(fim, MensagensM3.Ler<MensagemFimM3>(bytes));
        Assert.Null(MensagensM3.LerTipo("isso nao é json"u8));
    }
}

public class DivisorPartesTestes
{
    private static readonly DateTime Hora = new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);

    private static (MensagemAlarmeM3 Modelo, List<CasaM3> Casas) Alarme(int quantidade)
    {
        var sorteio = new Random(3);
        var casas = Enumerable.Range(0, quantidade)
            .Select(i => CasaM3.De(100_000 + sorteio.Next(200_000),
                Recorte.LatMin + sorteio.NextDouble() * (Recorte.LatMax - Recorte.LatMin),
                Recorte.LonMin + sorteio.NextDouble() * (Recorte.LonMax - Recorte.LonMin)))
            .ToList();
        var modelo = new MensagemAlarmeM3(TipoM3.Atualizacao, "c1a7e3b2-6d0f-4a8e-9b51-2f6c0d9e7a14", 7, 42, 0, 0,
            1, CodEvento.Queda, quantidade, Array.Empty<int>(), Array.Empty<CasaM3>(), -18.91946, -48.27713, 110, Hora);
        return (modelo, casas);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(400)]
    [InlineData(1_000)]
    [InlineData(20_000)]
    public void Nenhuma_parte_passa_de_1200_bytes_e_todas_as_casas_voltam(int quantidade)
    {
        var (modelo, casas) = Alarme(quantidade);
        var partes = M5.Cep.Logica.DivisorPartes.Dividir(modelo, casas, tamanhoMaximo: 1_200);

        Assert.All(partes, parte =>
        {
            Assert.InRange(MensagensM3.ParaBytes(parte).Length, 1, 1_200);
            Assert.Equal(42, parte.NumMsg);
            Assert.Equal(partes.Count, parte.TotalPartes);
            Assert.Equal(parte.IdsCasas, parte.Casas.Select(casa => casa.Id));
        });
        Assert.Equal(Enumerable.Range(1, partes.Count), partes.Select(parte => parte.Parte));
        Assert.Equal(casas, partes.SelectMany(parte => parte.Casas));
    }

    [Theory]
    [InlineData(50, 4)]
    [InlineData(400, 25)]
    [InlineData(1_000, 63)]
    public void Numero_de_partes_fica_perto_do_estimado_com_o_m3(int quantidade, int estimado)
    {
        var (modelo, casas) = Alarme(quantidade);
        int partes = M5.Cep.Logica.DivisorPartes.Dividir(modelo, casas, 1_200).Count;
        Assert.InRange(partes, estimado - 2, estimado + 3);
    }

    [Fact]
    public void Sem_casas_vai_uma_parte_com_as_listas_vazias()
    {
        var (modelo, _) = Alarme(0);
        var parte = Assert.Single(M5.Cep.Logica.DivisorPartes.Dividir(modelo, new List<CasaM3>(), 1_200));
        Assert.Equal(1, parte.TotalPartes);
        Assert.Empty(parte.Casas);
    }
}

public class TetoEnvioTestes
{
    private static readonly DateTime T0 = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    private static DateTime Mandar(M5.Cep.Logica.TetoEnvio teto, int partes, DateTime inicio)
    {
        DateTime agora = inicio;
        for (int i = 0; i < partes; i++)
        {
            agora += teto.Espera(agora);
            teto.Gastar(agora);
        }
        return agora;
    }

    [Fact]
    public void Rajada_de_100_sai_na_hora_e_a_101a_espera_meio_milissegundo()
    {
        var teto = new M5.Cep.Logica.TetoEnvio(partesPorSegundo: 2_000, rajada: 100);
        for (int i = 0; i < 100; i++)
        {
            Assert.Equal(TimeSpan.Zero, teto.Espera(T0));
            teto.Gastar(T0);
        }
        Assert.Equal(TimeSpan.FromMilliseconds(0.5), teto.Espera(T0));
    }

    [Fact]
    public void Mensagem_de_1180_partes_leva_cerca_de_0_54_s()
    {
        var teto = new M5.Cep.Logica.TetoEnvio(2_000, 100);
        double segundos = (Mandar(teto, 1_180, T0) - T0).TotalSeconds;
        Assert.InRange(segundos, 0.539, 0.541);
    }

    [Fact]
    public void Parado_muito_tempo_o_balde_nao_passa_da_rajada()
    {
        var teto = new M5.Cep.Logica.TetoEnvio(2_000, 100);
        DateTime depois = Mandar(teto, 100, T0).AddSeconds(30);
        DateTime fim = Mandar(teto, 101, depois);
        Assert.Equal(TimeSpan.FromMilliseconds(0.5), fim - depois);
    }

    [Fact]
    public void Em_um_segundo_saem_no_maximo_2100_partes()
    {
        var teto = new M5.Cep.Logica.TetoEnvio(2_000, 100);
        int partes = 0;
        DateTime agora = T0;
        while (true)
        {
            agora += teto.Espera(agora);
            if (agora > T0.AddSeconds(1)) break;
            teto.Gastar(agora);
            partes++;
        }
        Assert.InRange(partes, 2_000, 2_101);
    }
}

public class FilaSaidaTestes
{
    private static readonly DateTime T0 = new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);
    private static DateTime Em(double segundos) => T0.AddSeconds(segundos);

    private static M5.Cep.Logica.FilaSaida Criar() => new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));

    private static M5.Cep.Logica.MensagemSaida Mensagem(M5.Cep.Logica.TipoMensagem tipo, int idAlarme, int casas, int regra = 1) =>
        new(tipo, idAlarme, regra, CodEvento.Queda,
            Enumerable.Range(1, casas).Select(id => new M5.Cep.Logica.CasaAlarme(id, 0, 0)).ToList(),
            casas, 0, 0, 0, T0, null);

    private static string Resumo(IEnumerable<M5.Cep.Logica.EnvioPronto> envios) =>
        string.Join(" ", envios.Select(envio => envio.Tipo + (envio.Mensagem is null ? "" : $"#{envio.Mensagem.IdAlarme}:{envio.Mensagem.Casas.Count}")));

    [Fact]
    public void Alarme_sai_na_hora_e_as_atualizacoes_do_intervalo_vao_juntas_na_mais_recente()
    {
        var fila = Criar();
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Alarme, 1, 50), Em(0));
        Assert.Equal("Alarme#1:50", Resumo(fila.Prontas(Em(0))));

        for (int casas = 51; casas <= 94; casas++)
            fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Atualizacao, 1, casas), Em(0.01 * (casas - 50)));
        Assert.Empty(fila.Prontas(Em(0.9)));

        Assert.Equal("Atualizacao#1:94", Resumo(fila.Prontas(Em(1.0))));
        Assert.Empty(fila.Prontas(Em(1.5)));
    }

    [Fact]
    public void Fim_sai_na_hora_e_descarta_a_atualizacao_pendente()
    {
        var fila = Criar();
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Alarme, 1, 50), Em(0));
        fila.Prontas(Em(0));
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Atualizacao, 1, 40, regra: 2), Em(0.3));
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Fim, 1, 0, regra: 2), Em(0.5));

        Assert.Equal("Fim#1:0", Resumo(fila.Prontas(Em(0.5))));
        Assert.Empty(fila.Prontas(Em(2)));
        Assert.Empty(fila.AlarmesAtivos);
        Assert.False(fila.TemPendencias);
    }

    [Fact]
    public void Reenvio_periodico_so_dos_alarmes_parados_cada_um_no_seu_tempo()
    {
        var fila = Criar();
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Alarme, 1, 50), Em(0));
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Alarme, 2, 60), Em(0));
        fila.Prontas(Em(0));
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Atualizacao, 2, 70), Em(5));
        Assert.Equal("Atualizacao#2:70", Resumo(fila.Prontas(Em(5))));

        Assert.Equal("Atualizacao#1:50", Resumo(fila.Prontas(Em(10)).Where(e => e.Tipo != M5.Cep.Logica.TipoEnvio.Sessao)));
        Assert.Equal("Atualizacao#2:70", Resumo(fila.Prontas(Em(15))));
    }

    [Fact]
    public void Sessao_sai_a_cada_10_s_com_os_alarmes_ativos()
    {
        var fila = Criar();
        fila.IniciarSessao(Em(0));
        Assert.Equal("InicioSessao", Resumo(fila.Prontas(Em(0))));

        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Alarme, 7, 50), Em(1));
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Alarme, 8, 50), Em(1));
        fila.Prontas(Em(1));
        fila.Receber(Mensagem(M5.Cep.Logica.TipoMensagem.Fim, 7, 0), Em(2));
        fila.Prontas(Em(2));

        var sessao = Assert.Single(fila.Prontas(Em(10)), envio => envio.Tipo == M5.Cep.Logica.TipoEnvio.Sessao);
        Assert.Equal(new[] { 8 }, sessao.IdsAlarmesAtivos);
        Assert.DoesNotContain(fila.Prontas(Em(15)), envio => envio.Tipo == M5.Cep.Logica.TipoEnvio.Sessao);
        Assert.Contains(fila.Prontas(Em(20)), envio => envio.Tipo == M5.Cep.Logica.TipoEnvio.Sessao);
    }
}

public class T4EnvioTestes
{
    [Fact]
    public void Manda_inicio_alarme_em_partes_e_fim_com_numMsg_crescente()
    {
        using var recepcao = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        recepcao.Client.ReceiveTimeout = 2_000;
        int porta = ((System.Net.IPEndPoint)recepcao.Client.LocalEndPoint!).Port;

        var config = new M5.Cep.ConfiguracaoCep { EnderecoBroadcast = "127.0.0.1", PortaModuloTres = porta };
        var fila = new System.Collections.Concurrent.BlockingCollection<M5.Cep.Logica.MensagemSaida>();
        long numMsg = 0;
        using var envio = new System.Net.Sockets.UdpClient();
        var t4 = new M5.Cep.Threads.T4Envio(config, "sessao-teste", () => Interlocked.Increment(ref numMsg),
            fila, envio, aoEnviar: _ => { }, avisar: _ => { });
        t4.Iniciar();

        var casas = Enumerable.Range(1, 100).Select(id => new M5.Cep.Logica.CasaAlarme(id, -18.919 + id * 1e-5, -48.277)).ToList();
        fila.Add(new M5.Cep.Logica.MensagemSaida(M5.Cep.Logica.TipoMensagem.Alarme, 1, 1, CodEvento.Queda, casas, 100,
            -18.9185, -48.277, 56, DateTime.UtcNow, 3));
        fila.Add(new M5.Cep.Logica.MensagemSaida(M5.Cep.Logica.TipoMensagem.Fim, 1, 2, CodEvento.Retomada,
            Array.Empty<M5.Cep.Logica.CasaAlarme>(), 100, 0, 0, 0, DateTime.UtcNow, null));

        var recebidas = new List<(string Tipo, byte[] Bytes)>();
        var origem = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
        while (recebidas.Count == 0 || recebidas[^1].Tipo != TipoM3.Fim)
        {
            byte[] bytes = recepcao.Receive(ref origem);
            recebidas.Add((MensagensM3.LerTipo(bytes)!, bytes));
        }
        t4.Parar(TimeSpan.FromSeconds(2));

        var inicio = MensagensM3.Ler<MensagemInicioSessaoM3>(recebidas[0].Bytes)!;
        Assert.Equal(1, inicio.NumMsg);
        Assert.Equal("sessao-teste", inicio.IdSessao);

        var partes = recebidas.Where(r => r.Tipo == TipoM3.Alarme).Select(r => MensagensM3.Ler<MensagemAlarmeM3>(r.Bytes)!).ToList();
        Assert.True(partes.Count > 1);
        Assert.All(partes, parte => Assert.Equal(2, parte.NumMsg));
        Assert.All(recebidas.Where(r => r.Tipo == TipoM3.Alarme), r => Assert.True(r.Bytes.Length <= 1_200));
        Assert.Equal(100, partes.SelectMany(parte => parte.Casas).Count());
        Assert.Equal(partes.Count, partes[0].TotalPartes);

        var fim = MensagensM3.Ler<MensagemFimM3>(recebidas[^1].Bytes)!;
        Assert.Equal(3, fim.NumMsg);
        Assert.Equal(2, fim.Regra);
        Assert.Equal(3, t4.Retrato.Mensagens);
    }

    [Fact]
    public void Alarme_de_20000_casas_chega_inteiro_respeitando_o_teto()
    {
        using var recepcao = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        recepcao.Client.ReceiveBufferSize = 4 * 1024 * 1024;
        recepcao.Client.ReceiveTimeout = 3_000;
        int porta = ((System.Net.IPEndPoint)recepcao.Client.LocalEndPoint!).Port;

        var config = new M5.Cep.ConfiguracaoCep { EnderecoBroadcast = "127.0.0.1", PortaModuloTres = porta };
        var fila = new System.Collections.Concurrent.BlockingCollection<M5.Cep.Logica.MensagemSaida>();
        long numMsg = 0;
        using var envio = new System.Net.Sockets.UdpClient();
        var t4 = new M5.Cep.Threads.T4Envio(config, "sessao-teste", () => Interlocked.Increment(ref numMsg),
            fila, envio, aoEnviar: _ => { }, avisar: _ => { });
        t4.Iniciar();

        var casas = Enumerable.Range(100_001, 20_000)
            .Select(id => new M5.Cep.Logica.CasaAlarme(id, -18.919 + (id % 200) * 1e-5, -48.277 + (id / 200 % 200) * 1e-5)).ToList();
        fila.Add(new M5.Cep.Logica.MensagemSaida(M5.Cep.Logica.TipoMensagem.Alarme, 1, 1, CodEvento.Queda, casas, 20_000,
            -18.918, -48.276, 160, DateTime.UtcNow, 3));

        var partes = new List<MensagemAlarmeM3>();
        var origem = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan primeira = TimeSpan.Zero;
        while (partes.Count == 0 || partes.Count < partes[0].TotalPartes)
        {
            byte[] bytes = recepcao.Receive(ref origem);
            if (MensagensM3.LerTipo(bytes) != TipoM3.Alarme) continue;
            if (partes.Count == 0) primeira = relogio.Elapsed;
            partes.Add(MensagensM3.Ler<MensagemAlarmeM3>(bytes)!);
        }
        TimeSpan duracao = relogio.Elapsed - primeira;
        t4.Parar(TimeSpan.FromSeconds(2));

        Assert.InRange(partes.Count, 1_100, 1_300);
        Assert.Equal(20_000, partes.SelectMany(parte => parte.Casas).Select(casa => casa.Id).Distinct().Count());
        double esperado = (partes.Count - 100) / 2_000.0;
        Assert.InRange(duracao.TotalSeconds, esperado * 0.9, esperado + 0.5);
    }

    [Fact]
    public void Erro_numa_parte_nao_interrompe_as_outras()
    {
        var config = new M5.Cep.ConfiguracaoCep();
        var fila = new System.Collections.Concurrent.BlockingCollection<M5.Cep.Logica.MensagemSaida>();
        var saidas = new System.Collections.Concurrent.ConcurrentQueue<byte[]>();
        var avisos = new System.Collections.Concurrent.ConcurrentQueue<string>();
        int partesDoAlarme = 0;
        long numMsg = 0;
        using var socket = new System.Net.Sockets.UdpClient();
        var t4 = new M5.Cep.Threads.T4Envio(config, "sessao-teste", () => Interlocked.Increment(ref numMsg),
            fila, socket, aoEnviar: _ => { }, avisar: avisos.Enqueue,
            enviarParte: bytes =>
            {
                if (MensagensM3.LerTipo(bytes) == TipoM3.Alarme && ++partesDoAlarme is 2 or 5)
                    throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.NoBufferSpaceAvailable);
                saidas.Enqueue(bytes);
            });
        t4.Iniciar();

        var casas = Enumerable.Range(1, 200).Select(id => new M5.Cep.Logica.CasaAlarme(id, -18.919 + id * 1e-5, -48.277)).ToList();
        fila.Add(new M5.Cep.Logica.MensagemSaida(M5.Cep.Logica.TipoMensagem.Alarme, 1, 1, CodEvento.Queda, casas, 200,
            -18.918, -48.277, 30, DateTime.UtcNow, 3));
        Assert.True(SpinWait.SpinUntil(() => t4.Retrato.Mensagens == 2, TimeSpan.FromSeconds(3)));
        t4.Parar(TimeSpan.FromSeconds(2));

        var alarme = saidas.Where(bytes => MensagensM3.LerTipo(bytes) == TipoM3.Alarme)
            .Select(bytes => MensagensM3.Ler<MensagemAlarmeM3>(bytes)!).ToList();
        int total = alarme[0].TotalPartes;
        Assert.Equal(total - 2, alarme.Count);
        Assert.DoesNotContain(alarme, parte => parte.Parte is 2 or 5);
        Assert.Equal(2, t4.Retrato.Erros);
        Assert.Equal(1 + total - 2, t4.Retrato.Partes);
        Assert.Single(avisos);
        Assert.Contains($"2 de {total} parte(s)", avisos.Single());
    }
}

public class CapturadorTestes
{
    private static readonly DateTime T0 = new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);
    private const string Sessao = "sessao-a";

    private static List<byte[]> Alarme(string tipo, int idAlarme, long numMsg, int casas, string sessao = Sessao)
    {
        var modelo = new MensagemAlarmeM3(tipo, sessao, idAlarme, numMsg, 0, 0, 1, CodEvento.Queda, casas,
            Array.Empty<int>(), Array.Empty<CasaM3>(), -18.919, -48.277, 50, T0);
        var lista = Enumerable.Range(1, casas).Select(id => CasaM3.De(100_000 + id, -18.919, -48.277)).ToList();
        return M5.Cep.Logica.DivisorPartes.Dividir(modelo, lista, 1_200).Select(p => MensagensM3.ParaBytes(p)).ToList();
    }

    private static byte[] Fim(int idAlarme, long numMsg) => MensagensM3.ParaBytes(new MensagemFimM3(TipoM3.Fim, Sessao, idAlarme, numMsg, 1, 1, 2, T0));
    private static byte[] SessaoCep(long numMsg, params int[] ativos) => MensagensM3.ParaBytes(new MensagemSessaoM3(TipoM3.Sessao, Sessao, numMsg, 1, 1, ativos, T0));

    private static M5.Ferramentas.EstadoCapturador Criar(bool perderAlarme = false, bool perderFim = false) =>
        new(perderAlarme, perderFim, TimeSpan.FromSeconds(1));

    private static void ReceberTodas(M5.Ferramentas.EstadoCapturador estado, IEnumerable<byte[]> partes, DateTime agora)
    {
        foreach (var parte in partes) estado.Receber(parte, agora);
    }

    [Fact]
    public void Junta_as_partes_e_poe_o_alarme_no_mapa()
    {
        var estado = Criar();
        var partes = Alarme(TipoM3.Alarme, 1, numMsg: 2, casas: 100);
        ReceberTodas(estado, partes.Take(partes.Count - 1), T0);
        Assert.Empty(estado.Mapa);

        estado.Receber(partes[^1], T0);
        Assert.Equal(100, Assert.Single(estado.Mapa).Casas);
    }

    [Fact]
    public void Mensagem_incompleta_e_descartada_depois_de_1_s()
    {
        var estado = Criar();
        var partes = Alarme(TipoM3.Alarme, 1, numMsg: 2, casas: 100);
        ReceberTodas(estado, partes.Take(partes.Count - 1), T0);

        var linhas = estado.Receber(SessaoCep(3), T0.AddSeconds(1.5));
        Assert.Contains(linhas, linha => linha.Contains("descartada incompleta"));
        estado.Receber(partes[^1], T0.AddSeconds(1.6));
        Assert.Empty(estado.Mapa);
    }

    [Fact]
    public void NumMsg_antigo_nao_sobrescreve_e_fim_nao_deixa_reabrir()
    {
        var estado = Criar();
        ReceberTodas(estado, Alarme(TipoM3.Atualizacao, 1, numMsg: 10, casas: 80), T0);
        ReceberTodas(estado, Alarme(TipoM3.Atualizacao, 1, numMsg: 9, casas: 60), T0);
        Assert.Equal(80, estado.Mapa[0].Casas);

        estado.Receber(Fim(1, numMsg: 11), T0);
        ReceberTodas(estado, Alarme(TipoM3.Atualizacao, 1, numMsg: 12, casas: 70), T0);
        Assert.Empty(estado.Mapa);
    }

    [Fact]
    public void Sessao_cep_apaga_o_que_nao_esta_na_lista_e_sessao_nova_limpa_tudo()
    {
        var estado = Criar();
        ReceberTodas(estado, Alarme(TipoM3.Alarme, 1, numMsg: 2, casas: 50), T0);
        ReceberTodas(estado, Alarme(TipoM3.Alarme, 2, numMsg: 3, casas: 50), T0);
        estado.Receber(SessaoCep(4, 2), T0);
        Assert.Equal(new[] { 2 }, estado.Mapa.Select(alarme => alarme.IdAlarme));

        ReceberTodas(estado, Alarme(TipoM3.Alarme, 1, numMsg: 1, casas: 50, sessao: "sessao-b"), T0);
        Assert.Equal("sessao-b", estado.Sessao);
        Assert.Equal(new[] { 1 }, estado.Mapa.Select(alarme => alarme.IdAlarme));
    }

    [Fact]
    public void Perde_de_proposito_o_primeiro_alarme_e_o_primeiro_fim()
    {
        var estado = Criar(perderAlarme: true, perderFim: true);
        ReceberTodas(estado, Alarme(TipoM3.Alarme, 1, numMsg: 2, casas: 100), T0);
        Assert.Empty(estado.Mapa);

        ReceberTodas(estado, Alarme(TipoM3.Atualizacao, 1, numMsg: 3, casas: 100), T0.AddSeconds(10));
        Assert.Single(estado.Mapa);

        estado.Receber(Fim(1, numMsg: 4), T0.AddSeconds(11));
        Assert.Single(estado.Mapa);
        estado.Receber(SessaoCep(5), T0.AddSeconds(20));
        Assert.Empty(estado.Mapa);
    }
}

public class InjetorTestes
{
    [Fact]
    public void Invalidos_sao_todos_recusados_pela_validacao()
    {
        var pacotes = M5.Ferramentas.Injetor.Pacotes("invalidos", 14);
        Assert.Equal(14, pacotes.Count);
        Assert.All(pacotes, bytes => Assert.False(PacoteEvento.TentarLer(bytes, out _, maximoIdCasa: 300_000)));
    }

    [Fact]
    public void Perdidos_dao_3_perdas_no_controle_do_numPct()
    {
        var controle = new M5.Cep.Logica.ControleNumPct(300_000, TimeSpan.FromSeconds(11), TimeSpan.FromSeconds(10));
        foreach (var bytes in M5.Ferramentas.Injetor.Pacotes("perdidos"))
        {
            Assert.True(PacoteEvento.TentarLer(bytes, out var pacote, 300_000));
            controle.Registrar(pacote!.IdCasa, pacote.CodEvento, pacote.NumPct, TimeSpan.Zero);
        }
        Assert.Equal(3, controle.PerdidosTotal);
    }

    [Fact]
    public void Repetidos_somam_qtdPacotes_e_a_retomada_repetida_e_ignorada()
    {
        var tabela = new M5.Cep.Logica.TabelaAlarmes(new M5.Cep.ConfiguracaoCep());
        var mensagens = new List<M5.Cep.Logica.MensagemSaida?>();
        foreach (var bytes in M5.Ferramentas.Injetor.Pacotes("repetidos"))
        {
            PacoteEvento.TentarLer(bytes, out var pacote, 300_000);
            if (pacote!.CodEvento == CodEvento.Queda) mensagens.AddRange(tabela.Queda(pacote, DateTime.UtcNow));
            else mensagens.Add(tabela.Retomada(pacote, DateTime.UtcNow));
        }

        var alarme = Assert.Single(tabela.Alarmes());
        Assert.Equal(60, alarme.CasasAfetadas);
        Assert.Equal(65, alarme.QtdPacotes);
        Assert.Equal(1, alarme.Retomadas);
        Assert.Null(mensagens[^1]);
    }
}
