using M5.Comum;
using M5.Ferramentas;

string ferramenta = args.Length > 0 ? args[0].ToLowerInvariant() : "";

switch (ferramenta)
{
    case "capturador":
        var parar = new CancellationTokenSource();
        Console.CancelKeyPress += (_, argumentos) => { argumentos.Cancel = true; parar.Cancel(); };
        int posicao = Array.IndexOf(args, "--porta");
        int porta = posicao >= 0 && posicao + 1 < args.Length && int.TryParse(args[posicao + 1], out var lida)
            ? lida : Portas.ModuloTres;
        var escuta = new Thread(() => Capturador.Executar(porta,
            perderAlarme: args.Contains("--perder-alarme"), perderFim: args.Contains("--perder-fim"), parar.Token));
        escuta.Start();
        Console.ReadLine();
        parar.Cancel();
        escuta.Join();
        break;

    case "injetor":
        string modo = args.Length > 1 ? args[1].ToLowerInvariant() : "";
        int quantidade = args.Length > 2 && int.TryParse(args[2], out var lido) ? lido : 7;
        Injetor.Executar(modo, quantidade, Portas.Local);
        break;

    default:
        Console.WriteLine("""
            uso:
              dotnet run --project M5.Ferramentas -- capturador [--perder-alarme] [--perder-fim] [--porta 5005]
              dotnet run --project M5.Ferramentas -- injetor invalidos <n> | perdidos | repetidos
            """);
        break;
}
