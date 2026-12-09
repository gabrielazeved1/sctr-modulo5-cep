using M5.Comum;
using M5.Gerador.Logica;

namespace M5.Gerador.Threads;

public sealed record AreaCirculo(double Lat, double Lon, double RaioMetros);

public sealed record PedidoAleatorio(int QuantidadeEventos, double RaioMetros, ModoCasas Modo,
    int K, TimeSpan Intervalo, int QuedasIsoladas, AreaCirculo? Area = null);

public sealed class GeradorAleatorio
{
    private readonly PedidoAleatorio _pedido;
    private readonly Cadastro _cadastro;
    private readonly Func<PedidoEvento, ResultadoCriacao> _criarEvento;
    private readonly Action<string> _avisar;
    private readonly Random _sorteio;
    private readonly CancellationTokenSource _parar = new();
    private readonly Thread _thread;

    public GeradorAleatorio(PedidoAleatorio pedido, Cadastro cadastro,
        Func<PedidoEvento, ResultadoCriacao> criarEvento, Action<string> avisar, Random sorteio)
    {
        _pedido = pedido;
        _cadastro = cadastro;
        _criarEvento = criarEvento;
        _avisar = avisar;
        _sorteio = sorteio;
        _thread = new Thread(Executar) { IsBackground = true, Name = "gerador aleatorio" };
    }

    public bool EstaGerando => _thread.IsAlive;

    public void Iniciar() => _thread.Start();

    public void EsperarTerminar() => _thread.Join();

    public void Parar()
    {
        _parar.Cancel();
        if (_thread.IsAlive)
            _thread.Join();
    }

    private void Executar()
    {
        double raio = _pedido.RaioMetros;

        Func<(double X, double Y)>? sortearCentro = _pedido.Area is null
            ? CentroNoRecorte(raio)
            : CentroNoCirculo(_pedido.Area, raio);
        if (sortearCentro is null)
            return;

        int total = _pedido.QuantidadeEventos + _pedido.QuedasIsoladas;
        int feitos = 0, criados = 0, recusados = 0;

        bool Pedir(PedidoEvento pedidoEvento)
        {
            ResultadoCriacao resultado = _criarEvento(pedidoEvento);
            if (resultado.Aceito) criados++;
            else
            {
                recusados++;
                _avisar($"gerador aleatório: evento recusado ({resultado.Mensagem})");
            }

            feitos++;
            if (feitos == total) return true;

            return !_parar.Token.WaitHandle.WaitOne(_pedido.Intervalo);
        }

        for (int i = 0; i < _pedido.QuantidadeEventos; i++)
        {
            if (_parar.IsCancellationRequested) return;
            var (x, y) = sortearCentro();
            var (lat, lon) = Geo.ParaGraus(x, y);
            if (!Pedir(new PedidoEvento(lat, lon, raio, _pedido.Modo, _pedido.K))) return;
        }

        for (int i = 0; i < _pedido.QuedasIsoladas; i++)
        {
            if (_parar.IsCancellationRequested) return;
            int idCasa = _sorteio.Next(1, _cadastro.Quantidade + 1);
            if (!Pedir(new PedidoEvento(_cadastro.Lat(idCasa), _cadastro.Lon(idCasa), 0))) return;
        }

        _avisar($"gerador aleatório: {criados} eventos criados, {recusados} recusados");
    }

    private Func<(double X, double Y)>? CentroNoRecorte(double raio)
    {
        double xMin = Geo.ParaMetros(Recorte.LatCentro, Recorte.LonMin).X;
        double xMax = Geo.ParaMetros(Recorte.LatCentro, Recorte.LonMax).X;
        double yMin = Geo.ParaMetros(Recorte.LatMin, Recorte.LonCentro).Y;
        double yMax = Geo.ParaMetros(Recorte.LatMax, Recorte.LonCentro).Y;

        if (2 * raio >= xMax - xMin || 2 * raio >= yMax - yMin)
        {
            _avisar($"gerador aleatório: raio de {raio} m não cabe no recorte");
            return null;
        }

        return () => (xMin + raio + _sorteio.NextDouble() * (xMax - xMin - 2 * raio),
                      yMin + raio + _sorteio.NextDouble() * (yMax - yMin - 2 * raio));
    }

    private Func<(double X, double Y)>? CentroNoCirculo(AreaCirculo area, double raio)
    {
        if (raio >= area.RaioMetros)
        {
            _avisar($"gerador aleatório: raio de {raio} m não cabe na área de {area.RaioMetros} m");
            return null;
        }

        var (xArea, yArea) = Geo.ParaMetros(area.Lat, area.Lon);
        double alcance = area.RaioMetros - raio;

        return () =>
        {
            // sem a raiz os centros se juntariam no meio do circulo
            double distancia = alcance * Math.Sqrt(_sorteio.NextDouble());
            double angulo = 2 * Math.PI * _sorteio.NextDouble();
            return (xArea + distancia * Math.Cos(angulo), yArea + distancia * Math.Sin(angulo));
        };
    }
}
