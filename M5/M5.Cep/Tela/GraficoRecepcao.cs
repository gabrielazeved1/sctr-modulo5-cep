using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace M5.Cep.Tela;

public sealed class GraficoRecepcao : Control
{
    private IReadOnlyList<int> _valores = Array.Empty<int>();

    private static readonly IPen Moldura = new Pen(Brushes.Gray, 1);
    private static readonly IPen Linha = new Pen(new SolidColorBrush(Color.Parse("#2B5797")), 1.5);
    private static readonly Typeface Fonte = new(FontFamily.Default);

    public IReadOnlyList<int> Valores
    {
        get => _valores;
        set
        {
            _valores = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext desenho)
    {
        const double margemEsquerda = 52, margemBaixo = 16;
        var area = new Rect(margemEsquerda, 4, Math.Max(1, Bounds.Width - margemEsquerda - 4),
            Math.Max(1, Bounds.Height - margemBaixo - 8));
        desenho.DrawRectangle(null, Moldura, area);

        int minimo = _valores.Count == 0 ? 0 : _valores.Min();
        int maximo = _valores.Count == 0 ? 1 : _valores.Max();
        double folga = Math.Max(1, (maximo - minimo) * 0.05);
        double baixo = Math.Max(0, minimo - folga), alto = maximo + folga;

        Escrever(desenho, $"{alto:N0}", new Point(2, area.Top));
        Escrever(desenho, $"{baixo:N0}", new Point(2, area.Bottom - 12));
        Escrever(desenho, "-60 s", new Point(area.Left, area.Bottom + 2));
        Escrever(desenho, "0", new Point(area.Right - 8, area.Bottom + 2));

        if (_valores.Count < 2) return;

        var geometria = new StreamGeometry();
        using (var caneta = geometria.Open())
        {
            for (int i = 0; i < _valores.Count; i++)
            {
                double x = area.Right - (_valores.Count - 1 - i) * area.Width / 59.0;
                double y = area.Bottom - (_valores[i] - baixo) / (alto - baixo) * area.Height;
                if (i == 0) caneta.BeginFigure(new Point(x, y), isFilled: false);
                else caneta.LineTo(new Point(x, y));
            }
            caneta.EndFigure(isClosed: false);
        }
        desenho.DrawGeometry(null, Linha, geometria);
    }

    private static void Escrever(DrawingContext desenho, string texto, Point posicao) =>
        desenho.DrawText(new FormattedText(texto, System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, Fonte, 10, Brushes.Gray), posicao);
}
