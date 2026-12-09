using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using M5.Cep.Logica;

namespace M5.Cep.Tela;

public sealed record LinhaAlarme(string Id, string Casas, string Centro, string Raio, string Desde);

public sealed record LinhaHistorico(string Id, string Casas, string Inicio, string Fim, string Motivo);

public sealed record LinhaJanela(string Janela, string Recebidos, string Telemetria, string Quedas, string Retomadas,
    string Media, string MenorMaior, string Perdidos, string Invalidos);

public partial class JanelaCep : Window
{
    private readonly MaquinaCep _maquina;
    private readonly DispatcherTimer _relogio;
    private bool _saindo;

    private IReadOnlyList<JanelaRecepcao>? _janelasMostradas;
    private EstadoCep _estadoDasJanelas;

    public MaquinaCep Maquina => _maquina;

    public JanelaCep() : this(new ConfiguracaoCep(), logCompleto: false) { }

    public JanelaCep(ConfiguracaoCep config, bool logCompleto)
    {
        InitializeComponent();
        _maquina = new MaquinaCep(config, Avisar, gravarLog: true, logCompleto: logCompleto);

        BotaoIniciar.Click += (_, _) => _maquina.Iniciar();
        BotaoParar.Click += (_, _) => _maquina.Parar();
        BotaoTentar.Click += (_, _) => _maquina.TentarNovamente();
        BotaoSair.Click += (_, _) => Close();

        Opened += (_, _) => { _maquina.Inicializar(); Atualizar(); };

        Closing += (_, _) =>
        {
            if (_saindo) return;
            _saindo = true;
            _relogio!.Stop();
            _maquina.Sair();
        };

        _relogio = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _relogio.Tick += (_, _) => Atualizar();
        _relogio.Start();
    }

    // o aviso pode vir de qualquer thread, por isso passa pela thread da tela
    private void Avisar(string texto) => Dispatcher.UIThread.Post(() =>
    {
        int comandos = texto.IndexOf(". comandos:", StringComparison.Ordinal);
        if (comandos >= 0) texto = texto[..comandos];
        TextoAviso.Text = $"{DateTime.Now:HH:mm:ss}  {texto}";
        bool problema = texto.Contains("ERRO") || texto.Contains("aviso");
        TextoAviso.Foreground = problema ? Brushes.Firebrick : Brushes.Gray;
    });

    public void Atualizar()
    {
        var config = _maquina.Configuracao;
        var estado = _maquina.Estado;

        TextoEstado.Text = NomeDoEstado(estado);
        LuzEstado.Fill = estado switch
        {
            EstadoCep.E4Operando => Brushes.SeaGreen,
            EstadoCep.E2Erro => Brushes.Firebrick,
            _ => Brushes.Silver,
        };
        string sessao = _maquina.IdSessao;
        TextoSessao.Text = sessao.Length == 0 ? "" : $"Sessão: {sessao[..8]}…";

        BotaoIniciar.IsEnabled = estado == EstadoCep.E3Pronto;
        BotaoParar.IsEnabled = estado == EstadoCep.E4Operando;
        BotaoTentar.IsEnabled = estado == EstadoCep.E2Erro;
        BotaoSair.IsEnabled = estado is EstadoCep.E2Erro or EstadoCep.E3Pronto or EstadoCep.E4Operando;

        TextoParametros.Text = $"N = {config.CasasParaAlarme} casas        P = {config.PorcentagemRetomadas:0}%\n" +
                               $"R = {config.RaioVizinhancaMetros:0} m          minPts = {config.MinimoVizinhas}\n" +
                               $"T = {config.JanelaTempo.TotalSeconds:0} s";

        var retrato = _maquina.Retrato;
        if (retrato is null)
        {
            TextoRecepcao.Text = estado == EstadoCep.E4Operando ? "aguardando o primeiro segundo..." : "parado";
        }
        else
        {
            int total = retrato.CasasOuvidas + retrato.CasasSemEnergia;
            string conferido = total == config.CasasEsperadas ? "  ✓" : "";
            TextoRecepcao.Text =
                $"Casas ouvidas ({config.JanelaConferencia.TotalSeconds:0} s): {retrato.CasasOuvidas:N0}\n" +
                $"Casas sem energia: {retrato.CasasSemEnergia:N0}\n" +
                $"Total: {total:N0} de {config.CasasEsperadas:N0}{conferido}\n" +
                $"Perdidos: {retrato.PerdidosNaJanela:N0} ({config.JanelaPerdidos.TotalSeconds:0} s), {retrato.PerdidosTotal:N0} total\n" +
                $"Inválidos: {retrato.InvalidosTotal:N0}\n" +
                $"Taxa: {retrato.RecebidosNoSegundo:N0} pacotes/s";
            Grafico.Valores = retrato.RecebidosUltimos60;
        }

        ListaAlarmes.ItemsSource = _maquina.Alarmes()
            .Select(alarme => new LinhaAlarme(alarme.IdAlarme.ToString(), $"{alarme.CasasNaListaAtual:N0}",
                $"{ComPonto(alarme.CentroLat)} / {ComPonto(alarme.CentroLon)}", $"{alarme.RaioMetros:0} m",
                alarme.Desde.ToLocalTime().ToString("HH:mm:ss")))
            .ToList();
        ListaHistorico.ItemsSource = _maquina.Historico()
            .Select(item => new LinhaHistorico(item.IdAlarme.ToString(), $"{item.Casas:N0}",
                item.Inicio.ToLocalTime().ToString("HH:mm:ss"), item.Fim.ToLocalTime().ToString("HH:mm:ss"), item.Motivo))
            .ToList();

        var envio = _maquina.RetratoEnvio;
        TextoEnvio.Text = $"Envio ao Módulo 3: broadcast {config.EnderecoBroadcast}, porta {config.PortaModuloTres}" +
                          (envio is null ? "" : $" - {envio.Mensagens:N0} mensagens ({envio.Partes:N0} partes, {envio.Erros:N0} erros)");
        TextoLatencia.Text = _maquina.UltimaLatenciaMs is double latencia
            ? $"Último alarme gerado em {latencia:0.0} ms"
            : "Nenhum alarme ainda";

        AtualizarHistoricoRecepcao(config, estado);
    }

    private void AtualizarHistoricoRecepcao(ConfiguracaoCep config, EstadoCep estado)
    {
        int segundosJanela = (int)config.DuracaoJanelaHistorico.TotalSeconds;
        TextoHistoricoRecepcao.Text =
            $"Cada casa normal manda 1 telemetria a cada 10 s: numa janela completa chegam ≈ {config.CasasEsperadas:N0} pacotes " +
            $"(menos as casas sem energia). Janelas de {segundosJanela} s alinhadas no relógio; guarda as últimas " +
            $"{config.JanelasHistorico} ({config.JanelasHistorico * segundosJanela / 60} min) e recomeça a cada Iniciar.";

        var janelas = _maquina.JanelasRecepcao;
        if (ReferenceEquals(janelas, _janelasMostradas) && estado == _estadoDasJanelas) return;
        _janelasMostradas = janelas;
        _estadoDasJanelas = estado;

        ListaJanelas.ItemsSource = janelas
            .Select((janela, indice) =>
            {
                string marca = janela.Segundos >= segundosJanela ? ""
                    : indice == 0 && estado == EstadoCep.E4Operando ? "  (em andamento)"
                    : $"  (parcial, {janela.Segundos} s)";
                return new LinhaJanela($"{janela.Inicio:HH:mm:ss} – {janela.Fim:HH:mm:ss}{marca}",
                    $"{janela.Recebidos:N0}", $"{janela.Telemetria:N0}", $"{janela.Quedas:N0}", $"{janela.Retomadas:N0}",
                    $"{janela.MediaPorSegundo:N0}", $"{janela.MenorSegundo:N0} / {janela.MaiorSegundo:N0}",
                    $"{janela.Perdidos:N0}", $"{janela.Invalidos:N0}");
            })
            .ToList();
    }

    private static string NomeDoEstado(EstadoCep estado) => estado switch
    {
        EstadoCep.E1Inicializacao => "Inicialização",
        EstadoCep.E2Erro => "Erro",
        EstadoCep.E3Pronto => "Pronto",
        EstadoCep.E4Operando => "Operando",
        EstadoCep.E5Encerrando => "Encerrando",
        _ => "Encerrado",
    };

    private static string ComPonto(double valor) => valor.ToString("F4", CultureInfo.InvariantCulture);
}
