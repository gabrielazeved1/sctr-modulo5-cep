using M5.Cep;
using M5.Cep.Logica;
using M5.Comum;

namespace M5.Testes;

public class AlarmeTestes
{
    private static readonly DateTime Agora = new(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);

    private static CasaAlarme Casa(int id, double x, double y)
    {
        var (lat, lon) = Geo.ParaGraus(x, y);
        return new CasaAlarme(id, lat, lon);
    }

    [Fact]
    public void Retomada_tira_da_lista_atual_mas_continua_nas_afetadas()
    {
        var alarme = new Alarme(ordem: 1);
        alarme.IncluirCasa(Casa(1, 0, 0), Agora);
        alarme.IncluirCasa(Casa(2, 10, 0), Agora);

        Assert.True(alarme.MarcarRetomada(2));
        Assert.False(alarme.MarcarRetomada(2));
        Assert.Equal(2, alarme.CasasAfetadas);
        Assert.Equal(1, alarme.CasasNaListaAtual);
        Assert.Equal(new[] { 1 }, alarme.ListaAtual().Select(casa => casa.Id));

        alarme.DesmarcarRetomada(2);
        Assert.Equal(2, alarme.CasasNaListaAtual);
    }

    [Fact]
    public void Inicio_da_janela_e_a_queda_mais_antiga()
    {
        var alarme = new Alarme(ordem: 1);
        alarme.IncluirCasa(Casa(1, 0, 0), Agora.AddSeconds(2));
        alarme.IncluirCasa(Casa(2, 0, 0), Agora);
        alarme.IncluirCasa(Casa(3, 0, 0), Agora.AddSeconds(5));
        Assert.Equal(Agora, alarme.Inicio);
    }

    [Fact]
    public void Fica_cheio_no_limite_de_casas()
    {
        var alarme = new Alarme(ordem: 1);
        for (int id = 1; id <= 3; id++) alarme.IncluirCasa(Casa(id, id, 0), Agora);
        Assert.False(alarme.Cheio(maximoCasas: 4));
        alarme.IncluirCasa(Casa(4, 4, 0), Agora);
        Assert.True(alarme.Cheio(maximoCasas: 4));
    }

    [Fact]
    public void Centro_e_a_media_e_o_raio_cobre_todas_as_casas_da_lista_atual()
    {
        var alarme = new Alarme(ordem: 1);
        alarme.IncluirCasa(Casa(1, -30, -30), Agora);
        alarme.IncluirCasa(Casa(2, 30, -30), Agora);
        alarme.IncluirCasa(Casa(3, -30, 30), Agora);
        alarme.IncluirCasa(Casa(4, 30, 30), Agora);

        var (lat, lon, raio) = alarme.CentroERaio();
        var (x, y) = Geo.ParaMetros(lat, lon);
        Assert.InRange(x, -0.01, 0.01);
        Assert.InRange(y, -0.01, 0.01);
        Assert.Equal(43, raio);

        alarme.IncluirCasa(Casa(5, 300, 0), Agora);
        alarme.MarcarRetomada(5);
        Assert.Equal(43, alarme.CentroERaio().RaioMetros);
    }

    [Fact]
    public void Mensagem_de_fim_vai_sem_lista()
    {
        var alarme = new Alarme(ordem: 1) { IdAlarme = 7 };
        alarme.IncluirCasa(Casa(1, 0, 0), Agora);

        var fim = alarme.CriarMensagem(TipoMensagem.Fim, regra: 2, codEvento: CodEvento.Retomada, Agora);
        Assert.Equal(7, fim.IdAlarme);
        Assert.Empty(fim.Casas);

        var atualizacao = alarme.CriarMensagem(TipoMensagem.Atualizacao, regra: 1, codEvento: CodEvento.Queda, Agora);
        Assert.Single(atualizacao.Casas);
    }
}

public class AgrupamentoTestes
{
    private static readonly DateTime Inicio = new(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);

    private static List<MensagemSaida> Queda(Agrupamento regra, int idCasa, double x, double y, double ms)
    {
        var (lat, lon) = Geo.ParaGraus(x, y);
        DateTime timestamp = Inicio.AddMilliseconds(ms);
        var mensagens = regra.Queda(idCasa, lat, lon, timestamp, timestamp.AddMilliseconds(5));
        mensagens.AddRange(regra.Atualizacoes(timestamp.AddMilliseconds(5)));
        return mensagens;
    }

    private static List<(double X, double Y)> Bloco(int quantidade, int colunas, double espaco, double x0 = 0, double y0 = 0) =>
        Enumerable.Range(0, quantidade)
            .Select(i => (x0 + (i % colunas) * espaco, y0 + (i / colunas) * espaco))
            .ToList();

    private static Agrupamento Criar() => new(new ConfiguracaoCep());

    private static Agrupamento CriarComMaximo(int maximoCasas) =>
        new(new ConfiguracaoCep { MaximoCasasPorAlarme = maximoCasas });

    [Fact]
    public void C2_evento_de_94_casas_alarme_na_50a_queda_e_44_atualizacoes()
    {
        var regra = Criar();
        var posicoes = Bloco(94, colunas: 10, espaco: 9);
        var todas = new List<(int Queda, MensagemSaida Mensagem)>();

        for (int i = 0; i < 94; i++)
            foreach (var mensagem in Queda(regra, i + 1, posicoes[i].X, posicoes[i].Y, ms: i))
                todas.Add((i + 1, mensagem));

        var alarme = Assert.Single(todas, item => item.Mensagem.Tipo == TipoMensagem.Alarme);
        Assert.Equal(50, alarme.Queda);
        Assert.Equal(50, alarme.Mensagem.Casas.Count);
        Assert.Equal(1, alarme.Mensagem.IdAlarme);
        Assert.Equal(5, alarme.Mensagem.LatenciaMs!.Value, precision: 3);

        var atualizacoes = todas.Where(item => item.Mensagem.Tipo == TipoMensagem.Atualizacao).ToList();
        Assert.Equal(44, atualizacoes.Count);
        Assert.Equal(94, atualizacoes[^1].Mensagem.Casas.Count);

        Assert.Equal(EstadoAlarme.A3Ativo, Assert.Single(regra.Grupos).Estado);
        Assert.Equal(0, regra.QuedasRecentes);
    }

    [Fact]
    public void C2_terceira_queda_forma_o_grupo()
    {
        var regra = Criar();
        Queda(regra, 1, 0, 0, ms: 0);
        Queda(regra, 2, 9, 0, ms: 1);
        Assert.Empty(regra.Grupos);
        Assert.Equal(2, regra.QuedasRecentes);

        Queda(regra, 3, 18, 0, ms: 2);
        var grupo = Assert.Single(regra.Grupos);
        Assert.Equal(EstadoAlarme.A1Candidato, grupo.Estado);
        Assert.Equal(3, grupo.CasasAfetadas);
        Assert.Equal(3, grupo.QtdPacotes);
        Assert.Equal(Inicio, grupo.Inicio);
    }

    [Fact]
    public void C3_queda_repetida_so_soma_em_qtdPacotes()
    {
        var regra = Criar();
        var posicoes = Bloco(60, colunas: 10, espaco: 9);
        for (int i = 0; i < 60; i++) Queda(regra, i + 1, posicoes[i].X, posicoes[i].Y, ms: i);
        var alarme = Assert.Single(regra.Grupos);
        int pacotesAntes = alarme.QtdPacotes;

        var mensagens = Queda(regra, 10, posicoes[9].X, posicoes[9].Y, ms: 100);
        Assert.Empty(mensagens);
        Assert.Equal(pacotesAntes + 1, alarme.QtdPacotes);
        Assert.Equal(60, alarme.CasasAfetadas);
    }

    [Fact]
    public void C4_evento_de_5_casas_expira_sem_alarme()
    {
        var regra = Criar();
        var posicoes = Bloco(5, colunas: 5, espaco: 9);
        var mensagens = new List<MensagemSaida>();
        for (int i = 0; i < 5; i++) mensagens.AddRange(Queda(regra, i + 1, posicoes[i].X, posicoes[i].Y, ms: i));

        Assert.Equal(EstadoAlarme.A1Candidato, Assert.Single(regra.Grupos).Estado);
        regra.Expirar(Inicio.AddSeconds(10.001));
        Assert.Empty(regra.Grupos);
        Assert.Empty(mensagens);
    }

    [Fact]
    public void C9_quedas_isoladas_ficam_como_ruido_e_expiram()
    {
        var regra = Criar();
        for (int i = 0; i < 5; i++) Queda(regra, i + 1, i * 500, 0, ms: i);

        Assert.Empty(regra.Grupos);
        Assert.Equal(5, regra.QuedasRecentes);
        regra.Expirar(Inicio.AddSeconds(11));
        Assert.Equal(0, regra.QuedasRecentes);
    }

    [Fact]
    public void C10_queda_que_alcanca_dois_candidatos_une_o_mais_novo_ao_mais_antigo()
    {
        var regra = Criar();
        Queda(regra, 1, 0, 0, ms: 0);
        Queda(regra, 2, 5, 0, ms: 1);
        Queda(regra, 3, 10, 0, ms: 2);
        Queda(regra, 4, 140, 0, ms: 3);
        Queda(regra, 5, 145, 0, ms: 4);
        Queda(regra, 6, 150, 0, ms: 5);
        Assert.Equal(2, regra.Grupos.Count);
        var maisAntigo = regra.Grupos[0];

        var mensagens = Queda(regra, 7, 75, 0, ms: 6);

        var sobrou = Assert.Single(regra.Grupos);
        Assert.Same(maisAntigo, sobrou);
        Assert.Equal(7, sobrou.CasasAfetadas);
        Assert.Equal(7, sobrou.QtdPacotes);
        Assert.Empty(mensagens);
    }

    [Fact]
    public void C12_dois_eventos_de_600_encostados_viram_alarme_cheio_e_alarme_de_continuacao()
    {
        var regra = CriarComMaximo(1_000);
        var posicoes = Bloco(600, colunas: 20, espaco: 9).Concat(Bloco(600, colunas: 20, espaco: 9, x0: 180)).ToList();
        var mensagens = new List<MensagemSaida>();
        for (int i = 0; i < posicoes.Count; i++)
            mensagens.AddRange(Queda(regra, i + 1, posicoes[i].X, posicoes[i].Y, ms: i * 0.5));

        var alarmes = mensagens.Where(m => m.Tipo == TipoMensagem.Alarme).ToList();
        Assert.Equal(2, alarmes.Count);
        Assert.Equal(2, regra.Grupos.Count);
        Assert.Equal(1_000, regra.Grupos[0].CasasAfetadas);
        Assert.Equal(200, regra.Grupos[1].CasasAfetadas);
        Assert.Equal(2, alarmes[1].IdAlarme);
    }

    [Fact]
    public void Queda_isolada_que_chegou_cedo_entra_quando_o_grupo_cresce_ate_ela()
    {
        // a 1a queda chega sozinha em x = -95 m e o bloco cresce ate ela
        var regra = Criar();
        Queda(regra, 1_000, -95, 0, ms: 0);
        var bloco = Bloco(60, colunas: 10, espaco: 9).OrderByDescending(p => p.X).ThenBy(p => p.Y).ToList();
        for (int i = 0; i < bloco.Count; i++) Queda(regra, i + 1, bloco[i].X, bloco[i].Y, ms: i + 1);

        var alarme = Assert.Single(regra.Grupos);
        Assert.Equal(61, alarme.CasasAfetadas);
        Assert.True(alarme.Contem(1_000));
        Assert.Equal(0, regra.QuedasRecentes);
    }

    [Fact]
    public void C13_sobra_pequena_vira_alarme_de_continuacao_mesmo_com_menos_de_N()
    {
        var regra = CriarComMaximo(1_000);
        var posicoes = Bloco(1_020, colunas: 34, espaco: 9);
        var mensagens = new List<(int Queda, MensagemSaida Mensagem)>();
        for (int i = 0; i < posicoes.Count; i++)
            foreach (var mensagem in Queda(regra, i + 1, posicoes[i].X, posicoes[i].Y, ms: i * 0.5))
                mensagens.Add((i + 1, mensagem));

        var alarme2 = Assert.Single(mensagens, item => item.Mensagem.Tipo == TipoMensagem.Alarme && item.Mensagem.IdAlarme == 2);
        Assert.Equal(1_001, alarme2.Queda);
        Assert.Single(alarme2.Mensagem.Casas);

        Assert.Equal(1_000, regra.Grupos[0].CasasAfetadas);
        Assert.Equal(20, regra.Grupos[1].CasasAfetadas);
    }

    [Fact]
    public void Lote_de_quedas_gera_o_alarme_na_hora_e_uma_atualizacao_so_no_fim()
    {
        var regra = Criar();
        var posicoes = Bloco(94, colunas: 10, espaco: 9);
        var alarmes = new List<MensagemSaida>();
        for (int i = 0; i < 94; i++)
        {
            var (lat, lon) = Geo.ParaGraus(posicoes[i].X, posicoes[i].Y);
            alarmes.AddRange(regra.Queda(i + 1, lat, lon, Inicio.AddMilliseconds(i), Inicio.AddMilliseconds(i + 5)));
        }

        var alarme = Assert.Single(alarmes);
        Assert.Equal(TipoMensagem.Alarme, alarme.Tipo);
        Assert.Equal(50, alarme.Casas.Count);

        var atualizacao = Assert.Single(regra.Atualizacoes(Inicio.AddSeconds(1)));
        Assert.Equal(TipoMensagem.Atualizacao, atualizacao.Tipo);
        Assert.Equal(1, atualizacao.Regra);
        Assert.Equal(94, atualizacao.Casas.Count);
        Assert.Empty(regra.Atualizacoes(Inicio.AddSeconds(2)));
    }

    [Fact]
    public void Evento_de_500_m_com_as_quedas_em_ordem_de_id_vira_um_alarme_so()
    {
        var cadastro = new M5.Gerador.Logica.Cadastro(300_000, semente: 5, ladoGradeMetros: 100);
        var casas = cadastro.CasasNoCirculo(Recorte.LatCentro, Recorte.LonCentro, 500);

        Agrupamento Aplicar(Agrupamento regra)
        {
            for (int i = 0; i < casas.Length; i++)
            {
                DateTime hora = Inicio.AddMilliseconds(i * 0.1);
                regra.Queda(casas[i], cadastro.Lat(casas[i]), cadastro.Lon(casas[i]), hora, hora);
            }
            return regra;
        }

        Assert.True(Aplicar(CriarComMaximo(1_000)).Grupos.Count > 10);

        var alarme = Assert.Single(Aplicar(Criar()).Grupos);
        Assert.Equal(EstadoAlarme.A3Ativo, alarme.Estado);
        Assert.Equal(casas.Length, alarme.CasasAfetadas);
    }
}

public class EncerramentoTestes
{
    private static readonly DateTime Inicio = new(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);
    private const double P = 90;

    private static (Agrupamento Regra, List<(double X, double Y)> Posicoes) AlarmeCom(int quantidade)
    {
        var regra = new Agrupamento(new M5.Cep.ConfiguracaoCep());
        var posicoes = Enumerable.Range(0, quantidade).Select(i => ((i % 10) * 9.0, (i / 10) * 9.0)).ToList();
        for (int i = 0; i < quantidade; i++)
        {
            var (lat, lon) = Geo.ParaGraus(posicoes[i].Item1, posicoes[i].Item2);
            regra.Queda(i + 1, lat, lon, Inicio.AddMilliseconds(i), Inicio.AddMilliseconds(i + 5));
        }
        regra.Atualizacoes(Inicio.AddSeconds(1));
        return (regra, posicoes);
    }

    private static MensagemSaida? Retomar(Agrupamento regra, int idCasa)
    {
        var fim = Encerramento.Retomada(regra, idCasa, P, Inicio.AddSeconds(30));
        return fim ?? regra.Atualizacoes(Inicio.AddSeconds(30)).SingleOrDefault();
    }

    [Fact]
    public void C2_retomadas_atualizam_ate_a_84a_e_a_85a_encerra()
    {
        var (regra, _) = AlarmeCom(94);
        var alarme = Assert.Single(regra.Grupos);

        for (int id = 1; id <= 84; id++)
        {
            var mensagem = Retomar(regra, id);
            Assert.Equal(TipoMensagem.Atualizacao, mensagem!.Tipo);
            Assert.Equal(2, mensagem.Regra);
            Assert.Equal(CodEvento.Retomada, mensagem.CodEvento);
            Assert.Equal(94 - id, mensagem.Casas.Count);
        }

        var fim = Retomar(regra, 85);
        Assert.Equal(TipoMensagem.Fim, fim!.Tipo);
        Assert.Equal(2, fim.Regra);
        Assert.Equal(alarme.IdAlarme, fim.IdAlarme);
        Assert.Equal(EstadoAlarme.A5Encerrado, alarme.Estado);
        Assert.Empty(regra.Grupos);

        Assert.Null(Retomar(regra, 86));
    }

    [Fact]
    public void C3_retomada_repetida_e_ignorada()
    {
        var (regra, _) = AlarmeCom(60);
        Assert.NotNull(Retomar(regra, 7));
        Assert.Null(Retomar(regra, 7));
        Assert.Equal(1, regra.Grupos[0].Retomadas);
    }

    [Fact]
    public void Retomada_de_casa_em_candidato_ou_fora_de_alarme_e_ignorada()
    {
        var (regra, _) = AlarmeCom(5);
        Assert.Equal(EstadoAlarme.A1Candidato, regra.Grupos[0].Estado);
        Assert.Null(Retomar(regra, 3));
        Assert.Null(Retomar(regra, 999));
    }

    [Fact]
    public void C11_casa_que_volta_a_cair_volta_para_a_lista()
    {
        var (regra, posicoes) = AlarmeCom(60);
        var alarme = regra.Grupos[0];
        Retomar(regra, 5);
        Assert.Equal(59, alarme.CasasNaListaAtual);

        var (lat, lon) = Geo.ParaGraus(posicoes[4].X, posicoes[4].Y);
        var mensagens = regra.Queda(5, lat, lon, Inicio.AddSeconds(40), Inicio.AddSeconds(40));
        Assert.Empty(mensagens);
        var atualizacao = Assert.Single(regra.Atualizacoes(Inicio.AddSeconds(40)));
        Assert.Equal(TipoMensagem.Atualizacao, atualizacao.Tipo);
        Assert.Equal(1, atualizacao.Regra);
        Assert.Contains(atualizacao.Casas, casa => casa.Id == 5);
        Assert.Equal(60, alarme.CasasNaListaAtual);
    }

    [Fact]
    public void Casa_que_voltou_nao_conta_mais_como_vizinha()
    {
        var (regra, posicoes) = AlarmeCom(50);
        for (int i = 0; i < 50; i++)
            if (posicoes[i].X <= 45) Retomar(regra, i + 1);
        Assert.Equal(EstadoAlarme.A3Ativo, regra.Grupos[0].Estado);

        // fica a 90 m das casas que voltaram e a 144 m das que seguem sem energia, entao é ruido
        var (lat, lon) = Geo.ParaGraus(-90, 0);
        var mensagens = regra.Queda(1_000, lat, lon, Inicio.AddSeconds(5), Inicio.AddSeconds(5));
        Assert.Empty(mensagens);
        Assert.Equal(1, regra.QuedasRecentes);
    }
}

public class TabelaAlarmesTestes
{
    private static readonly DateTime Inicio = new(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);

    private static PacoteEvento Pacote(int idCasa, int codEvento, double x, double y, double ms)
    {
        var (lat, lon) = Geo.ParaGraus(x, y);
        return new PacoteEvento(idCasa, codEvento, lat, lon, Inicio.AddMilliseconds(ms), 1);
    }

    [Fact]
    public void Encerrar_todos_manda_fim_com_regra_0_so_dos_alarmes_ativos()
    {
        var tabela = new TabelaAlarmes(new M5.Cep.ConfiguracaoCep());
        for (int i = 0; i < 60; i++) tabela.Queda(Pacote(i + 1, CodEvento.Queda, (i % 10) * 9, (i / 10) * 9, i), Inicio);
        for (int i = 0; i < 3; i++) tabela.Queda(Pacote(100 + i, CodEvento.Queda, 1_000 + i * 9, 0, 60 + i), Inicio);
        Assert.Single(tabela.Alarmes());
        Assert.Equal(1, tabela.Candidatos());

        var fins = tabela.EncerrarTodos(Inicio.AddSeconds(1));
        var fim = Assert.Single(fins);
        Assert.Equal(TipoMensagem.Fim, fim.Tipo);
        Assert.Equal(0, fim.Regra);
        Assert.Empty(tabela.Alarmes());
        Assert.Equal(0, tabela.Candidatos());
    }

    [Fact]
    public void Retomada_passa_pela_regra_2()
    {
        var tabela = new TabelaAlarmes(new M5.Cep.ConfiguracaoCep());
        for (int i = 0; i < 60; i++) tabela.Queda(Pacote(i + 1, CodEvento.Queda, (i % 10) * 9, (i / 10) * 9, i), Inicio);

        tabela.Atualizacoes(Inicio);
        Assert.Null(tabela.Retomada(Pacote(1, CodEvento.Retomada, 0, 0, 100), Inicio));
        var atualizacao = Assert.Single(tabela.Atualizacoes(Inicio));
        Assert.Equal(2, atualizacao.Regra);
        Assert.Equal(CodEvento.Retomada, atualizacao.CodEvento);
        Assert.Equal(59, tabela.Alarmes()[0].CasasNaListaAtual);
    }

    [Fact]
    public void Varias_threads_ao_mesmo_tempo_nao_quebram_a_tabela()
    {
        var tabela = new TabelaAlarmes(new M5.Cep.ConfiguracaoCep());
        Exception? erro = null;
        bool terminou = false;

        var leitora = new Thread(() =>
        {
            try { while (!Volatile.Read(ref terminou)) tabela.Alarmes(); }
            catch (Exception e) { erro = e; }
        });
        leitora.Start();
        for (int i = 0; i < 600; i++) tabela.Queda(Pacote(i + 1, CodEvento.Queda, (i % 20) * 9, (i / 20) * 9, i * 0.5), Inicio);
        Volatile.Write(ref terminou, true);
        leitora.Join();

        Assert.Null(erro);
        Assert.Equal(600, Assert.Single(tabela.Alarmes()).CasasAfetadas);
    }
}

public class ThreadsRegrasTestes
{
    private static PacoteEvento Pacote(int idCasa, int codEvento, double x, double y)
    {
        var (lat, lon) = Geo.ParaGraus(x, y);
        return new PacoteEvento(idCasa, codEvento, lat, lon, DateTime.UtcNow, 1);
    }

    private static readonly TimeSpan Espera = TimeSpan.FromMilliseconds(200);
    private static readonly int Lote = new M5.Cep.ConfiguracaoCep().TamanhoLote;

    [Fact]
    public void Quedas_viram_alarme_e_retomadas_viram_fim_na_fila_de_saida()
    {
        var tabela = new TabelaAlarmes(new M5.Cep.ConfiguracaoCep());
        var quedas = new System.Collections.Concurrent.BlockingCollection<PacoteEvento>();
        var retomadas = new System.Collections.Concurrent.BlockingCollection<PacoteEvento>();
        var saida = new System.Collections.Concurrent.BlockingCollection<MensagemSaida>();
        var t2 = new M5.Cep.Threads.T2Regra1(tabela, quedas, saida, Espera, Lote);
        var t3 = new M5.Cep.Threads.T3Regra2(tabela, retomadas, saida, Espera, Lote);
        t2.Iniciar();
        t3.Iniciar();

        for (int i = 0; i < 60; i++) quedas.Add(Pacote(i + 1, CodEvento.Queda, (i % 10) * 9, (i / 10) * 9));
        Assert.True(SpinWait.SpinUntil(() => saida.Any(m => m.Tipo == TipoMensagem.Atualizacao && m.Casas.Count == 60),
            TimeSpan.FromSeconds(5)));
        Assert.Single(saida, m => m.Tipo == TipoMensagem.Alarme);
        Assert.InRange(saida.Count(m => m.Tipo == TipoMensagem.Atualizacao), 1, 10);

        for (int i = 0; i < 54; i++) retomadas.Add(Pacote(i + 1, CodEvento.Retomada, 0, 0));
        Assert.True(SpinWait.SpinUntil(() => saida.Any(m => m.Tipo == TipoMensagem.Fim), TimeSpan.FromSeconds(5)));

        t2.Parar();
        t3.Parar();

        var mensagens = saida.ToList();
        Assert.Equal(TipoMensagem.Alarme, mensagens[0].Tipo);
        Assert.Equal(50, mensagens[0].Casas.Count);
        Assert.InRange(mensagens[0].LatenciaMs!.Value, 0, 1_000);
        Assert.Equal(2, mensagens[^1].Regra);
        Assert.Empty(tabela.Alarmes());
    }

    [Fact]
    public void T2_sem_quedas_expira_os_candidatos_pelo_relogio()
    {
        var config = new M5.Cep.ConfiguracaoCep { JanelaTempo = TimeSpan.FromMilliseconds(300) };
        var tabela = new TabelaAlarmes(config);
        var quedas = new System.Collections.Concurrent.BlockingCollection<PacoteEvento>();
        var saida = new System.Collections.Concurrent.BlockingCollection<MensagemSaida>();
        var t2 = new M5.Cep.Threads.T2Regra1(tabela, quedas, saida, TimeSpan.FromMilliseconds(50), Lote);
        t2.Iniciar();

        for (int i = 0; i < 3; i++) quedas.Add(Pacote(i + 1, CodEvento.Queda, i * 9, 0));
        Assert.True(SpinWait.SpinUntil(() => tabela.Candidatos() == 1, TimeSpan.FromSeconds(5)));
        Assert.True(SpinWait.SpinUntil(() => tabela.Candidatos() == 0, TimeSpan.FromSeconds(5)));
        t2.Parar();
        Assert.Empty(saida);
    }

    [Theory]
    [InlineData(5_000, 1)]
    [InlineData(100, 6)]
    public void T2_em_lote_manda_uma_atualizacao_por_lote(int tamanhoLote, int atualizacoes)
    {
        var tabela = new TabelaAlarmes(new M5.Cep.ConfiguracaoCep());
        var quedas = new System.Collections.Concurrent.BlockingCollection<PacoteEvento>();
        var saida = new System.Collections.Concurrent.BlockingCollection<MensagemSaida>();
        for (int i = 0; i < 600; i++) quedas.Add(Pacote(i + 1, CodEvento.Queda, (i % 20) * 9, (i / 20) * 9));

        var t2 = new M5.Cep.Threads.T2Regra1(tabela, quedas, saida, Espera, tamanhoLote);
        t2.Iniciar();
        Assert.True(SpinWait.SpinUntil(() => saida.Any(m => m.Tipo == TipoMensagem.Atualizacao && m.Casas.Count == 600),
            TimeSpan.FromSeconds(5)));
        t2.Parar();

        var mensagens = saida.ToList();
        Assert.Equal(TipoMensagem.Alarme, mensagens[0].Tipo);
        Assert.Equal(50, mensagens[0].Casas.Count);
        Assert.Equal(atualizacoes, mensagens.Count(m => m.Tipo == TipoMensagem.Atualizacao));
    }
}

public class MaquinaCepRegrasTestes
{
    private sealed class ModuloTresFalso : IDisposable
    {
        private readonly System.Net.Sockets.UdpClient _socket = new(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        private readonly Thread _thread;
        private volatile bool _fim;
        public System.Collections.Concurrent.ConcurrentQueue<(string Tipo, byte[] Bytes)> Recebidas { get; } = new();
        public int Porta => ((System.Net.IPEndPoint)_socket.Client.LocalEndPoint!).Port;

        public ModuloTresFalso()
        {
            _socket.Client.ReceiveTimeout = 100;
            _thread = new Thread(() =>
            {
                var origem = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
                while (!_fim)
                {
                    try
                    {
                        byte[] bytes = _socket.Receive(ref origem);
                        Recebidas.Enqueue((MensagensM3.LerTipo(bytes) ?? "?", bytes));
                    }
                    catch (System.Net.Sockets.SocketException) { }
                }
            }) { IsBackground = true };
            _thread.Start();
        }

        public bool Chegou(string tipo, int regra = -1) => Recebidas.Any(r => r.Tipo == tipo &&
            (regra < 0 || System.Text.Json.JsonDocument.Parse(r.Bytes).RootElement.GetProperty("regra").GetInt32() == regra));

        public void Dispose()
        {
            _fim = true;
            _thread.Join();
            _socket.Dispose();
        }
    }

    private static M5.Cep.MaquinaCep MaquinaComAlarme(ModuloTresFalso m3)
    {
        var config = new M5.Cep.ConfiguracaoCep { PortaRecepcao = 0, EnderecoBroadcast = "127.0.0.1", PortaModuloTres = m3.Porta };
        var maquina = new M5.Cep.MaquinaCep(config, avisar: _ => { });
        maquina.Inicializar();
        maquina.Iniciar();

        var destino = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, maquina.PortaRecepcaoAberta);
        using (var envio = new System.Net.Sockets.UdpClient())
            for (int i = 0; i < 60; i++)
            {
                var (lat, lon) = Geo.ParaGraus((i % 10) * 9, (i / 10) * 9);
                var bytes = new PacoteEvento(i + 1, CodEvento.Queda, lat, lon, DateTime.UtcNow, 1).ParaBytes();
                envio.Send(bytes, bytes.Length, destino);
            }

        Assert.True(SpinWait.SpinUntil(() => m3.Chegou(TipoM3.Alarme), TimeSpan.FromSeconds(5)), "o alarme nao chegou");
        return maquina;
    }

    [Fact]
    public void Inicio_de_sessao_e_alarme_chegam_pela_rede()
    {
        using var m3 = new ModuloTresFalso();
        var maquina = MaquinaComAlarme(m3);

        var primeira = m3.Recebidas.First();
        Assert.Equal(TipoM3.InicioSessao, primeira.Tipo);
        var inicio = MensagensM3.Ler<MensagemInicioSessaoM3>(primeira.Bytes)!;
        Assert.Equal(1, inicio.NumMsg);
        Assert.Equal(maquina.IdSessao, inicio.IdSessao);

        var partesAlarme = m3.Recebidas.Where(r => r.Tipo == TipoM3.Alarme)
            .Select(r => MensagensM3.Ler<MensagemAlarmeM3>(r.Bytes)!).ToList();
        Assert.Equal(50, partesAlarme.SelectMany(parte => parte.Casas).Count());
        maquina.Sair();
    }

    [Fact]
    public void C5_parar_com_alarme_ativo_manda_fim_com_regra_0()
    {
        using var m3 = new ModuloTresFalso();
        var maquina = MaquinaComAlarme(m3);

        maquina.Parar();
        Assert.True(SpinWait.SpinUntil(() => m3.Chegou(TipoM3.Fim, regra: 0), TimeSpan.FromSeconds(3)));
        Assert.Equal(M5.Cep.EstadoCep.E3Pronto, maquina.Estado);
        Assert.Empty(maquina.Alarmes());
        maquina.Sair();
    }

    [Fact]
    public void C6_sair_com_alarme_ativo_manda_fim_com_regra_0()
    {
        using var m3 = new ModuloTresFalso();
        var maquina = MaquinaComAlarme(m3);

        maquina.Sair();
        Assert.True(SpinWait.SpinUntil(() => m3.Chegou(TipoM3.Fim, regra: 0), TimeSpan.FromSeconds(3)));
        Assert.Equal(M5.Cep.EstadoCep.E6Encerrado, maquina.Estado);
    }

    [Fact]
    public void C8_falha_com_alarme_ativo_manda_fim_com_regra_0()
    {
        using var m3 = new ModuloTresFalso();
        var maquina = MaquinaComAlarme(m3);

        maquina.NotificarFalha(new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.NetworkDown));
        Assert.True(SpinWait.SpinUntil(() => maquina.Estado == M5.Cep.EstadoCep.E2Erro, TimeSpan.FromSeconds(5)));
        Assert.True(m3.Chegou(TipoM3.Fim, regra: 0));
        maquina.Sair();
    }

    [Fact]
    public void NumMsg_continua_depois_de_parar_e_iniciar()
    {
        using var m3 = new ModuloTresFalso();
        var config = new M5.Cep.ConfiguracaoCep { PortaRecepcao = 0, EnderecoBroadcast = "127.0.0.1", PortaModuloTres = m3.Porta };
        var maquina = new M5.Cep.MaquinaCep(config, avisar: _ => { });
        maquina.Inicializar();
        maquina.Iniciar();
        maquina.Parar();
        maquina.Iniciar();
        Assert.True(SpinWait.SpinUntil(() => m3.Recebidas.Count(r => r.Tipo == TipoM3.InicioSessao) == 2, TimeSpan.FromSeconds(3)));
        maquina.Sair();

        var inicios = m3.Recebidas.Where(r => r.Tipo == TipoM3.InicioSessao)
            .Select(r => MensagensM3.Ler<MensagemInicioSessaoM3>(r.Bytes)!).ToList();
        Assert.Equal(inicios[0].IdSessao, inicios[1].IdSessao);
        Assert.True(inicios[1].NumMsg > inicios[0].NumMsg);
    }
}

public class LeiturasTelaTestes
{
    private static readonly DateTime Inicio = new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);

    private static PacoteEvento Pacote(int idCasa, int codEvento, double x, double y, double ms)
    {
        var (lat, lon) = Geo.ParaGraus(x, y);
        return new PacoteEvento(idCasa, codEvento, lat, lon, Inicio.AddMilliseconds(ms), 1);
    }

    private static M5.Cep.Logica.TabelaAlarmes TabelaComAlarme()
    {
        var tabela = new M5.Cep.Logica.TabelaAlarmes(new M5.Cep.ConfiguracaoCep());
        for (int i = 0; i < 60; i++)
            tabela.Queda(Pacote(i + 1, CodEvento.Queda, (i % 10) * 9, (i / 10) * 9, i), Inicio.AddMilliseconds(i + 4));
        return tabela;
    }

    [Fact]
    public void Alarme_ativo_traz_centro_raio_desde_e_a_latencia()
    {
        var tabela = TabelaComAlarme();
        var alarme = Assert.Single(tabela.Alarmes());

        var (x, y) = Geo.ParaMetros(alarme.CentroLat, alarme.CentroLon);
        Assert.InRange(x, 40, 42);
        Assert.InRange(y, 21, 24);
        Assert.InRange(alarme.RaioMetros, 45, 50);
        Assert.Equal(Inicio.AddMilliseconds(53), alarme.Desde);
        Assert.Equal(4, tabela.UltimaLatenciaMs!.Value, precision: 3);
    }

    [Fact]
    public void Latencias_guardam_a_maxima_a_media_e_a_quantidade_e_zeram_no_iniciar()
    {
        var tabela = TabelaComAlarme();
        for (int i = 0; i < 60; i++)
            tabela.Queda(Pacote(1_000 + i, CodEvento.Queda, 1_000 + (i % 10) * 9, (i / 10) * 9, 2_000 + i),
                Inicio.AddMilliseconds(2_000 + i + 10));

        var latencias = tabela.Latencias();
        Assert.Equal(2, latencias.Quantidade);
        Assert.Equal(10, latencias.MaximaMs, precision: 3);
        Assert.Equal(7, latencias.MediaMs, precision: 3);

        tabela.ZerarLatencias();
        Assert.Equal(new M5.Cep.Logica.ResumoLatencia(0, 0, 0), tabela.Latencias());
        Assert.Equal(10, tabela.UltimaLatenciaMs!.Value, precision: 3);
    }

    [Fact]
    public void Historico_guarda_os_encerrados_com_o_motivo_o_mais_recente_primeiro()
    {
        var tabela = TabelaComAlarme();
        for (int id = 1; id <= 54; id++) tabela.Retomada(Pacote(id, CodEvento.Retomada, 0, 0, 1_000 + id), Inicio.AddSeconds(5));

        for (int i = 0; i < 60; i++)
            tabela.Queda(Pacote(1_000 + i, CodEvento.Queda, 1_000 + (i % 10) * 9, (i / 10) * 9, 2_000 + i), Inicio.AddSeconds(3));
        tabela.EncerrarTodos(Inicio.AddSeconds(9));

        var historico = tabela.Historico();
        Assert.Equal(2, historico.Count);
        Assert.Equal("parada do 5a", historico[0].Motivo);
        Assert.Equal(2, historico[0].IdAlarme);
        Assert.Equal("retomadas (90%)", historico[1].Motivo);
        Assert.Equal(60, historico[1].Casas);
        Assert.Equal(Inicio.AddSeconds(5), historico[1].Fim);
    }
}
