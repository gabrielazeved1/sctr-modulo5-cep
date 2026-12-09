using M5.Cep;
using M5.Cep.Logica;
using M5.Cep.Threads;
using M5.Comum;

namespace M5.Testes;

public class ControleNumPctTestes
{
    private static readonly TimeSpan Janela = TimeSpan.FromSeconds(10);
    private static TimeSpan Segundos(double s) => TimeSpan.FromSeconds(s);

    private static ControleNumPct Criar() => new(quantidadeCasas: 10, janelaOuvidas: Janela, janelaPerdidos: Janela);

    [Fact]
    public void Primeira_vez_so_guarda_sem_contar_perda()
    {
        var controle = Criar();
        Assert.Equal(ResultadoNumPct.PrimeiraVez, controle.Registrar(1, CodEvento.Telemetria, 500, Segundos(0)));
        Assert.Equal(0, controle.PerdidosTotal);
    }

    [Fact]
    public void Numeros_em_sequencia_nao_tem_perda()
    {
        var controle = Criar();
        controle.Registrar(1, CodEvento.Telemetria, 1, Segundos(0));
        Assert.Equal(ResultadoNumPct.EmSequencia, controle.Registrar(1, CodEvento.Telemetria, 2, Segundos(10)));
        Assert.Equal(ResultadoNumPct.EmSequencia, controle.Registrar(1, CodEvento.Queda, 3, Segundos(15)));
        Assert.Equal(0, controle.PerdidosTotal);
    }

    [Fact]
    public void Pulo_soma_a_diferenca_nos_perdidos()
    {
        var controle = Criar();
        controle.Registrar(1, CodEvento.Telemetria, 1, Segundos(0));
        Assert.Equal(ResultadoNumPct.Pulou, controle.Registrar(1, CodEvento.Telemetria, 5, Segundos(10)));
        Assert.Equal(3, controle.PerdidosTotal);
    }

    [Fact]
    public void Numero_menor_e_reinicio_do_5b_sem_perda()
    {
        var controle = Criar();
        controle.Registrar(1, CodEvento.Telemetria, 10, Segundos(0));
        Assert.Equal(ResultadoNumPct.Reinicio, controle.Registrar(1, CodEvento.Telemetria, 1, Segundos(10)));
        Assert.Equal(0, controle.PerdidosTotal);
        Assert.Equal(ResultadoNumPct.EmSequencia, controle.Registrar(1, CodEvento.Telemetria, 2, Segundos(20)));
    }

    [Fact]
    public void Numero_igual_e_repetido_sem_perda()
    {
        var controle = Criar();
        controle.Registrar(1, CodEvento.Queda, 3, Segundos(0));
        Assert.Equal(ResultadoNumPct.Repetido, controle.Registrar(1, CodEvento.Queda, 3, Segundos(1)));
        Assert.Equal(0, controle.PerdidosTotal);
    }

    [Fact]
    public void Casas_ouvidas_sao_as_com_pacote_nos_ultimos_10_s()
    {
        var controle = Criar();
        controle.Registrar(1, CodEvento.Telemetria, 1, Segundos(0));
        controle.Registrar(2, CodEvento.Telemetria, 1, Segundos(5));
        controle.Registrar(3, CodEvento.Telemetria, 1, Segundos(9));

        Assert.Equal(3, controle.CasasOuvidas(Segundos(9)));
        Assert.Equal(2, controle.CasasOuvidas(Segundos(12)));
    }

    [Fact]
    public void Casa_sem_energia_e_contada_a_parte_e_volta_com_a_retomada()
    {
        var controle = Criar();
        controle.Registrar(1, CodEvento.Telemetria, 1, Segundos(0));
        controle.Registrar(2, CodEvento.Telemetria, 1, Segundos(0));

        controle.Registrar(2, CodEvento.Queda, 2, Segundos(1));
        Assert.Equal(1, controle.CasasSemEnergia);
        Assert.Equal(1, controle.CasasOuvidas(Segundos(2)));

        Assert.Equal(1, controle.CasasSemEnergia);

        controle.Registrar(2, CodEvento.Retomada, 3, Segundos(30));
        Assert.Equal(0, controle.CasasSemEnergia);
        Assert.Equal(1, controle.CasasOuvidas(Segundos(31)));
    }

    [Fact]
    public void Perdidos_na_janela_esquecem_as_perdas_antigas()
    {
        var controle = Criar();
        controle.Registrar(1, CodEvento.Telemetria, 1, Segundos(0));
        controle.Registrar(2, CodEvento.Telemetria, 1, Segundos(0));
        controle.Registrar(1, CodEvento.Telemetria, 4, Segundos(1));
        controle.Registrar(2, CodEvento.Telemetria, 3, Segundos(8));

        Assert.Equal(3, controle.PerdidosNaJanela(Segundos(9)));
        Assert.Equal(1, controle.PerdidosNaJanela(Segundos(12)));
        Assert.Equal(3, controle.PerdidosTotal);
    }

    [Fact]
    public void Casa_com_intervalo_um_pouco_maior_que_10_s_continua_ouvida_com_janela_de_11_s()
    {
        // a casa manda a cada 10,002 s, com janela de 10 s ela sumiria por 2 ms
        var padrao = new ConfiguracaoCep();
        var controle = new ControleNumPct(10, padrao.JanelaConferencia, padrao.JanelaPerdidos);
        controle.Registrar(1, CodEvento.Telemetria, 1, Segundos(0));

        Assert.Equal(1, controle.CasasOuvidas(Segundos(10.001)));
        Assert.Equal(0, controle.CasasOuvidas(Segundos(11.5)));
    }

    [Fact]
    public void Zerar_faz_toda_casa_voltar_a_ser_primeira_vez()
    {
        var controle = Criar();
        controle.Registrar(1, CodEvento.Telemetria, 1, Segundos(0));
        controle.Registrar(1, CodEvento.Queda, 5, Segundos(1));

        controle.Zerar();
        Assert.Equal(0, controle.PerdidosTotal);
        Assert.Equal(0, controle.CasasSemEnergia);
        Assert.Equal(0, controle.CasasOuvidas(Segundos(2)));

        Assert.Equal(ResultadoNumPct.PrimeiraVez, controle.Registrar(1, CodEvento.Telemetria, 40, Segundos(60)));
        Assert.Equal(0, controle.PerdidosTotal);
    }
}

public class T1RecepcaoTestes
{
    private static readonly ConfiguracaoCep ConfigPequena = new() { CasasEsperadas = 10 };
    private static TimeSpan Segundos(double s) => TimeSpan.FromSeconds(s);

    private sealed class Montagem
    {
        public System.Collections.Concurrent.BlockingCollection<PacoteEvento> Quedas { get; } = new();
        public System.Collections.Concurrent.BlockingCollection<PacoteEvento> Retomadas { get; } = new();
        public List<Exception> Falhas { get; } = new();
        public T1Recepcao T1 { get; }

        public Montagem() =>
            T1 = new T1Recepcao(ConfigPequena, new ControleNumPct(ConfigPequena.CasasEsperadas, ConfigPequena.JanelaConferencia, ConfigPequena.JanelaPerdidos),
                Quedas, Retomadas, log: null, logCompleto: false, aoFalhar: Falhas.Add);
    }

    private static byte[] Pacote(int idCasa, int codEvento, int numPct) =>
        new PacoteEvento(idCasa, codEvento, -18.92, -48.27, DateTime.UtcNow, numPct).ParaBytes();

    [Fact]
    public void Invalido_e_contado_e_nao_vai_para_as_filas()
    {
        var montagem = new Montagem();
        montagem.T1.TratarDatagrama("{}"u8, Segundos(0));
        montagem.T1.TratarDatagrama("isso nao é json"u8, Segundos(0));
        montagem.T1.TratarDatagrama(Pacote(11, CodEvento.Queda, 1), Segundos(0));

        var retrato = montagem.T1.PublicarRetrato(Segundos(1));
        Assert.Equal(3, retrato.InvalidosNoSegundo);
        Assert.Equal(3, retrato.InvalidosTotal);
        Assert.Empty(montagem.Quedas);
        Assert.Empty(montagem.Retomadas);
    }

    [Fact]
    public void Queda_e_retomada_vao_para_a_fila_certa_e_telemetria_so_e_contada()
    {
        var montagem = new Montagem();
        montagem.T1.TratarDatagrama(Pacote(1, CodEvento.Telemetria, 1), Segundos(0));
        montagem.T1.TratarDatagrama(Pacote(2, CodEvento.Queda, 1), Segundos(0));
        montagem.T1.TratarDatagrama(Pacote(3, CodEvento.Retomada, 1), Segundos(0));

        Assert.Equal(2, Assert.Single(montagem.Quedas).IdCasa);
        Assert.Equal(3, Assert.Single(montagem.Retomadas).IdCasa);

        var retrato = montagem.T1.PublicarRetrato(Segundos(1));
        Assert.Equal(1, retrato.TelemetriaNoSegundo);
        Assert.Equal(1, retrato.QuedasNoSegundo);
        Assert.Equal(1, retrato.RetomadasNoSegundo);
        Assert.Equal(3, retrato.RecebidosNoSegundo);
        Assert.Equal(1, retrato.FilaQuedas);
    }

    [Fact]
    public void Pulo_de_numPct_aparece_nos_perdidos_do_retrato()
    {
        var montagem = new Montagem();
        montagem.T1.TratarDatagrama(Pacote(1, CodEvento.Telemetria, 1), Segundos(0));
        montagem.T1.TratarDatagrama(Pacote(1, CodEvento.Telemetria, 4), Segundos(10));

        var retrato = montagem.T1.PublicarRetrato(Segundos(11));
        Assert.Equal(2, retrato.PerdidosTotal);
        Assert.Equal(2, retrato.PerdidosNaJanela);
    }

    [Fact]
    public void Retrato_zera_os_contadores_do_segundo_mas_nao_os_totais()
    {
        var montagem = new Montagem();
        montagem.T1.TratarDatagrama("{}"u8, Segundos(0));
        montagem.T1.PublicarRetrato(Segundos(1));

        var segundo = montagem.T1.PublicarRetrato(Segundos(2));
        Assert.Equal(0, segundo.InvalidosNoSegundo);
        Assert.Equal(1, segundo.InvalidosTotal);
    }

    [Fact]
    public void Recebe_pacotes_de_verdade_por_localhost()
    {
        var montagem = new Montagem();

        var socket = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        socket.Client.ReceiveTimeout = 200;
        int porta = ((System.Net.IPEndPoint)socket.Client.LocalEndPoint!).Port;
        montagem.T1.Iniciar(socket);

        using (var envio = new System.Net.Sockets.UdpClient())
        {
            var destino = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, porta);
            foreach (var bytes in new[] { Pacote(1, CodEvento.Telemetria, 1), Pacote(2, CodEvento.Queda, 1), "{}"u8.ToArray() })
                envio.Send(bytes, bytes.Length, destino);
        }

        Assert.True(SpinWait.SpinUntil(() => montagem.T1.Retrato?.RecebidosNoSegundo == 3, TimeSpan.FromSeconds(5)));
        montagem.T1.Parar();
        socket.Dispose();

        Assert.Single(montagem.Quedas);
        Assert.Empty(montagem.Falhas);
    }
}

public class MaquinaCepTestes
{
    // manda para 127.0.0.1 para os testes nao sairem na rede
    private static readonly ConfiguracaoCep ConfigPortaLivre = new() { PortaRecepcao = 0, CasasEsperadas = 10, EnderecoBroadcast = "127.0.0.1" };

    private static MaquinaCep Criar(ConfiguracaoCep? config = null, Func<System.Net.Sockets.UdpClient>? abrirSocketEnvio = null) =>
        new(config ?? ConfigPortaLivre, avisar: _ => { }, abrirSocketEnvio: abrirSocketEnvio);

    private static void EsperarAte(Func<bool> condicao) =>
        Assert.True(SpinWait.SpinUntil(condicao, TimeSpan.FromSeconds(5)), "tempo esgotado");

    [Fact]
    public void Inicializar_vai_para_pronto_com_um_id_de_sessao()
    {
        var maquina = Criar();
        maquina.Inicializar();

        Assert.Equal(EstadoCep.E3Pronto, maquina.Estado);
        Assert.True(Guid.TryParse(maquina.IdSessao, out _));
        maquina.Sair();
        Assert.Equal(EstadoCep.E6Encerrado, maquina.Estado);
    }

    [Fact]
    public void Porta_ocupada_vai_para_erro_e_tentar_novamente_recupera()
    {
        var ocupante = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        int porta = ((System.Net.IPEndPoint)ocupante.Client.LocalEndPoint!).Port;
        var maquina = Criar(new ConfiguracaoCep { PortaRecepcao = porta });

        maquina.Inicializar();
        Assert.Equal(EstadoCep.E2Erro, maquina.Estado);
        Assert.NotEmpty(maquina.CausaErro);
        string sessao = maquina.IdSessao;

        ocupante.Dispose();
        maquina.TentarNovamente();
        Assert.Equal(EstadoCep.E3Pronto, maquina.Estado);
        Assert.Equal(sessao, maquina.IdSessao);
        maquina.Sair();
    }

    [Fact]
    public void Falha_no_socket_de_envio_vai_para_erro()
    {
        var maquina = Criar(abrirSocketEnvio: () =>
            throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.AccessDenied));
        maquina.Inicializar();
        Assert.Equal(EstadoCep.E2Erro, maquina.Estado);
        maquina.Sair();
        Assert.Equal(EstadoCep.E6Encerrado, maquina.Estado);
    }

    [Fact]
    public void Parar_mostra_o_resumo_da_operacao()
    {
        var avisos = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var maquina = new MaquinaCep(ConfigPortaLivre, avisar: avisos.Enqueue);
        maquina.Inicializar();
        maquina.Iniciar();
        EsperarAte(() => maquina.Retrato is not null);
        maquina.Parar();

        string resumo = Assert.Single(avisos, aviso => aviso.StartsWith("5a: resumo da operação"));
        Assert.Contains("recebidos", resumo);
        Assert.Contains("latência máxima", resumo);
        Assert.Contains("processador", resumo);
        maquina.Sair();
    }

    [Fact]
    public void Iniciar_parar_e_sair()
    {
        var maquina = Criar();
        maquina.Inicializar();

        maquina.Iniciar();
        Assert.Equal(EstadoCep.E4Operando, maquina.Estado);
        maquina.Parar();
        Assert.Equal(EstadoCep.E3Pronto, maquina.Estado);
        maquina.Iniciar();
        Assert.Equal(EstadoCep.E4Operando, maquina.Estado);
        maquina.Sair();
        Assert.Equal(EstadoCep.E6Encerrado, maquina.Estado);
    }

    [Fact]
    public void Botoes_fora_de_hora_sao_ignorados()
    {
        var maquina = Criar();
        maquina.Inicializar();
        maquina.Parar();
        maquina.TentarNovamente();
        Assert.Equal(EstadoCep.E3Pronto, maquina.Estado);
        maquina.Sair();
        maquina.Iniciar();
        Assert.Equal(EstadoCep.E6Encerrado, maquina.Estado);
    }

    [Fact]
    public void Falha_na_recepcao_durante_a_operacao_vai_para_erro()
    {
        var maquina = Criar();
        maquina.Inicializar();
        maquina.Iniciar();

        maquina.NotificarFalha(new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.NetworkDown));
        EsperarAte(() => maquina.Estado == EstadoCep.E2Erro);
        Assert.Equal(0, maquina.PortaRecepcaoAberta);

        maquina.TentarNovamente();
        Assert.Equal(EstadoCep.E3Pronto, maquina.Estado);
        maquina.Sair();
    }

    [Fact]
    public void Iniciar_descarta_o_que_chegou_enquanto_estava_parado()
    {
        var maquina = Criar();
        maquina.Inicializar();
        var destino = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, maquina.PortaRecepcaoAberta);
        using (var envio = new System.Net.Sockets.UdpClient())
            for (int idCasa = 1; idCasa <= 5; idCasa++)
            {
                var bytes = new PacoteEvento(idCasa, CodEvento.Telemetria, -18.92, -48.27, DateTime.UtcNow, 1).ParaBytes();
                envio.Send(bytes, bytes.Length, destino);
            }
        Thread.Sleep(100);

        maquina.Iniciar();
        EsperarAte(() => maquina.Retrato is not null);
        Assert.Equal(0, maquina.Retrato!.RecebidosNoSegundo);
        Assert.Equal(0, maquina.Retrato.CasasOuvidas);
        maquina.Sair();
    }
}

public class HistoricoRecepcaoTestes
{
    private static readonly DateTime T0 = new(2026, 12, 3, 19, 7, 0, DateTimeKind.Local);

    private static HistoricoRecepcao Criar(int maximoJanelas = 60) => new(TimeSpan.FromSeconds(10), maximoJanelas);

    [Fact]
    public void Dez_segundos_viram_uma_janela_com_as_somas()
    {
        var historico = Criar();
        for (int s = 0; s < 10; s++)
            historico.Registrar(T0.AddSeconds(s + 0.4), telemetria: 29_990 + s, quedas: s == 3 ? 400 : 0,
                retomadas: 0, invalidos: 0, perdidosTotal: 0);

        var janela = Assert.Single(historico.Janelas());
        Assert.Equal(T0, janela.Inicio);
        Assert.Equal(T0.AddSeconds(10), janela.Fim);
        Assert.Equal(10, janela.Segundos);
        Assert.Equal(299_945, janela.Telemetria);
        Assert.Equal(400, janela.Quedas);
        Assert.Equal(300_345, janela.Recebidos);
        Assert.Equal(29_990, janela.MenorSegundo);
        Assert.Equal(30_393, janela.MaiorSegundo);
        Assert.Equal(30_034.5, janela.MediaPorSegundo);
    }

    [Fact]
    public void Segundo_da_janela_seguinte_fecha_a_anterior_e_a_mais_recente_vem_primeiro()
    {
        var historico = Criar();
        historico.Registrar(T0.AddSeconds(8.5), 10, 0, 0, 0, 0);
        historico.Registrar(T0.AddSeconds(9.5), 10, 0, 0, 0, 0);
        historico.Registrar(T0.AddSeconds(10.5), 7, 0, 0, 0, 0);

        var janelas = historico.Janelas();
        Assert.Equal(2, janelas.Count);
        Assert.Equal(T0.AddSeconds(10), janelas[0].Inicio);
        Assert.Equal(1, janelas[0].Segundos);
        Assert.Equal(T0, janelas[1].Inicio);
        Assert.Equal(2, janelas[1].Segundos);
        Assert.Equal(20, janelas[1].Recebidos);
    }

    [Fact]
    public void Perdidos_somam_so_o_que_aumentou_no_total()
    {
        var historico = Criar();
        historico.Registrar(T0.AddSeconds(1), 10, 0, 0, 0, perdidosTotal: 3);
        historico.Registrar(T0.AddSeconds(2), 10, 0, 0, 2, perdidosTotal: 3);
        historico.Registrar(T0.AddSeconds(11), 10, 0, 0, 0, perdidosTotal: 8);

        var janelas = historico.Janelas();
        Assert.Equal(5, janelas[0].Perdidos);
        Assert.Equal(3, janelas[1].Perdidos);
        Assert.Equal(2, janelas[1].Invalidos);
    }

    [Fact]
    public void Guarda_so_as_ultimas_janelas_fechadas()
    {
        var historico = Criar(maximoJanelas: 3);
        for (int s = 0; s < 60; s++)
            historico.Registrar(T0.AddSeconds(s + 0.5), 1, 0, 0, 0, 0);

        var janelas = historico.Janelas();
        Assert.Equal(4, janelas.Count);
        Assert.Equal(T0.AddSeconds(50), janelas[0].Inicio);
        Assert.Equal(T0.AddSeconds(20), janelas[^1].Inicio);
    }

    [Fact]
    public void A_t1_publica_as_janelas_no_retrato()
    {
        var config = new ConfiguracaoCep { CasasEsperadas = 10 };
        var t1 = new T1Recepcao(config, new ControleNumPct(10, config.JanelaConferencia, config.JanelaPerdidos),
            new(), new(), log: null, logCompleto: false, aoFalhar: _ => { });
        byte[] pacote = new PacoteEvento(1, CodEvento.Telemetria, -18.92, -48.27, DateTime.UtcNow, 1).ParaBytes();

        RetratoRecepcao? retrato = null;
        for (int segundo = 1; segundo <= 3; segundo++)
        {
            for (int i = 0; i < segundo; i++) t1.TratarDatagrama(pacote, TimeSpan.FromSeconds(segundo - 0.5));
            retrato = t1.PublicarRetrato(TimeSpan.FromSeconds(segundo));
        }

        var janelas = retrato!.Janelas!;
        Assert.InRange(janelas.Count, 1, 2);
        Assert.Equal(3, janelas.Sum(janela => janela.Segundos));
        Assert.Equal(6, janelas.Sum(janela => janela.Recebidos));
    }
}

public class SerieRecepcaoTestes
{
    [Fact]
    public void Retrato_traz_os_recebidos_dos_ultimos_60_segundos()
    {
        var config = new ConfiguracaoCep { CasasEsperadas = 10 };
        var t1 = new T1Recepcao(config, new ControleNumPct(10, config.JanelaConferencia, config.JanelaPerdidos),
            new(), new(), log: null, logCompleto: false, aoFalhar: _ => { });
        byte[] pacote = new PacoteEvento(1, CodEvento.Telemetria, -18.92, -48.27, DateTime.UtcNow, 1).ParaBytes();

        RetratoRecepcao? retrato = null;
        for (int segundo = 0; segundo < 70; segundo++)
        {
            for (int i = 0; i < segundo; i++) t1.TratarDatagrama(pacote, TimeSpan.FromSeconds(segundo));
            retrato = t1.PublicarRetrato(TimeSpan.FromSeconds(segundo + 1));
        }

        Assert.Equal(60, retrato!.RecebidosUltimos60.Count);
        Assert.Equal(10, retrato.RecebidosUltimos60[0]);
        Assert.Equal(69, retrato.RecebidosUltimos60[^1]);
    }

    [Fact]
    public void Retrato_traz_a_taxa_e_os_maximos_da_operacao()
    {
        var config = new ConfiguracaoCep { CasasEsperadas = 10 };
        var filaQuedas = new System.Collections.Concurrent.BlockingCollection<PacoteEvento>();
        var t1 = new T1Recepcao(config, new ControleNumPct(10, config.JanelaConferencia, config.JanelaPerdidos),
            filaQuedas, new(), log: null, logCompleto: false, aoFalhar: _ => { }, medidor: new MedidorProcessador());

        for (int casa = 1; casa <= 3; casa++)
            t1.TratarDatagrama(new PacoteEvento(casa, CodEvento.Telemetria, -18.92, -48.27, DateTime.UtcNow, 1).ParaBytes(), TimeSpan.FromSeconds(0.5));
        t1.PublicarRetrato(TimeSpan.FromSeconds(1));
        for (int casa = 1; casa <= 5; casa++)
            t1.TratarDatagrama(new PacoteEvento(casa, CodEvento.Queda, -18.92, -48.27, DateTime.UtcNow, 2).ParaBytes(), TimeSpan.FromSeconds(1.5));
        t1.PublicarRetrato(TimeSpan.FromSeconds(2));
        var retrato = t1.PublicarRetrato(TimeSpan.FromSeconds(3));

        Assert.Equal(3, retrato.Segundos);
        Assert.Equal(8, retrato.RecebidosTotal);
        Assert.Equal(0, retrato.MenorSegundo);
        Assert.Equal(5, retrato.MaiorSegundo);
        Assert.Equal(5, retrato.MaximoFilaQuedas);
        Assert.Equal(0, retrato.BytesNoSocket);
        Assert.InRange(retrato.Processador, 0, 100);
    }
}
