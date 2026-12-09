using System.Net;
using System.Net.Sockets;
using M5.Cep;
using M5.Cep.Threads;

if (!LerConfiguracao(args, out var config))
    return;

if (!args.Contains("--console"))
{
    M5.Cep.Tela.App.LogCompleto = args.Contains("--completo");
    M5.Cep.Tela.App.Configuracao = config;
    M5.Cep.Tela.App.Abrir(args);
    return;
}

bool logCompleto = args.Contains("--completo");

var maquina = new MaquinaCep(config, Console.WriteLine, gravarLog: true, logCompleto: logCompleto,
    aoEnviar: Console.WriteLine);

Console.CancelKeyPress += (_, argumentos) =>
{
    argumentos.Cancel = true;
    maquina.Sair();
    Environment.Exit(0);
};

MostrarAjuda();
maquina.Inicializar();

var linhaPorSegundo = new Thread(() =>
{
    RetratoRecepcao? ultimoMostrado = null;
    while (maquina.Estado != EstadoCep.E6Encerrado)
    {
        var retrato = maquina.Retrato;
        if (maquina.Estado == EstadoCep.E4Operando && retrato is not null && !ReferenceEquals(retrato, ultimoMostrado))
        {
            Console.WriteLine(LinhaDoSegundo(retrato));
            ultimoMostrado = retrato;
        }
        Thread.Sleep(100);
    }
})
{ IsBackground = true, Name = "console 5a" };
linhaPorSegundo.Start();

while (maquina.Estado != EstadoCep.E6Encerrado)
{
    string? linha = Console.ReadLine();
    if (linha is null)
    {
        maquina.Sair();
        break;
    }

    switch (linha.Trim().ToLowerInvariant())
    {
        case "":
            break;
        case "iniciar":
            maquina.Iniciar();
            break;
        case "parar":
            maquina.Parar();
            break;
        case "tentar":
            maquina.TentarNovamente();
            break;
        case "status":
            MostrarStatus();
            break;
        case "ajuda":
            MostrarAjuda();
            break;
        case "sair":
            maquina.Sair();
            break;
        default:
            Console.WriteLine($"comando desconhecido: {linha.Trim()} (digite ajuda)");
            break;
    }
}

static bool LerConfiguracao(string[] args, out ConfiguracaoCep config)
{
    config = new ConfiguracaoCep();
    string endereco = config.EnderecoBroadcast;
    int porta = config.PortaModuloTres;

    int posicao = Array.IndexOf(args, "--broadcast");
    if (posicao >= 0)
    {
        if (posicao + 1 >= args.Length || !IPAddress.TryParse(args[posicao + 1], out var ip)
            || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            Console.WriteLine("uso: --broadcast <endereço ipv4>, por exemplo --broadcast 192.168.0.255");
            return false;
        }
        endereco = ip.ToString();
    }

    posicao = Array.IndexOf(args, "--porta-m3");
    if (posicao >= 0 && (posicao + 1 >= args.Length || !int.TryParse(args[posicao + 1], out porta)
                         || porta < 1 || porta > 65_535))
    {
        Console.WriteLine("uso: --porta-m3 <porta de 1 a 65535>, por exemplo --porta-m3 5005");
        return false;
    }

    config = new ConfiguracaoCep { EnderecoBroadcast = endereco, PortaModuloTres = porta };
    return true;
}

string LinhaDoSegundo(RetratoRecepcao retrato)
{
    int totalCasas = retrato.CasasOuvidas + retrato.CasasSemEnergia;
    return $"  {retrato.Instante.TotalSeconds,4:0} s | recebidos {retrato.RecebidosNoSegundo,6:N0}/s" +
           $" | casas {retrato.CasasOuvidas:N0} + {retrato.CasasSemEnergia:N0} sem energia = {totalCasas:N0} de {config.CasasEsperadas:N0}" +
           $" | perdidos {retrato.PerdidosNaJanela:N0} ({config.JanelaPerdidos.TotalSeconds:0} s), {retrato.PerdidosTotal:N0} total" +
           $" | inválidos {retrato.InvalidosTotal:N0}" +
           $" | filas: quedas {retrato.FilaQuedas:N0}, retomadas {retrato.FilaRetomadas:N0}, socket {retrato.BytesNoSocket:N0} bytes" +
           $" | processador {retrato.Processador:0.0}%" +
           $" | alarmes ativos {maquina.Alarmes().Count}" +
           (maquina.RetratoEnvio is { } envio
               ? $" | enviados ao m3: {envio.Mensagens:N0} mensagens, {envio.Partes:N0} partes, {envio.Erros:N0} erros"
               : "");
}

void MostrarStatus()
{
    Console.WriteLine($"estado: {maquina.Estado} | sessão: {maquina.IdSessao} | porta {maquina.PortaRecepcaoAberta}");
    if (maquina.Estado == EstadoCep.E2Erro)
        Console.WriteLine($"erro: {maquina.CausaErro}");
    if (maquina.Retrato is { } retrato)
        Console.WriteLine(LinhaDoSegundo(retrato));

    var latencias = maquina.Latencias();
    Console.WriteLine($"latência dos ALARMEs desde o iniciar: {latencias.Quantidade} alarmes" +
                      (latencias.Quantidade == 0 ? "" : $", máxima {latencias.MaximaMs:0.0} ms, média {latencias.MediaMs:0.0} ms"));

    var alarmes = maquina.Alarmes();
    Console.WriteLine($"alarmes ativos: {alarmes.Count}");
    foreach (var alarme in alarmes)
        Console.WriteLine($"  #{alarme.IdAlarme}: {alarme.CasasAfetadas} afetadas, {alarme.CasasNaListaAtual} sem energia," +
                          $" {alarme.Retomadas} retomadas, {alarme.QtdPacotes} pacotes");
}

void MostrarAjuda()
{
    Console.WriteLine("""
        5a: comandos (digite e aperte enter)
          iniciar    começa a receber (zera os contadores e descarta o que chegou com o 5a parado)
          parar      para de receber e volta para pronto
          tentar     tentar novamente, no estado de erro
          status     estado, sessão e os contadores do último segundo
          ajuda      mostra os comandos
          sair       fecha o programa
        em operação, uma linha por segundo: recebidos/s | casas ouvidas (11 s) + sem energia = total |
        perdidos (10 s e total) | inválidos | tamanho das filas | alarmes ativos | enviados ao m3
        e uma linha ">> enviado" para cada mensagem mandada ao módulo 3
        """);
    Console.WriteLine($"envio ao módulo 3: {config.EnderecoBroadcast}, porta {config.PortaModuloTres}");
}
