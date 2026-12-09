using System.Globalization;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using M5.Comum;
using M5.Gerador.Logica;
using M5.Gerador.Rede;
using M5.Gerador.Threads;

namespace M5.Gerador.Tela;

public sealed record LinhaEvento(int Numero, string Centro, string Raio, string Casas);

public partial class JanelaGerador : Window
{
    private readonly MaquinaGerador _maquina;
    private readonly DispatcherTimer _relogio;
    private bool _saindo;
    private bool _preenchendoCampos;  // evita reagir ao texto que o proprio codigo escreve
    private string _chaveLista = "";

    public MaquinaGerador Maquina => _maquina;

    public JanelaGerador() : this(new ConfiguracaoGerador(), null) { }

    public JanelaGerador(ConfiguracaoGerador config, Func<IEnviador>? criarEnviador)
    {
        InitializeComponent();
        _maquina = new MaquinaGerador(config, criarEnviador ?? (() => new EnviadorUdp(config.PortaDestino)), Avisar);

        PreencherCampos(Recorte.LatCentro, Recorte.LonCentro, config.RaioPadraoMetros);
        Mapa.Estado.Definir(Recorte.LatCentro, Recorte.LonCentro, config.RaioPadraoMetros);
        CampoQuantidade.Text = config.EventosAleatorios.ToString();
        CampoRaioAleatorio.Text = config.RaioPadraoMetros.ToString(CultureInfo.InvariantCulture);
        CampoIntervalo.Text = config.IntervaloAleatorio.TotalSeconds.ToString(CultureInfo.InvariantCulture);
        CampoIsoladas.Text = config.QuedasIsoladas.ToString();
        CampoAreaLat.Text = Texto(Recorte.LatCentro, 4);
        CampoAreaLon.Text = Texto(Recorte.LonCentro, 4);
        CampoAreaRaio.Text = "500";
        TextoLimites.Text = $"Limites: até {config.MaximoCasasPorEvento:N0} casas por evento e {config.MaximoEventosAtivos} eventos ativos";

        Mapa.CirculoMudou += () =>
        {
            if (Mapa.Estado.TemCentro) PreencherCampos(Mapa.Estado.Lat, Mapa.Estado.Lon, Mapa.Estado.RaioMetros);
            AtualizarContador();
        };
        CampoLat.TextChanged += (_, _) => CamposMudaram();
        CampoLon.TextChanged += (_, _) => CamposMudaram();
        CampoRaio.TextChanged += (_, _) => CamposMudaram();
        OpcaoTodas.IsCheckedChanged += (_, _) => AtualizarContador();
        OpcaoSorteadas.IsCheckedChanged += (_, _) => AtualizarContador();
        OpcaoVizinhas.IsCheckedChanged += (_, _) => AtualizarContador();
        CampoK.TextChanged += (_, _) => AtualizarContador();

        BotaoLimpar.Click += (_, _) => { Mapa.Estado.Limpar(); Mapa.Redesenhar(); AtualizarContador(); };
        BotaoCriar.Click += (_, _) => CriarEvento();
        BotaoApagar.Click += (_, _) => ApagarSelecionado();
        BotaoApagarTodos.Click += (_, _) => Avisar($"apagando {_maquina.ApagarTodos()} evento(s)");
        BotaoIniciarTelemetria.Click += (_, _) => _maquina.LigarTelemetria();
        BotaoPararTelemetria.Click += (_, _) => _maquina.DesligarTelemetria();
        BotaoGerar.Click += (_, _) => GerarAleatorios();
        BotaoTentar.Click += (_, _) => _maquina.TentarNovamente();
        BotaoSair.Click += (_, _) => Close();

        Opened += (_, _) =>
        {
            _maquina.Inicializar();
            Atualizar();
            if (config.RuasNoMiniMapa) _ = CarregarRuasAsync(config);
        };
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

    private async Task CarregarRuasAsync(ConfiguracaoGerador config)
    {
        var guardadas = await Task.Run(() => RuasOsm.BaixarAsync(config.PastaRuas, config.ZoomRuas));
        var ruas = RuasOsm.Abrir(guardadas);
        if (ruas.Count == 0)
        {
            Avisar("mini-mapa sem as ruas: sem internet para baixar na primeira vez");
            return;
        }
        Mapa.Ruas = ruas;
    }

    private void Avisar(string texto) => Dispatcher.UIThread.Post(() =>
    {
        int comandos = texto.IndexOf(". comandos:", StringComparison.Ordinal);
        if (comandos >= 0) texto = texto[..comandos];
        TextoAviso.Text = $"{DateTime.Now:HH:mm:ss}  {texto}";
        bool problema = texto.Contains("recusad") || texto.Contains("ERRO");
        TextoAviso.Foreground = problema ? Brushes.Firebrick : Brushes.Gray;
    });

    public void Atualizar()
    {
        var config = _maquina.Configuracao;
        var estado = _maquina.Estado;
        bool operando = estado == EstadoGerador.G3Operando;

        TextoEstado.Text = NomeDoEstado(estado);
        LuzEstado.Fill = estado switch
        {
            EstadoGerador.G3Operando => Brushes.SeaGreen,
            EstadoGerador.G2Erro => Brushes.Firebrick,
            _ => Brushes.Silver,
        };
        TextoCadastro.Text = $"Cadastro: {config.QuantidadeCasas:N0} casas (recorte do Módulo 3)";

        int ciclo = _maquina.TelemetriaUltimoCiclo;
        int emEvento = _maquina.CasasEmEvento;
        double periodo = config.PeriodoTelemetria.TotalSeconds;
        TextoTelemetria.Text = (_maquina.TelemetriaLigada ? $"Enviando: {ciclo / periodo:N0} pacotes/s" : "Parada") + "\n" +
                               $"Período por casa: {periodo:0} s\n" +
                               $"Último ciclo de {periodo:0} s: {ciclo:N0} enviados (+ {emEvento:N0} casas em evento = {ciclo + emEvento:N0})";
        BotaoIniciarTelemetria.IsEnabled = operando && !_maquina.TelemetriaLigada;
        BotaoPararTelemetria.IsEnabled = operando && _maquina.TelemetriaLigada;

        // so troca a lista quando ela muda, senao perde a selecao
        var eventos = _maquina.EventosAtivos();
        string chave = string.Join(",", eventos.Select(evento => evento.Numero));
        if (chave != _chaveLista)
        {
            int? selecionado = (ListaEventos.SelectedItem as LinhaEvento)?.Numero;
            var linhas = eventos.Select(evento => new LinhaEvento(evento.Numero,
                $"{Texto(evento.Pedido.Lat, 4)} / {Texto(evento.Pedido.Lon, 4)}",
                $"{evento.Pedido.RaioMetros:0} m", evento.DescricaoCasas())).ToList();
            ListaEventos.ItemsSource = linhas;
            ListaEventos.SelectedItem = linhas.FirstOrDefault(linha => linha.Numero == selecionado);
            _chaveLista = chave;
        }
        Mapa.Eventos = eventos.Select(evento => new EventoNoMapa(evento.Numero, evento.Pedido.Lat, evento.Pedido.Lon,
            evento.Pedido.RaioMetros)).ToList();

        BotaoApagar.IsEnabled = operando && ListaEventos.SelectedItem is not null;
        BotaoApagarTodos.IsEnabled = operando && eventos.Count > 0;
        BotaoGerar.IsEnabled = operando && !_maquina.GerandoAleatorios;
        BotaoTentar.IsEnabled = estado == EstadoGerador.G2Erro;
        BotaoSair.IsEnabled = estado is EstadoGerador.G2Erro or EstadoGerador.G3Operando;

        AtualizarContador();
    }

    private PedidoEvento? PedidoAtual()
    {
        if (!Mapa.Estado.TemCentro) return null;
        var modo = OpcaoTodas.IsChecked == true ? ModoCasas.Todas
                 : OpcaoVizinhas.IsChecked == true ? ModoCasas.Vizinhas : ModoCasas.Sorteadas;
        int k = int.TryParse(CampoK.Text, out var lido) ? lido : 0;
        return new PedidoEvento(Mapa.Estado.Lat, Mapa.Estado.Lon, Mapa.Estado.RaioMetros, modo, modo == ModoCasas.Todas ? 0 : k);
    }

    private void AtualizarContador()
    {
        var pedido = PedidoAtual();
        if (pedido is null)
        {
            TextoContador.Text = "clique no mini-mapa para marcar o centro";
            TextoContador.Foreground = Brushes.Gray;
            BotaoCriar.IsEnabled = false;
            return;
        }
        var (aceito, casas, motivo) = _maquina.AvaliarPedido(pedido);
        string base0 = pedido.Modo == ModoCasas.Todas ? $"≈ {casas:N0} casas no círculo" : $"{pedido.K:N0} de ≈ {casas:N0} casas no círculo";
        TextoContador.Text = aceito ? base0 : $"{base0} ({motivo})";
        TextoContador.Foreground = aceito ? Brushes.Black : Brushes.Firebrick;
        BotaoCriar.IsEnabled = aceito;
    }

    private void CriarEvento()
    {
        var pedido = PedidoAtual();
        if (pedido is null) return;
        var resultado = _maquina.CriarEvento(pedido);
        Avisar(resultado.Aceito ? resultado.Mensagem : $"recusado: {resultado.Mensagem}");
        if (resultado.Aceito)
        {
            Mapa.Estado.Limpar();
            Mapa.Redesenhar();
        }
        Atualizar();
    }

    private void ApagarSelecionado()
    {
        if (ListaEventos.SelectedItem is LinhaEvento linha && _maquina.ApagarEvento(linha.Numero))
            Avisar($"apagando o evento #{linha.Numero}");
    }

    private void GerarAleatorios()
    {
        if (!int.TryParse(CampoQuantidade.Text, out int quantidade) || !LerNumero(CampoRaioAleatorio.Text, out double raio)
            || !LerNumero(CampoIntervalo.Text, out double intervalo) || !int.TryParse(CampoIsoladas.Text, out int isoladas))
        {
            Avisar("recusado: confira quantidade, raio, intervalo e quedas isoladas");
            return;
        }
        AreaCirculo? area = null;
        if (OpcaoAreaCirculo.IsChecked == true)
        {
            if (!LerNumero(CampoAreaLat.Text, out double lat) || !LerNumero(CampoAreaLon.Text, out double lon)
                || !LerNumero(CampoAreaRaio.Text, out double raioArea))
            {
                Avisar("recusado: confira o centro e o raio da área");
                return;
            }
            area = new AreaCirculo(lat, lon, raioArea);
        }
        var pedido = new PedidoAleatorio(quantidade, raio, ModoCasas.Todas, 0, TimeSpan.FromSeconds(intervalo), isoladas, area);
        var resultado = _maquina.IniciarAleatorio(pedido);
        Avisar(resultado.Aceito ? resultado.Mensagem : $"recusado: {resultado.Mensagem}");
    }

    private void PreencherCampos(double lat, double lon, double raio)
    {
        _preenchendoCampos = true;
        CampoLat.Text = Texto(lat, 5);
        CampoLon.Text = Texto(lon, 5);
        CampoRaio.Text = raio.ToString("0", CultureInfo.InvariantCulture);
        _preenchendoCampos = false;
    }

    // o clique no mapa tambem preenche os campos, e nesse caso o circulo nao pode mudar
    private void CamposMudaram()
    {
        if (_preenchendoCampos) return;
        if (!LerNumero(CampoLat.Text, out double lat) || !LerNumero(CampoLon.Text, out double lon)
            || !LerNumero(CampoRaio.Text, out double raio))
            return;

        var estado = Mapa.Estado;
        bool igualAoCirculo = estado.TemCentro
            && Math.Abs(lat - estado.Lat) < 0.00001 && Math.Abs(lon - estado.Lon) < 0.00001
            && Math.Abs(raio - Math.Round(estado.RaioMetros)) < 0.5;
        if (igualAoCirculo) return;

        estado.Definir(lat, lon, raio);
        Mapa.Redesenhar();
        AtualizarContador();
    }

    private static string NomeDoEstado(EstadoGerador estado) => estado switch
    {
        EstadoGerador.G1Inicializacao => "Inicialização",
        EstadoGerador.G2Erro => "Erro",
        EstadoGerador.G3Operando => "Operando",
        EstadoGerador.G4Encerrando => "Encerrando",
        _ => "Encerrado",
    };

    private static string Texto(double valor, int casas) => valor.ToString("F" + casas, CultureInfo.InvariantCulture);

    private static bool LerNumero(string? texto, out double valor) =>
        double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
}
