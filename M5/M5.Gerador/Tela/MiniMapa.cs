using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using M5.Comum;

namespace M5.Gerador.Tela;

public sealed class ConversorMiniMapa
{
    private static readonly double XMin = Geo.ParaMetros(Recorte.LatCentro, Recorte.LonMin).X;
    private static readonly double XMax = Geo.ParaMetros(Recorte.LatCentro, Recorte.LonMax).X;
    private static readonly double YMin = Geo.ParaMetros(Recorte.LatMin, Recorte.LonCentro).Y;
    private static readonly double YMax = Geo.ParaMetros(Recorte.LatMax, Recorte.LonCentro).Y;

    public double Escala { get; }

    public Rect AreaRecorte { get; }

    public ConversorMiniMapa(double largura, double altura)
    {
        Escala = Math.Min(largura / (XMax - XMin), altura / (YMax - YMin));
        double larguraRecorte = (XMax - XMin) * Escala, alturaRecorte = (YMax - YMin) * Escala;
        AreaRecorte = new Rect((largura - larguraRecorte) / 2, (altura - alturaRecorte) / 2, larguraRecorte, alturaRecorte);
    }

    public (double Lat, double Lon) ParaGraus(Point pixel)
    {
        double x = XMin + (pixel.X - AreaRecorte.Left) / Escala;
        double y = YMax - (pixel.Y - AreaRecorte.Top) / Escala;
        return Geo.ParaGraus(x, y);
    }

    public Point ParaPixel(double lat, double lon)
    {
        var (x, y) = Geo.ParaMetros(lat, lon);
        return new Point(AreaRecorte.Left + (x - XMin) * Escala, AreaRecorte.Top + (YMax - y) * Escala);
    }

    public bool DentroDoRecorte(Point pixel) => AreaRecorte.Contains(pixel);
}

public sealed class EstadoMiniMapa
{
    public bool TemCentro { get; private set; }

    public bool Fixo { get; private set; }

    public double Lat { get; private set; }

    public double Lon { get; private set; }

    public double RaioMetros { get; private set; }

    public void Clique(double lat, double lon)
    {
        if (!TemCentro || Fixo)
        {
            (Lat, Lon, RaioMetros) = (lat, lon, 0);
            TemCentro = true;
            Fixo = false;
        }
        else
        {
            RaioMetros = Geo.Distancia(Lat, Lon, lat, lon);
            Fixo = true;
        }
    }

    public void Mover(double lat, double lon)
    {
        if (TemCentro && !Fixo)
            RaioMetros = Geo.Distancia(Lat, Lon, lat, lon);
    }

    public void Definir(double lat, double lon, double raioMetros)
    {
        (Lat, Lon, RaioMetros) = (lat, lon, raioMetros);
        TemCentro = true;
        Fixo = true;
    }

    public void Limpar()
    {
        TemCentro = false;
        Fixo = false;
        RaioMetros = 0;
    }
}

public sealed record EventoNoMapa(int Numero, double Lat, double Lon, double RaioMetros);

public sealed class MiniMapa : Control
{
    private IReadOnlyList<EventoNoMapa> _eventos = Array.Empty<EventoNoMapa>();
    private IReadOnlyList<(PedacoRuas Pedaco, Bitmap Imagem)> _ruas = Array.Empty<(PedacoRuas, Bitmap)>();

    private static readonly IBrush Fundo = new SolidColorBrush(Color.Parse("#E6E6E6"));
    private static readonly IPen Borda = new Pen(Brushes.Gray, 1.5);
    private static readonly IPen CirculoEvento = new Pen(Brushes.DimGray, 1.5);
    private static readonly IPen CirculoNovo = new Pen(new SolidColorBrush(Color.Parse("#2B5797")), 2, new DashStyle(new double[] { 3, 2 }, 0));
    private static readonly Typeface Fonte = new(FontFamily.Default, weight: FontWeight.SemiBold);
    private static readonly Typeface FonteCredito = new(FontFamily.Default);
    private static readonly IBrush FundoCredito = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));

    public EstadoMiniMapa Estado { get; } = new();

    public event Action? CirculoMudou;

    public IReadOnlyList<EventoNoMapa> Eventos
    {
        get => _eventos;
        set { _eventos = value; InvalidateVisual(); }
    }

    public IReadOnlyList<(PedacoRuas Pedaco, Bitmap Imagem)> Ruas
    {
        get => _ruas;
        set { _ruas = value; InvalidateVisual(); }
    }

    public ConversorMiniMapa Conversor => new(Bounds.Width, Bounds.Height);

    public MiniMapa()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    public void Redesenhar() => InvalidateVisual();

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var ponto = e.GetPosition(this);
        if (!Conversor.DentroDoRecorte(ponto)) return;
        var (lat, lon) = Conversor.ParaGraus(ponto);
        Estado.Clique(lat, lon);
        InvalidateVisual();
        CirculoMudou?.Invoke();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!Estado.TemCentro || Estado.Fixo) return;
        var (lat, lon) = Conversor.ParaGraus(e.GetPosition(this));
        Estado.Mover(lat, lon);
        InvalidateVisual();
        CirculoMudou?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape) return;
        Estado.Limpar();
        InvalidateVisual();
        CirculoMudou?.Invoke();
    }

    public override void Render(DrawingContext desenho)
    {
        var conversor = Conversor;
        desenho.DrawRectangle(Fundo, null, conversor.AreaRecorte);
        DesenharRuas(desenho, conversor);
        desenho.DrawRectangle(null, Borda, conversor.AreaRecorte);

        foreach (var evento in _eventos)
        {
            var centro = conversor.ParaPixel(evento.Lat, evento.Lon);
            double raio = Math.Max(3, evento.RaioMetros * conversor.Escala);
            desenho.DrawEllipse(null, CirculoEvento, centro, raio, raio);
            desenho.DrawText(new FormattedText(evento.Numero.ToString(), System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, Fonte, 12, Brushes.Black), new Point(centro.X + raio + 2, centro.Y - 8));
        }

        if (Estado.TemCentro)
        {
            var centro = conversor.ParaPixel(Estado.Lat, Estado.Lon);
            double raio = Estado.RaioMetros * conversor.Escala;
            desenho.DrawEllipse(CirculoNovo.Brush, null, centro, 2.5, 2.5);
            if (raio > 0) desenho.DrawEllipse(null, CirculoNovo, centro, raio, raio);
        }
    }

    // o openstreetmap exige o credito quando as ruas aparecem
    private void DesenharRuas(DrawingContext desenho, ConversorMiniMapa conversor)
    {
        if (_ruas.Count == 0) return;
        using (desenho.PushClip(conversor.AreaRecorte))
        using (desenho.PushOpacity(0.75))
        {
            foreach (var (pedaco, imagem) in _ruas)
            {
                var cantoNoroeste = conversor.ParaPixel(pedaco.LatNorte, pedaco.LonOeste);
                var cantoSudeste = conversor.ParaPixel(pedaco.LatSul, pedaco.LonLeste);
                desenho.DrawImage(imagem, new Rect(cantoNoroeste, cantoSudeste));
            }
        }

        var credito = new FormattedText("© OpenStreetMap", System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, FonteCredito, 10, Brushes.DimGray);
        var area = conversor.AreaRecorte;
        var posicao = new Point(area.Right - credito.Width - 4, area.Bottom - credito.Height - 2);
        desenho.DrawRectangle(FundoCredito, null, new Rect(posicao.X - 2, posicao.Y, credito.Width + 4, credito.Height));
        desenho.DrawText(credito, posicao);
    }
}
