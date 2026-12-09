using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace M5.Testes;

public class AppTestes : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Light;
    }
}

public static class EntradaTestes
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<AppTestes>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public static class SessaoTelas
{
    private static readonly HeadlessUnitTestSession Sessao = HeadlessUnitTestSession.StartNew(typeof(EntradaTestes));

    public static string PastaImagens { get; } = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "telas")).FullName;

    public static void Executar(Action acao) => Sessao.Dispatch(acao, CancellationToken.None).GetAwaiter().GetResult();

    public static string SalvarImagem(Window janela, string nome)
    {
        string caminho = Path.Combine(PastaImagens, nome + ".png");
        for (int tique = 0; tique < 5; tique++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        var imagem = janela.CaptureRenderedFrame() ?? throw new InvalidOperationException("a janela nao foi desenhada");
        imagem.Save(caminho, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        return caminho;
    }
}

public class InfraestruturaTelasTestes
{
    [Fact]
    public void Abre_uma_janela_sem_monitor_e_salva_a_imagem()
    {
        string caminho = "";
        SessaoTelas.Executar(() =>
        {
            var janela = new Window { Width = 300, Height = 100, Content = new TextBlock { Text = "teste" } };
            janela.Show();
            caminho = SessaoTelas.SalvarImagem(janela, "infraestrutura");
            janela.Close();
        });
        Assert.True(new FileInfo(caminho).Length > 0);
    }
}

public class JanelaCepTestes
{
    private static T Achar<T>(Window janela, string nome) where T : Control =>
        janela.FindControl<T>(nome) ?? throw new InvalidOperationException($"componente {nome} nao encontrado");

    private static void Clicar(Window janela, string nome) =>
        Achar<Button>(janela, nome).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public void Iniciar_mostra_o_alarme_e_parar_leva_ao_historico()
    {
        // tudo numa execucao so na thread da tela, senao a imagem nao mostra as mudancas
        var config = new M5.Cep.ConfiguracaoCep { PortaRecepcao = 0, EnderecoBroadcast = "127.0.0.1", PortaModuloTres = 53_999 };
        M5.Cep.Tela.JanelaCep? janela = null;

        SessaoTelas.Executar(() =>
        {
            janela = new M5.Cep.Tela.JanelaCep(config, logCompleto: false);
            janela.Show();
            janela.Atualizar();
            Assert.Equal("Pronto", Achar<TextBlock>(janela, "TextoEstado").Text);
            Assert.False(Achar<Button>(janela, "BotaoParar").IsEnabled);
            Clicar(janela, "BotaoIniciar");
            Assert.Equal(M5.Cep.EstadoCep.E4Operando, janela.Maquina.Estado);

            var destino = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, janela.Maquina.PortaRecepcaoAberta);
            using (var envio = new System.Net.Sockets.UdpClient())
                for (int i = 0; i < 60; i++)
                {
                    var (lat, lon) = M5.Comum.Geo.ParaGraus((i % 10) * 9, (i / 10) * 9);
                    var bytes = new M5.Comum.PacoteEvento(i + 1, M5.Comum.CodEvento.Queda, lat, lon, DateTime.UtcNow, 1).ParaBytes();
                    envio.Send(bytes, bytes.Length, destino);
                }
            var maquina = janela.Maquina;
            Assert.True(SpinWait.SpinUntil(() => maquina.Alarmes().Count == 1 && maquina.Retrato?.RecebidosNoSegundo > 0,
                TimeSpan.FromSeconds(5)));

            janela.Atualizar();
            Assert.Equal("Operando", Achar<TextBlock>(janela, "TextoEstado").Text);
            Assert.Single((IEnumerable<object>)Achar<ItemsControl>(janela, "ListaAlarmes").ItemsSource!);
            SessaoTelas.SalvarImagem(janela, "tela_5a_operando");

            Clicar(janela, "BotaoParar");
            janela.Atualizar();
            Assert.Equal("Pronto", Achar<TextBlock>(janela, "TextoEstado").Text);
            var historico = ((IEnumerable<M5.Cep.Tela.LinhaHistorico>)Achar<ItemsControl>(janela, "ListaHistorico").ItemsSource!).ToList();
            Assert.Equal("parada do 5a", Assert.Single(historico).Motivo);
            Assert.InRange(janela.Maquina.RetratoEnvio!.Mensagens, 3, 4);
            SessaoTelas.SalvarImagem(janela, "tela_5a_parado");

            Achar<TabControl>(janela, "Abas").SelectedIndex = 1;
            janela.Atualizar();
            var janelas = ((IEnumerable<M5.Cep.Tela.LinhaJanela>)Achar<ItemsControl>(janela, "ListaJanelas").ItemsSource!).ToList();
            Assert.NotEmpty(janelas);
            Assert.Contains("parcial", janelas[0].Janela);
            SessaoTelas.SalvarImagem(janela, "tela_5a_historico");
            janela.Close();
        });
        Assert.Equal(M5.Cep.EstadoCep.E6Encerrado, janela!.Maquina.Estado);
    }
}

public class MiniMapaTestes
{
    [Fact]
    public void Conversao_mantem_a_proporcao_e_volta_ao_mesmo_ponto()
    {
        var conversor = new M5.Gerador.Tela.ConversorMiniMapa(500, 500);
        var area = conversor.AreaRecorte;
        Assert.Equal(500, area.Width, precision: 6);
        Assert.InRange(area.Width / area.Height, 1.17, 1.19);

        var canto = conversor.ParaPixel(M5.Comum.Recorte.LatMax, M5.Comum.Recorte.LonMin);
        Assert.Equal(area.Left, canto.X, precision: 1);
        Assert.Equal(area.Top, canto.Y, precision: 1);

        var (lat, lon) = conversor.ParaGraus(new Avalonia.Point(123, 260));
        var volta = conversor.ParaPixel(lat, lon);
        Assert.Equal(123, volta.X, precision: 6);
        Assert.Equal(260, volta.Y, precision: 6);
    }

    [Fact]
    public void Primeiro_clique_marca_o_centro_o_mouse_ajusta_e_o_segundo_fixa()
    {
        var estado = new M5.Gerador.Tela.EstadoMiniMapa();
        double lat = M5.Comum.Recorte.LatCentro, lon = M5.Comum.Recorte.LonCentro;
        var (lat100, lon100) = M5.Comum.Geo.ParaGraus(100, 0);
        var (lat50, lon50) = M5.Comum.Geo.ParaGraus(50, 0);

        estado.Clique(lat, lon);
        Assert.True(estado.TemCentro);
        Assert.Equal(0, estado.RaioMetros);

        estado.Mover(lat100, lon100);
        Assert.Equal(100, estado.RaioMetros, precision: 3);
        estado.Mover(lat50, lon50);
        Assert.Equal(50, estado.RaioMetros, precision: 3);

        estado.Clique(lat100, lon100);
        Assert.True(estado.Fixo);
        estado.Mover(lat50, lon50);
        Assert.Equal(100, estado.RaioMetros, precision: 3);

        estado.Clique(lat50, lon50);
        Assert.False(estado.Fixo);
        Assert.Equal(lat50, estado.Lat);

        estado.Limpar();
        Assert.False(estado.TemCentro);
    }

    [Fact]
    public void Desenha_o_recorte_os_eventos_e_o_circulo_novo()
    {
        SessaoTelas.Executar(() =>
        {
            var mapa = new M5.Gerador.Tela.MiniMapa
            {
                Eventos = new[]
                {
                    new M5.Gerador.Tela.EventoNoMapa(1, M5.Comum.Recorte.LatCentro, M5.Comum.Recorte.LonCentro, 100),
                    new M5.Gerador.Tela.EventoNoMapa(2, -18.905, -48.260, 100),
                    new M5.Gerador.Tela.EventoNoMapa(3, -18.930, -48.288, 150),
                },
            };
            mapa.Estado.Definir(-18.925, -48.270, 120);
            var janela = new Window { Width = 520, Height = 460, Content = mapa };
            janela.Show();
            string caminho = SessaoTelas.SalvarImagem(janela, "minimapa");
            Assert.True(new FileInfo(caminho).Length > 0);
            janela.Close();
        });
    }

    [Fact]
    public void As_imagens_das_ruas_cobrem_o_recorte_inteiro()
    {
        var pedacos = M5.Gerador.Tela.MosaicoRuas.CobrirRecorte(14);
        Assert.InRange(pedacos.Count, 4, 16);

        foreach (var (lat, lon) in new[]
                 {
                     (M5.Comum.Recorte.LatMax, M5.Comum.Recorte.LonMin), (M5.Comum.Recorte.LatMax, M5.Comum.Recorte.LonMax),
                     (M5.Comum.Recorte.LatMin, M5.Comum.Recorte.LonMin), (M5.Comum.Recorte.LatMin, M5.Comum.Recorte.LonMax),
                 })
            Assert.Contains(pedacos, p => p.LatSul <= lat && lat <= p.LatNorte && p.LonOeste <= lon && lon <= p.LonLeste);
    }

    [Fact]
    public void Cada_imagem_tem_os_limites_da_grade_e_encosta_na_vizinha()
    {
        var (x, y) = M5.Gerador.Tela.MosaicoRuas.Posicao(M5.Comum.Recorte.LatCentro, M5.Comum.Recorte.LonCentro, 14);
        var pedaco = M5.Gerador.Tela.MosaicoRuas.Pedaco(14, (int)x, (int)y);

        Assert.InRange(M5.Comum.Recorte.LatCentro, pedaco.LatSul, pedaco.LatNorte);
        Assert.InRange(M5.Comum.Recorte.LonCentro, pedaco.LonOeste, pedaco.LonLeste);
        Assert.Equal(360.0 / (1 << 14), pedaco.LonLeste - pedaco.LonOeste, precision: 9);

        var direita = M5.Gerador.Tela.MosaicoRuas.Pedaco(14, (int)x + 1, (int)y);
        var baixo = M5.Gerador.Tela.MosaicoRuas.Pedaco(14, (int)x, (int)y + 1);
        Assert.Equal(pedaco.LonLeste, direita.LonOeste, precision: 9);
        Assert.Equal(pedaco.LatSul, baixo.LatNorte, precision: 9);

        Assert.Equal($"https://tile.openstreetmap.org/14/{(int)x}/{(int)y}.png", pedaco.Url);
        Assert.Equal(Path.Combine("mapa", "osm", "14", ((int)x).ToString(), $"{(int)y}.png"), pedaco.Caminho("mapa"));
    }

    [Fact]
    public void Desenha_as_ruas_por_baixo_dos_circulos()
    {
        SessaoTelas.Executar(() =>
        {
            var pedacos = M5.Gerador.Tela.MosaicoRuas.CobrirRecorte(14);
            var ruas = pedacos.Select(p => (p, ImagemFalsa((p.X + p.Y) % 2 == 0 ? 0xFFB8D4E8u : 0xFFE8D8B8u))).ToList();
            var mapa = new M5.Gerador.Tela.MiniMapa
            {
                Ruas = ruas,
                Eventos = new[] { new M5.Gerador.Tela.EventoNoMapa(1, M5.Comum.Recorte.LatCentro, M5.Comum.Recorte.LonCentro, 300) },
            };
            Assert.Equal(pedacos.Count, mapa.Ruas.Count);
            var janela = new Window { Width = 520, Height = 460, Content = mapa };
            janela.Show();
            string caminho = SessaoTelas.SalvarImagem(janela, "minimapa_ruas");
            Assert.True(new FileInfo(caminho).Length > 0);
            janela.Close();
        });
    }

    private static Avalonia.Media.Imaging.Bitmap ImagemFalsa(uint cor)
    {
        var imagem = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(256, 256), new Avalonia.Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        var pixels = new int[256 * 256];
        for (int linha = 0; linha < 256; linha++)
            for (int coluna = 0; coluna < 256; coluna++)
                pixels[linha * 256 + coluna] = (int)(linha < 4 || coluna < 4 ? 0xFF404040u : cor);
        using (var memoria = imagem.Lock())
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, memoria.Address, pixels.Length);
        return imagem;
    }
}

public class JanelaGeradorTestes
{
    private static T Achar<T>(Window janela, string nome) where T : Control =>
        janela.FindControl<T>(nome) ?? throw new InvalidOperationException($"componente {nome} nao encontrado");

    private static void Clicar(Window janela, string nome) =>
        Achar<Button>(janela, nome).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public void Contador_mini_mapa_criar_e_apagar_pela_tela()
    {
        var pacotes = new System.Collections.Concurrent.ConcurrentQueue<M5.Comum.PacoteEvento>();
        SessaoTelas.Executar(() =>
        {
            var janela = new M5.Gerador.Tela.JanelaGerador(new M5.Gerador.ConfiguracaoGerador { RuasNoMiniMapa = false },
                () => new M5.Testes.Falsos.EnviadorFalso(pacotes));
            janela.Show();
            janela.Atualizar();
            Assert.Equal("Operando", Achar<TextBlock>(janela, "TextoEstado").Text);

            Assert.StartsWith("≈ ", Achar<TextBlock>(janela, "TextoContador").Text);
            Assert.True(Achar<Button>(janela, "BotaoCriar").IsEnabled);
            Clicar(janela, "BotaoCriar");
            Assert.Single(janela.Maquina.EventosAtivos());

            Achar<TextBox>(janela, "CampoLat").Text = "-18.91900";
            Achar<TextBox>(janela, "CampoLon").Text = "-48.27700";
            Achar<TextBox>(janela, "CampoRaio").Text = "800";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Contains("acima de 20.000", Achar<TextBlock>(janela, "TextoContador").Text);
            Assert.False(Achar<Button>(janela, "BotaoCriar").IsEnabled);

            var mapa = Achar<M5.Gerador.Tela.MiniMapa>(janela, "Mapa");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var area = mapa.Conversor.AreaRecorte;
            var noMapa = new Avalonia.Point(area.Left + area.Width * 0.8, area.Top + area.Height * 0.25);
            var naJanela = mapa.TranslatePoint(noMapa, janela)!.Value;
            janela.MouseDown(naJanela, Avalonia.Input.MouseButton.Left);
            janela.MouseUp(naJanela, Avalonia.Input.MouseButton.Left);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(mapa.Estado.TemCentro && !mapa.Estado.Fixo);
            janela.MouseMove(naJanela + new Avalonia.Point(8, 0));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(!mapa.Estado.Fixo);
            Assert.InRange(mapa.Estado.RaioMetros, 50, 120);
            janela.MouseDown(naJanela + new Avalonia.Point(8, 0), Avalonia.Input.MouseButton.Left);
            janela.MouseUp(naJanela + new Avalonia.Point(8, 0), Avalonia.Input.MouseButton.Left);
            Assert.True(mapa.Estado.Fixo);
            Assert.Equal(mapa.Estado.RaioMetros.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
                Achar<TextBox>(janela, "CampoRaio").Text);

            Clicar(janela, "BotaoCriar");
            janela.Atualizar();
            Assert.Equal(2, janela.Maquina.EventosAtivos().Count);
            SessaoTelas.SalvarImagem(janela, "tela_5b");

            var lista = Achar<ListBox>(janela, "ListaEventos");
            lista.SelectedItem = ((IEnumerable<M5.Gerador.Tela.LinhaEvento>)lista.ItemsSource!).First(linha => linha.Numero == 1);
            janela.Atualizar();
            Clicar(janela, "BotaoApagar");
            var maquina = janela.Maquina;
            Assert.True(SpinWait.SpinUntil(() => maquina.EventosAtivos().Count == 1, TimeSpan.FromSeconds(5)));
            Assert.Equal(2, maquina.EventosAtivos()[0].Numero);

            janela.Close();
            Assert.Equal(M5.Gerador.EstadoGerador.G5Encerrado, maquina.Estado);
        });
    }
}
