using System.Globalization;
using M5.Comum;
using M5.Gerador;
using M5.Gerador.Logica;
using M5.Gerador.Rede;
using M5.Gerador.Threads;

if (!args.Contains("--console"))
{
    M5.Gerador.Tela.App.Abrir(args);
    return;
}

var padrao = new ConfiguracaoGerador();
if (!LerOpcao("--k", padrao.ThreadsTelemetria, out int threads) || threads < 1
    || !LerOpcao("--descartar", 0, out int cadaPacotes) || cadaPacotes < 0
    || !LerOpcao("--descartar-retomadas", 0, out int cadaRetomadas) || cadaRetomadas < 0)
{
    Console.WriteLine("uso: --console [--k <threads>] [--descartar <n>] [--descartar-retomadas <n>]");
    return;
}
var config = new ConfiguracaoGerador
{
    ThreadsTelemetria = threads,
    DescartarCadaPacotes = cadaPacotes,
    DescartarCadaRetomadas = cadaRetomadas,
};
if (cadaPacotes > 0)
    Console.WriteLine($"descarte proposital: 1 a cada {cadaPacotes:N0} pacotes não é enviado");
if (cadaRetomadas > 0)
    Console.WriteLine($"descarte proposital: 1 a cada {cadaRetomadas:N0} retomadas não é enviada");

var maquina = new MaquinaGerador(config, () => new EnviadorUdp(config.PortaDestino), Console.WriteLine);

Console.CancelKeyPress += (_, argumentos) =>
{
    argumentos.Cancel = true;
    maquina.Sair();
    Environment.Exit(0);
};

var medidor = new MedidorProcessador();

MostrarAjuda();
maquina.Inicializar();

while (maquina.Estado != EstadoGerador.G5Encerrado)
{
    string? linha = Console.ReadLine();
    if (linha is null)
    {
        maquina.Sair();
        break;
    }
    ExecutarComando(linha.Trim());
}

void ExecutarComando(string linha)
{
    if (linha.Length == 0) return;

    string[] partes = linha.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    string comando = partes[0].ToLowerInvariant();

    switch (comando)
    {
        case "criar":
            Criar(partes);
            break;
        case "apagar":
            Apagar(partes);
            break;
        case "aleatorio":
            Aleatorio(partes);
            break;
        case "parar":
            maquina.DesligarTelemetria();
            Console.WriteLine("telemetria parada");
            break;
        case "iniciar":
            maquina.LigarTelemetria();
            Console.WriteLine("telemetria ligada");
            break;
        case "status":
            MostrarStatus();
            break;
        case "tentar":
            maquina.TentarNovamente();
            break;
        case "ajuda":
            MostrarAjuda();
            break;
        case "sair":
            maquina.Sair();
            break;
        default:
            Console.WriteLine($"comando desconhecido: {comando} (digite ajuda)");
            break;
    }
}

void Criar(string[] partes)
{
    PedidoEvento pedido;
    if (partes.Length == 1)
    {
        pedido = new PedidoEvento(Recorte.LatCentro, Recorte.LonCentro, config.RaioPadraoMetros);
    }
    else if (partes.Length >= 4
             && LerNumero(partes[1], out double lat)
             && LerNumero(partes[2], out double lon)
             && LerNumero(partes[3], out double raio))
    {
        var modo = ModoCasas.Todas;
        int k = 0;
        if (partes.Length >= 5)
        {
            string textoModo = partes[4].ToLowerInvariant();
            if (textoModo == "sorteadas") modo = ModoCasas.Sorteadas;
            else if (textoModo == "vizinhas") modo = ModoCasas.Vizinhas;
            else if (textoModo != "todas")
            {
                Console.WriteLine("modo inválido: use todas, sorteadas <k> ou vizinhas <k>");
                return;
            }
            if (modo != ModoCasas.Todas && (partes.Length < 6 || !int.TryParse(partes[5], out k)))
            {
                Console.WriteLine($"falta o k: criar <lat> <lon> <raio> {textoModo} <k>");
                return;
            }
        }
        pedido = new PedidoEvento(lat, lon, raio, modo, k);
    }
    else
    {
        Console.WriteLine("uso: criar | criar <lat> <lon> <raio> [todas | sorteadas <k> | vizinhas <k>]");
        return;
    }

    ResultadoCriacao resultado = maquina.CriarEvento(pedido);
    Console.WriteLine(resultado.Aceito ? resultado.Mensagem : $"recusado: {resultado.Mensagem}");
}

void Apagar(string[] partes)
{
    if (partes.Length == 2 && partes[1].ToLowerInvariant() == "todos")
        Console.WriteLine($"apagando {maquina.ApagarTodos()} evento(s)");
    else if (partes.Length == 2 && int.TryParse(partes[1], out int numero))
        Console.WriteLine(maquina.ApagarEvento(numero) ? $"apagando o evento #{numero}" : $"não existe o evento #{numero}");
    else
        Console.WriteLine("uso: apagar <número> | apagar todos");
}

void Aleatorio(string[] partes)
{
    const string uso = "uso: aleatorio [n] [quedas isoladas] [area <lat> <lon> <raio da área>]";

    int posicaoArea = Array.IndexOf(partes, "area");
    int fimNumeros = posicaoArea < 0 ? partes.Length : posicaoArea;

    int quantidade = config.EventosAleatorios;
    int quedasIsoladas = config.QuedasIsoladas;
    if (fimNumeros > 3
        || (fimNumeros >= 2 && !int.TryParse(partes[1], out quantidade))
        || (fimNumeros >= 3 && !int.TryParse(partes[2], out quedasIsoladas)))
    {
        Console.WriteLine(uso);
        return;
    }

    AreaCirculo? area = null;
    if (posicaoArea >= 0)
    {
        if (partes.Length != posicaoArea + 4
            || !LerNumero(partes[posicaoArea + 1], out double lat)
            || !LerNumero(partes[posicaoArea + 2], out double lon)
            || !LerNumero(partes[posicaoArea + 3], out double raioArea))
        {
            Console.WriteLine(uso);
            return;
        }
        area = new AreaCirculo(lat, lon, raioArea);
    }

    var pedido = new PedidoAleatorio(quantidade, config.RaioPadraoMetros, ModoCasas.Todas, 0,
        config.IntervaloAleatorio, quedasIsoladas, area);
    ResultadoCriacao resultado = maquina.IniciarAleatorio(pedido);
    Console.WriteLine(resultado.Aceito ? resultado.Mensagem : $"recusado: {resultado.Mensagem}");
}

void MostrarStatus()
{
    double segundos = config.PeriodoTelemetria.TotalSeconds;
    int ultimoCiclo = maquina.TelemetriaUltimoCiclo;

    Console.WriteLine($"estado: {maquina.Estado} | telemetria: {(maquina.TelemetriaLigada ? "ligada" : "parada")}" +
                      $" | último ciclo de {segundos:0} s: {ultimoCiclo:N0} pacotes (≈ {ultimoCiclo / segundos:N0}/s)" +
                      $" | gerador aleatório: {(maquina.GerandoAleatorios ? "gerando" : "parado")}");
    Console.WriteLine($"processador: {medidor.Ler():0.0}% desde o status anterior, média {medidor.Media():0.0}% desde o início" +
                      $" ({medidor.Nucleos} núcleos, {config.ThreadsTelemetria} threads de telemetria)");
    if (maquina.Descarte.Ligada)
        Console.WriteLine($"descartados de propósito: {maquina.Descarte.Descartados:N0}");
    if (maquina.Estado == EstadoGerador.G2Erro)
        Console.WriteLine($"erro: {maquina.CausaErro}");

    var eventos = maquina.EventosAtivos();
    Console.WriteLine($"eventos ativos: {eventos.Count} de {config.MaximoEventosAtivos}");
    foreach (var evento in eventos)
        Console.WriteLine($"  #{evento.Numero}  centro ({ComPonto(evento.Pedido.Lat)}, {ComPonto(evento.Pedido.Lon)})" +
                          $"  {evento.Pedido.RaioMetros:0} m  {evento.DescricaoCasas()}  [{evento.Estado}]");
}

void MostrarAjuda()
{
    Console.WriteLine("""
        5b: comandos (digite e aperte enter)
          criar                                    evento padrão: centro do recorte, raio 100 m, todas as casas
          criar <lat> <lon> <raio>                 centro e raio escolhidos (use ponto: -18.905)
          criar <lat> <lon> <raio> sorteadas <k>   k casas sorteadas no círculo
          criar <lat> <lon> <raio> vizinhas <k>    as k casas mais próximas do centro
          apagar <número> | apagar todos
          aleatorio [n] [quedas isoladas]          gerador aleatório (padrão: 20 eventos, 1 por segundo, no recorte)
          aleatorio [n] [quedas] area <lat> <lon> <raio>   idem, com os centros sorteados nesse círculo
          parar | iniciar                          telemetria (só para teste)
          status                                   pacotes do último ciclo e eventos ativos
          tentar                                   tentar novamente, no estado de erro
          sair                                     apaga todos os eventos (manda as retomadas) e fecha
        """);
}

bool LerOpcao(string nome, int valorPadrao, out int valor)
{
    valor = valorPadrao;
    int posicao = Array.IndexOf(args, nome);
    if (posicao < 0) return true;
    return posicao + 1 < args.Length && int.TryParse(args[posicao + 1], out valor);
}

static string ComPonto(double valor) => valor.ToString("F5", CultureInfo.InvariantCulture);

static bool LerNumero(string texto, out double valor) =>
    double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
