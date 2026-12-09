using System.Collections.Concurrent;
using M5.Comum;
using M5.Gerador;
using M5.Gerador.Logica;
using M5.Gerador.Threads;
using M5.Testes.Falsos;

namespace M5.Testes;

public class CadastroTestes
{
    private static readonly Cadastro CadastroCompleto = new(300_000, semente: 5, ladoGradeMetros: 100);

    [Fact]
    public void Todas_as_300_mil_casas_ficam_dentro_do_recorte()
    {
        for (int idCasa = 1; idCasa <= CadastroCompleto.Quantidade; idCasa++)
        {
            Assert.InRange(CadastroCompleto.Lat(idCasa), Recorte.LatMin, Recorte.LatMax);
            Assert.InRange(CadastroCompleto.Lon(idCasa), Recorte.LonMin, Recorte.LonMax);
        }
    }

    [Fact]
    public void Mesma_semente_gera_as_mesmas_casas()
    {
        var outro = new Cadastro(1_000, semente: 5, ladoGradeMetros: 100);
        var igual = new Cadastro(1_000, semente: 5, ladoGradeMetros: 100);
        var diferente = new Cadastro(1_000, semente: 6, ladoGradeMetros: 100);

        Assert.Equal(outro.Lat(500), igual.Lat(500));
        Assert.Equal(outro.Lon(500), igual.Lon(500));
        Assert.NotEqual(outro.Lat(500), diferente.Lat(500));
    }

    [Fact]
    public void Circulo_de_100_m_no_centro_tem_cerca_de_400_casas()
    {
        var casas = CadastroCompleto.CasasNoCirculo(Recorte.LatCentro, Recorte.LonCentro, 100);
        Assert.InRange(casas.Length, 300, 500);
    }

    [Fact]
    public void Casas_no_circulo_batem_com_a_conta_casa_por_casa()
    {
        double lat = -18.905, lon = -48.260, raio = 150;
        var esperado = Enumerable.Range(1, CadastroCompleto.Quantidade)
            .Where(id => Geo.Distancia(lat, lon, CadastroCompleto.Lat(id), CadastroCompleto.Lon(id)) <= raio)
            .ToArray();

        Assert.Equal(esperado, CadastroCompleto.CasasNoCirculo(lat, lon, raio));
    }
}

public class ContagemEventosTestes
{
    [Fact]
    public void Eventos_sobrepostos_mandam_uma_queda_e_uma_retomada()
    {
        var contagem = new ContagemEventos(10);
        var enviados = new List<string>();

        contagem.Entrar(3, numPct => enviados.Add("queda"));
        contagem.Entrar(3, numPct => enviados.Add("queda"));
        Assert.Equal(new[] { "queda" }, enviados);

        contagem.Sair(3, numPct => enviados.Add("retomada"));
        Assert.Equal(new[] { "queda" }, enviados);

        contagem.Sair(3, numPct => enviados.Add("retomada"));
        Assert.Equal(new[] { "queda", "retomada" }, enviados);
    }

    [Fact]
    public void Casa_em_evento_nao_manda_telemetria()
    {
        var contagem = new ContagemEventos(10);
        contagem.Entrar(5, _ => { });

        Assert.False(contagem.EnviarSeNormal(5, _ => { }));
        Assert.True(contagem.EnviarSeNormal(6, _ => { }));
    }

    [Fact]
    public void NumPct_sobe_de_1_em_1_em_todos_os_tipos_de_pacote()
    {
        var contagem = new ContagemEventos(10);
        var numeros = new List<int>();

        contagem.EnviarSeNormal(1, numeros.Add);
        contagem.EnviarSeNormal(1, numeros.Add);
        contagem.Entrar(1, numeros.Add);
        contagem.Sair(1, numeros.Add);
        contagem.EnviarSeNormal(1, numeros.Add);

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, numeros);
    }

    [Fact]
    public void Retomada_sem_queda_e_ignorada()
    {
        var contagem = new ContagemEventos(10);
        Assert.False(contagem.Sair(2, _ => { }));
        Assert.Equal(0, contagem.Contagem(2));
    }

    [Fact]
    public void Varias_threads_ao_mesmo_tempo_nao_perdem_numeros()
    {
        // sem a trava duas threads poderiam pegar o mesmo numero
        var contagem = new ContagemEventos(1);
        var numeros = new System.Collections.Concurrent.ConcurrentBag<int>();

        var threads = Enumerable.Range(0, 4)
            .Select(_ => new Thread(() =>
            {
                for (int i = 0; i < 1_000; i++)
                    contagem.EnviarSeNormal(1, numeros.Add);
            }))
            .ToList();
        threads.ForEach(thread => thread.Start());
        threads.ForEach(thread => thread.Join());

        Assert.Equal(Enumerable.Range(1, 4_000), numeros.OrderBy(n => n));
    }
}

public class EscolhaCasasTestes
{
    private static readonly Cadastro CadastroCompleto = new(300_000, semente: 5, ladoGradeMetros: 100);
    private const int Maximo = 1_000;

    private static ResultadoEscolha Escolher(PedidoEvento pedido) =>
        EscolhaCasas.Escolher(CadastroCompleto, pedido, Maximo, new Random(1));

    [Fact]
    public void Todas_pega_exatamente_as_casas_do_circulo()
    {
        var pedido = new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 100);
        var resultado = Escolher(pedido);

        Assert.True(resultado.Aceito);
        Assert.Equal(CadastroCompleto.CasasNoCirculo(pedido.Lat, pedido.Lon, 100), resultado.Casas);
        Assert.Equal(resultado.Casas.Length, resultado.CasasNoRaio);
    }

    [Fact]
    public void Todas_num_raio_de_200_m_e_recusado()
    {
        var resultado = Escolher(new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 200));
        Assert.False(resultado.Aceito);
        Assert.True(resultado.CasasNoRaio > Maximo);
    }

    [Fact]
    public void Sorteadas_pega_k_casas_diferentes_dentro_do_circulo()
    {
        var pedido = new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 100, ModoCasas.Sorteadas, K: 30);
        var resultado = Escolher(pedido);
        var noCirculo = CadastroCompleto.CasasNoCirculo(pedido.Lat, pedido.Lon, 100);

        Assert.True(resultado.Aceito);
        Assert.Equal(30, resultado.Casas.Distinct().Count());
        Assert.All(resultado.Casas, idCasa => Assert.Contains(idCasa, noCirculo));
        Assert.Equal(noCirculo.Length, resultado.CasasNoRaio);
    }

    [Fact]
    public void Vizinhas_pega_as_k_casas_mais_proximas_do_centro()
    {
        var pedido = new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 1_000, ModoCasas.Vizinhas, K: 60);
        var resultado = Escolher(pedido);

        var esperado = CadastroCompleto.CasasNoCirculo(pedido.Lat, pedido.Lon, 1_000)
            .OrderBy(id => Geo.Distancia(pedido.Lat, pedido.Lon, CadastroCompleto.Lat(id), CadastroCompleto.Lon(id)))
            .Take(60)
            .OrderBy(id => id)
            .ToArray();

        Assert.True(resultado.Aceito);
        Assert.Equal(esperado, resultado.Casas);
    }

    [Fact]
    public void K_maior_que_as_casas_do_circulo_e_recusado()
    {
        var resultado = Escolher(new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 20, ModoCasas.Sorteadas, K: 500));
        Assert.False(resultado.Aceito);
    }

    [Fact]
    public void K_acima_de_1000_e_recusado()
    {
        var resultado = Escolher(new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 1_000, ModoCasas.Vizinhas, K: 1_001));
        Assert.False(resultado.Aceito);
    }

    [Fact]
    public void Raio_zero_no_lugar_de_uma_casa_pega_so_essa_casa()
    {
        var resultado = Escolher(new PedidoEvento(CadastroCompleto.Lat(1234), CadastroCompleto.Lon(1234), 0));
        Assert.True(resultado.Aceito);
        Assert.Equal(new[] { 1234 }, resultado.Casas);
    }
}

public class EnviadorUdpTestes
{
    [Fact]
    public void Pacote_enviado_chega_igual_em_localhost()
    {
        using var recepcao = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        recepcao.Client.ReceiveTimeout = 2_000;
        int porta = ((System.Net.IPEndPoint)recepcao.Client.LocalEndPoint!).Port;

        var pacote = new PacoteEvento(42, CodEvento.Queda, -18.92, -48.27, DateTime.UtcNow, 7);
        using (var enviador = new M5.Gerador.Rede.EnviadorUdp(porta))
            enviador.Enviar(pacote);

        var origem = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0);
        Assert.True(PacoteEvento.TentarLer(recepcao.Receive(ref origem), out var lido));
        Assert.Equal(pacote, lido);
    }
}

public class EventoTestes
{
    private static readonly Cadastro CadastroPequeno = new(1_000, semente: 5, ladoGradeMetros: 100);

    private static void EsperarAte(Func<bool> condicao) =>
        Assert.True(SpinWait.SpinUntil(condicao, TimeSpan.FromSeconds(5)), "tempo esgotado");

    private static Evento CriarEvento(int numero, int[] casas, ContagemEventos contagem,
        ConcurrentQueue<PacoteEvento> pacotes, ConcurrentBag<Evento>? terminados = null,
        ConcurrentBag<Exception>? falhas = null, bool falhar = false) =>
        new(numero, new PedidoEvento(0, 0, 0), casas, casas.Length, CadastroPequeno, contagem,
            criarEnviador: () => new EnviadorFalso(pacotes) { Falhar = falhar },
            aoTerminar: evento => terminados?.Add(evento),
            aoFalhar: erro => falhas?.Add(erro));

    private static int[] Ids(ConcurrentQueue<PacoteEvento> pacotes, int codEvento) =>
        pacotes.Where(p => p.CodEvento == codEvento).Select(p => p.IdCasa).OrderBy(id => id).ToArray();

    [Fact]
    public void Criar_manda_as_quedas_e_apagar_manda_as_retomadas()
    {
        var contagem = new ContagemEventos(CadastroPequeno.Quantidade);
        var pacotes = new ConcurrentQueue<PacoteEvento>();
        var terminados = new ConcurrentBag<Evento>();
        var evento = CriarEvento(1, new[] { 1, 2, 3 }, contagem, pacotes, terminados);

        evento.Iniciar();
        EsperarAte(() => evento.Estado == EstadoEvento.V2Ativo);
        Assert.Equal(new[] { 1, 2, 3 }, Ids(pacotes, CodEvento.Queda));

        evento.PedirApagar();
        evento.EsperarTerminar();
        Assert.Equal(new[] { 1, 2, 3 }, Ids(pacotes, CodEvento.Retomada));
        Assert.Equal(EstadoEvento.V4Apagado, evento.Estado);
        Assert.Single(terminados);
    }

    [Fact]
    public void Eventos_sobrepostos_so_mandam_a_retomada_ao_sair_do_ultimo()
    {
        var contagem = new ContagemEventos(CadastroPequeno.Quantidade);
        var pacotes = new ConcurrentQueue<PacoteEvento>();
        var primeiro = CriarEvento(1, new[] { 1, 2 }, contagem, pacotes);
        var segundo = CriarEvento(2, new[] { 2, 3 }, contagem, pacotes);

        primeiro.Iniciar();
        EsperarAte(() => primeiro.Estado == EstadoEvento.V2Ativo);
        segundo.Iniciar();
        EsperarAte(() => segundo.Estado == EstadoEvento.V2Ativo);
        Assert.Equal(new[] { 1, 2, 3 }, Ids(pacotes, CodEvento.Queda));

        primeiro.PedirApagar();
        primeiro.EsperarTerminar();
        Assert.Equal(new[] { 1 }, Ids(pacotes, CodEvento.Retomada));

        segundo.PedirApagar();
        segundo.EsperarTerminar();
        Assert.Equal(new[] { 1, 2, 3 }, Ids(pacotes, CodEvento.Retomada));
    }

    [Fact]
    public void Apagar_pedido_durante_a_criacao_fica_guardado()
    {
        var contagem = new ContagemEventos(CadastroPequeno.Quantidade);
        var pacotes = new ConcurrentQueue<PacoteEvento>();
        var evento = CriarEvento(1, Enumerable.Range(1, 500).ToArray(), contagem, pacotes);

        evento.PedirApagar();
        evento.Iniciar();
        evento.EsperarTerminar();
        Assert.Equal(500, Ids(pacotes, CodEvento.Retomada).Length);
    }

    [Fact]
    public void Cancelar_termina_sem_retomadas()
    {
        var contagem = new ContagemEventos(CadastroPequeno.Quantidade);
        var pacotes = new ConcurrentQueue<PacoteEvento>();
        var evento = CriarEvento(1, new[] { 1, 2, 3 }, contagem, pacotes);

        evento.Iniciar();
        EsperarAte(() => evento.Estado == EstadoEvento.V2Ativo);
        evento.Cancelar();
        evento.EsperarTerminar();
        Assert.Empty(Ids(pacotes, CodEvento.Retomada));
    }

    [Fact]
    public void Falha_de_socket_avisa_a_maquina()
    {
        var contagem = new ContagemEventos(CadastroPequeno.Quantidade);
        var falhas = new ConcurrentBag<Exception>();
        var evento = CriarEvento(1, new[] { 1 }, contagem, new ConcurrentQueue<PacoteEvento>(),
            falhas: falhas, falhar: true);

        evento.Iniciar();
        evento.EsperarTerminar();
        Assert.Single(falhas);
    }
}

public class TelemetriaTestes
{
    private static readonly Cadastro CadastroPequeno = new(1_000, semente: 5, ladoGradeMetros: 100);
    private static readonly TimeSpan PeriodoCurto = TimeSpan.FromMilliseconds(200);

    private static Telemetria CriarTelemetria(ContagemEventos contagem, ConcurrentQueue<PacoteEvento> pacotes) =>
        new(CadastroPequeno, contagem,
            enviadores: CriarEnviadores(2, pacotes),
            periodo: PeriodoCurto,
            aoFalhar: _ => { });

    private static M5.Gerador.Rede.IEnviador[] CriarEnviadores(int quantidade, ConcurrentQueue<PacoteEvento> pacotes)
    {
        var enviadores = new M5.Gerador.Rede.IEnviador[quantidade];
        for (int i = 0; i < quantidade; i++)
            enviadores[i] = new EnviadorFalso(pacotes);
        return enviadores;
    }

    [Fact]
    public void Cada_casa_normal_manda_uma_telemetria_por_periodo_e_casa_em_evento_nao_manda()
    {
        var contagem = new ContagemEventos(CadastroPequeno.Quantidade);
        contagem.Entrar(10, _ => { });
        var pacotes = new ConcurrentQueue<PacoteEvento>();
        var telemetria = CriarTelemetria(contagem, pacotes);

        telemetria.Iniciar();
        Assert.True(SpinWait.SpinUntil(() => contagem.NumPct(1_000) >= 2, TimeSpan.FromSeconds(5)));
        telemetria.Encerrar();

        var telemetrias = pacotes.Where(p => p.CodEvento == CodEvento.Telemetria).ToList();
        Assert.DoesNotContain(telemetrias, p => p.IdCasa == 10);
        Assert.Equal(999, telemetrias.Select(p => p.IdCasa).Distinct().Count());
        Assert.Equal(999, telemetria.EnviadosUltimoCiclo);
    }

    [Fact]
    public void NumPct_de_cada_casa_chega_em_ordem()
    {
        var contagem = new ContagemEventos(CadastroPequeno.Quantidade);
        var pacotes = new ConcurrentQueue<PacoteEvento>();
        var telemetria = CriarTelemetria(contagem, pacotes);

        telemetria.Iniciar();
        Assert.True(SpinWait.SpinUntil(() => contagem.NumPct(1_000) >= 3, TimeSpan.FromSeconds(5)));
        telemetria.Encerrar();

        foreach (var grupo in pacotes.GroupBy(p => p.IdCasa))
        {
            var numeros = grupo.Select(p => p.NumPct).ToArray();
            Assert.Equal(Enumerable.Range(1, numeros.Length), numeros);
        }
    }

    [Fact]
    public void Desligar_para_os_envios_e_ligar_volta()
    {
        var contagem = new ContagemEventos(CadastroPequeno.Quantidade);
        var pacotes = new ConcurrentQueue<PacoteEvento>();
        var telemetria = CriarTelemetria(contagem, pacotes);

        telemetria.Iniciar();
        Assert.True(SpinWait.SpinUntil(() => pacotes.Count > 100, TimeSpan.FromSeconds(5)));

        telemetria.Desligar();
        Thread.Sleep(50);
        int depoisDeDesligar = pacotes.Count;
        Thread.Sleep(300);
        Assert.Equal(depoisDeDesligar, pacotes.Count);

        telemetria.Ligar();
        Assert.True(SpinWait.SpinUntil(() => pacotes.Count > depoisDeDesligar, TimeSpan.FromSeconds(5)));
        telemetria.Encerrar();
    }
}

public class GeradorAleatorioTestes
{
    private static readonly Cadastro CadastroPequeno = new(1_000, semente: 5, ladoGradeMetros: 100);

    private static (GeradorAleatorio Gerador, ConcurrentQueue<PedidoEvento> Pedidos) Criar(PedidoAleatorio pedido)
    {
        var pedidos = new ConcurrentQueue<PedidoEvento>();
        var gerador = new GeradorAleatorio(pedido, CadastroPequeno,
            criarEvento: p => { pedidos.Enqueue(p); return new ResultadoCriacao(true, ""); },
            avisar: _ => { }, sorteio: new Random(1));
        return (gerador, pedidos);
    }

    [Fact]
    public void Cria_20_eventos_com_o_circulo_inteiro_dentro_do_recorte()
    {
        var (gerador, pedidos) = Criar(new PedidoAleatorio(20, 100, ModoCasas.Todas, 0, TimeSpan.Zero, 0));
        gerador.Iniciar();
        gerador.EsperarTerminar();

        Assert.Equal(20, pedidos.Count);
        double xMin = Geo.ParaMetros(Recorte.LatCentro, Recorte.LonMin).X;
        double xMax = Geo.ParaMetros(Recorte.LatCentro, Recorte.LonMax).X;
        double yMin = Geo.ParaMetros(Recorte.LatMin, Recorte.LonCentro).Y;
        double yMax = Geo.ParaMetros(Recorte.LatMax, Recorte.LonCentro).Y;
        Assert.All(pedidos, p =>
        {
            var (x, y) = Geo.ParaMetros(p.Lat, p.Lon);
            Assert.InRange(x, xMin + 100 - 0.001, xMax - 100 + 0.001);
            Assert.InRange(y, yMin + 100 - 0.001, yMax - 100 + 0.001);
        });
    }

    [Fact]
    public void Com_area_o_circulo_de_cada_evento_fica_inteiro_dentro_da_area()
    {
        var area = new AreaCirculo(Recorte.LatCentro, Recorte.LonCentro, 500);
        var (gerador, pedidos) = Criar(new PedidoAleatorio(50, 100, ModoCasas.Todas, 0, TimeSpan.Zero, 0, area));
        gerador.Iniciar();
        gerador.EsperarTerminar();

        Assert.Equal(50, pedidos.Count);
        Assert.All(pedidos, p =>
            Assert.True(Geo.Distancia(p.Lat, p.Lon, area.Lat, area.Lon) + p.RaioMetros <= area.RaioMetros + 0.001));
    }

    [Fact]
    public void Com_area_menor_que_o_raio_do_evento_nao_cria_nenhum()
    {
        var area = new AreaCirculo(Recorte.LatCentro, Recorte.LonCentro, 100);
        var (gerador, pedidos) = Criar(new PedidoAleatorio(5, 100, ModoCasas.Todas, 0, TimeSpan.Zero, 0, area));
        gerador.Iniciar();
        gerador.EsperarTerminar();

        Assert.Empty(pedidos);
    }

    [Fact]
    public void Quedas_isoladas_sao_eventos_de_raio_zero_no_lugar_de_uma_casa()
    {
        var (gerador, pedidos) = Criar(new PedidoAleatorio(0, 100, ModoCasas.Todas, 0, TimeSpan.Zero, 10));
        gerador.Iniciar();
        gerador.EsperarTerminar();

        Assert.Equal(10, pedidos.Count);
        Assert.All(pedidos, p =>
        {
            Assert.Equal(0, p.RaioMetros);
            Assert.Single(CadastroPequeno.CasasNoCirculo(p.Lat, p.Lon, 0));
        });
    }

    [Fact]
    public void Respeita_o_intervalo_entre_criacoes()
    {
        var (gerador, pedidos) = Criar(new PedidoAleatorio(3, 100, ModoCasas.Todas, 0, TimeSpan.FromMilliseconds(100), 0));
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        gerador.Iniciar();
        Assert.True(SpinWait.SpinUntil(() => !gerador.EstaGerando, TimeSpan.FromSeconds(5)));

        Assert.Equal(3, pedidos.Count);
        Assert.True(relogio.ElapsedMilliseconds >= 190);
    }

    [Fact]
    public void Parar_interrompe_a_geracao()
    {
        var (gerador, pedidos) = Criar(new PedidoAleatorio(20, 100, ModoCasas.Todas, 0, TimeSpan.FromSeconds(1), 0));
        gerador.Iniciar();
        Assert.True(SpinWait.SpinUntil(() => pedidos.Count == 1, TimeSpan.FromSeconds(5)));
        gerador.Parar();
        Assert.Single(pedidos);
    }
}

public class MaquinaGeradorTestes
{
    private static readonly ConfiguracaoGerador ConfigPequena = new()
    {
        QuantidadeCasas = 2_000,
        ThreadsTelemetria = 2,
        PeriodoTelemetria = TimeSpan.FromMilliseconds(200),
    };

    private sealed class Montagem
    {
        public ConcurrentQueue<PacoteEvento> Pacotes { get; } = new();
        public ConcurrentBag<EnviadorFalso> Enviadores { get; } = new();
        public bool FalharAoAbrir { get; set; }
        public MaquinaGerador Maquina { get; }

        public Montagem()
        {
            Maquina = new MaquinaGerador(ConfigPequena, CriarEnviador, avisar: _ => { });
        }

        private M5.Gerador.Rede.IEnviador CriarEnviador()
        {
            if (FalharAoAbrir)
                throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.AddressAlreadyInUse);
            var enviador = new EnviadorFalso(Pacotes);
            Enviadores.Add(enviador);
            return enviador;
        }

        public int[] Ids(int codEvento) =>
            Pacotes.Where(p => p.CodEvento == codEvento).Select(p => p.IdCasa).OrderBy(id => id).ToArray();
    }

    private static void EsperarAte(Func<bool> condicao) =>
        Assert.True(SpinWait.SpinUntil(condicao, TimeSpan.FromSeconds(5)), "tempo esgotado");

    [Fact]
    public void Inicializar_vai_para_operando_e_a_telemetria_comeca_sozinha()
    {
        var montagem = new Montagem();
        montagem.Maquina.Inicializar();

        Assert.Equal(EstadoGerador.G3Operando, montagem.Maquina.Estado);
        Assert.True(montagem.Maquina.TelemetriaLigada);
        EsperarAte(() => montagem.Ids(CodEvento.Telemetria).Length > 0);
        montagem.Maquina.Sair();
    }

    [Fact]
    public void Recusa_o_51o_evento()
    {
        var montagem = new Montagem();
        montagem.Maquina.Inicializar();

        var cadastro = new Cadastro(ConfigPequena.QuantidadeCasas, ConfigPequena.SementeCadastro, ConfigPequena.LadoGradeMetros);
        for (int idCasa = 1; idCasa <= 50; idCasa++)
            Assert.True(montagem.Maquina.CriarEvento(new PedidoEvento(cadastro.Lat(idCasa), cadastro.Lon(idCasa), 0)).Aceito);

        var resultado = montagem.Maquina.CriarEvento(new PedidoEvento(cadastro.Lat(51), cadastro.Lon(51), 0));
        Assert.False(resultado.Aceito);
        Assert.Equal(50, montagem.Maquina.EventosAtivos().Count);
        montagem.Maquina.Sair();
    }

    [Fact]
    public void Apagar_evento_tira_da_lista()
    {
        var montagem = new Montagem();
        montagem.Maquina.Inicializar();

        var resultado = montagem.Maquina.CriarEvento(new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 300));
        Assert.True(resultado.Aceito);
        Assert.True(montagem.Maquina.ApagarEvento(resultado.NumeroEvento));
        EsperarAte(() => montagem.Maquina.EventosAtivos().Count == 0);
        Assert.Equal(montagem.Ids(CodEvento.Queda), montagem.Ids(CodEvento.Retomada));
        montagem.Maquina.Sair();
    }

    [Fact]
    public void Sair_apaga_todos_os_eventos_e_fecha_os_sockets()
    {
        var montagem = new Montagem();
        montagem.Maquina.Inicializar();
        montagem.Maquina.CriarEvento(new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 300));
        montagem.Maquina.CriarEvento(new PedidoEvento(-18.905, -48.260, 300));
        EsperarAte(() => montagem.Maquina.EventosAtivos().All(e => e.Estado == EstadoEvento.V2Ativo));

        montagem.Maquina.Sair();

        Assert.Equal(EstadoGerador.G5Encerrado, montagem.Maquina.Estado);
        Assert.NotEmpty(montagem.Ids(CodEvento.Queda));
        Assert.Equal(montagem.Ids(CodEvento.Queda), montagem.Ids(CodEvento.Retomada));
        Assert.All(montagem.Enviadores, enviador => Assert.True(enviador.VezesFechado >= 1));
    }

    [Fact]
    public void Falha_ao_abrir_o_socket_vai_para_erro_e_tentar_novamente_recupera()
    {
        var montagem = new Montagem { FalharAoAbrir = true };
        montagem.Maquina.Inicializar();
        Assert.Equal(EstadoGerador.G2Erro, montagem.Maquina.Estado);

        montagem.FalharAoAbrir = false;
        montagem.Maquina.TentarNovamente();
        Assert.Equal(EstadoGerador.G3Operando, montagem.Maquina.Estado);
        montagem.Maquina.Sair();
    }

    [Fact]
    public void Falha_durante_a_operacao_vai_para_erro_sem_retomadas()
    {
        var montagem = new Montagem();
        montagem.Maquina.Inicializar();
        montagem.Maquina.CriarEvento(new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 300));
        EsperarAte(() => montagem.Maquina.EventosAtivos().All(e => e.Estado == EstadoEvento.V2Ativo));

        foreach (var enviador in montagem.Enviadores) enviador.Falhar = true;
        EsperarAte(() => montagem.Maquina.Estado == EstadoGerador.G2Erro);

        Assert.Empty(montagem.Ids(CodEvento.Retomada));
        Assert.Empty(montagem.Maquina.EventosAtivos());

        montagem.Maquina.TentarNovamente();
        Assert.Equal(EstadoGerador.G3Operando, montagem.Maquina.Estado);
        montagem.Maquina.Sair();
    }
}

public class LeiturasTelaGeradorTestes
{
    private static readonly ConcurrentQueue<PacoteEvento> Descartados = new();

    private static MaquinaGerador Criar()
    {
        var maquina = new MaquinaGerador(new ConfiguracaoGerador(), () => new EnviadorFalso(Descartados), avisar: _ => { });
        maquina.Inicializar();
        return maquina;
    }

    [Fact]
    public void Avalia_o_pedido_com_as_mesmas_recusas_do_criar()
    {
        var maquina = Criar();
        double lat = Recorte.LatCentro, lon = Recorte.LonCentro;

        var todas100 = maquina.AvaliarPedido(new PedidoEvento(lat, lon, 100));
        Assert.True(todas100.Aceito);
        Assert.InRange(todas100.CasasNoRaio, 300, 500);
        Assert.Equal(todas100.CasasNoRaio, maquina.CasasNoCirculo(lat, lon, 100));

        Assert.False(maquina.AvaliarPedido(new PedidoEvento(lat, lon, 800)).Aceito);
        Assert.True(maquina.AvaliarPedido(new PedidoEvento(lat, lon, 1_000, ModoCasas.Vizinhas, 60)).Aceito);
        Assert.False(maquina.AvaliarPedido(new PedidoEvento(lat, lon, 100, ModoCasas.Sorteadas, 900)).Aceito);
        var vazio = maquina.AvaliarPedido(new PedidoEvento(lat + 0.00001, lon, 0));
        Assert.False(vazio.Aceito);
        Assert.Equal("nenhuma casa no círculo", vazio.Motivo);
        maquina.Sair();
    }

    [Fact]
    public void Casas_em_evento_sobe_ao_criar_e_volta_a_zero_ao_apagar()
    {
        var maquina = Criar();
        var resultado = maquina.CriarEvento(new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, 100));
        int casas = maquina.EventosAtivos()[0].Casas.Length;
        Assert.True(SpinWait.SpinUntil(() => maquina.CasasEmEvento == casas, TimeSpan.FromSeconds(5)));

        maquina.ApagarEvento(resultado.NumeroEvento);
        Assert.True(SpinWait.SpinUntil(() => maquina.CasasEmEvento == 0, TimeSpan.FromSeconds(5)));
        maquina.Sair();
    }

    [Fact]
    public void Casa_em_dois_eventos_conta_uma_vez()
    {
        var contagem = new ContagemEventos(10);
        contagem.Entrar(3, _ => { });
        contagem.Entrar(3, _ => { });
        Assert.Equal(1, contagem.CasasEmEvento);
        contagem.Sair(3, _ => { });
        Assert.Equal(1, contagem.CasasEmEvento);
        contagem.Sair(3, _ => { });
        Assert.Equal(0, contagem.CasasEmEvento);
    }
}

public class DescarteTestes
{
    private static PacoteEvento Pacote(int idCasa, int codEvento, int numPct) =>
        new(idCasa, codEvento, Recorte.LatCentro, Recorte.LonCentro, DateTime.UtcNow, numPct);

    [Fact]
    public void Descarta_1_a_cada_n_pacotes()
    {
        var falso = new EnviadorFalso();
        var enviador = new M5.Gerador.Rede.EnviadorComDescarte(falso, new M5.Gerador.Rede.RegraDescarte(cadaPacotes: 10, cadaRetomadas: 0));

        for (int i = 1; i <= 100; i++)
            enviador.Enviar(Pacote(i, CodEvento.Telemetria, 1));

        Assert.Equal(90, falso.Pacotes.Count);
        Assert.DoesNotContain(falso.Pacotes, pacote => pacote.IdCasa % 10 == 0);
    }

    [Fact]
    public void Descarte_de_retomadas_so_conta_as_retomadas()
    {
        var falso = new EnviadorFalso();
        var regra = new M5.Gerador.Rede.RegraDescarte(cadaPacotes: 0, cadaRetomadas: 10);
        var enviador = new M5.Gerador.Rede.EnviadorComDescarte(falso, regra);

        for (int i = 1; i <= 94; i++)
        {
            enviador.Enviar(Pacote(1_000 + i, CodEvento.Telemetria, 1));
            enviador.Enviar(Pacote(i, CodEvento.Retomada, 2));
        }

        Assert.Equal(94, falso.Pacotes.Count(pacote => pacote.CodEvento == CodEvento.Telemetria));
        Assert.Equal(85, falso.Pacotes.Count(pacote => pacote.CodEvento == CodEvento.Retomada));
        Assert.Equal(9, regra.Descartados);
    }

    [Fact]
    public void A_contagem_e_uma_so_para_todos_os_enviadores()
    {
        var falso = new EnviadorFalso();
        var regra = new M5.Gerador.Rede.RegraDescarte(cadaPacotes: 1_000, cadaRetomadas: 0);
        var enviadores = Enumerable.Range(0, 4)
            .Select(_ => new M5.Gerador.Rede.EnviadorComDescarte(new EnviadorFalso(falso.Pacotes), regra)).ToArray();

        Parallel.For(0, 4, i =>
        {
            for (int j = 0; j < 2_500; j++)
                enviadores[i].Enviar(Pacote(i * 2_500 + j + 1, CodEvento.Telemetria, 1));
        });

        Assert.Equal(10, regra.Descartados);
        Assert.Equal(9_990, falso.Pacotes.Count);
    }

    [Fact]
    public void Na_maquina_o_numPct_avanca_e_o_descartado_vira_um_pulo()
    {
        var config = new ConfiguracaoGerador
        {
            QuantidadeCasas = 100,
            ThreadsTelemetria = 1,
            PeriodoTelemetria = TimeSpan.FromMilliseconds(100),
            DescartarCadaPacotes = 7,
        };
        var pacotes = new ConcurrentQueue<PacoteEvento>();
        var maquina = new MaquinaGerador(config, () => new EnviadorFalso(pacotes), avisar: _ => { });
        maquina.Inicializar();
        Assert.True(SpinWait.SpinUntil(() => maquina.Descarte.Descartados >= 30, TimeSpan.FromSeconds(5)), "tempo esgotado");
        maquina.Sair();

        int buracos = pacotes.Where(pacote => pacote.CodEvento == CodEvento.Telemetria)
            .GroupBy(pacote => pacote.IdCasa)
            .Sum(casa =>
            {
                var numeros = casa.Select(pacote => pacote.NumPct).OrderBy(numero => numero).ToList();
                return numeros.Zip(numeros.Skip(1), (anterior, proximo) => proximo - anterior - 1).Sum();
            });
        Assert.True(buracos > 0);
        Assert.True(buracos <= maquina.Descarte.Descartados);
    }
}
