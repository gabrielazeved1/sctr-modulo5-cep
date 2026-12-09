using System.Text;

namespace M5.Comum;

public sealed class RegistroLog : IDisposable
{
    private readonly StreamWriter _escritor;
    private readonly object _trava = new();

    public string Caminho { get; }

    public RegistroLog(string nome, string pasta = "logs", int manterUltimos = 10, string extensao = "log")
    {
        Directory.CreateDirectory(pasta);
        Caminho = Path.Combine(pasta, $"{nome}_{DateTime.Now:yyyyMMdd_HHmmss}.{extensao}");

        _escritor = new StreamWriter(Caminho, append: false, new UTF8Encoding(false), bufferSize: 64 * 1024);

        ApagarAntigos(pasta, nome, manterUltimos, extensao);
    }

    private static void ApagarAntigos(string pasta, string nome, int manterUltimos, string extensao)
    {
        var antigos = Directory.GetFiles(pasta, $"{nome}_*.{extensao}")
            .OrderByDescending(caminho => caminho)
            .Skip(manterUltimos);

        foreach (var caminho in antigos)
        {
            try
            {
                File.Delete(caminho);
            }
            catch (IOException)
            {
            }
        }
    }

    public void Escrever(string linha)
    {
        lock (_trava)
            _escritor.WriteLine(linha);
    }

    public void Descarregar()
    {
        lock (_trava)
            _escritor.Flush();
    }

    public void Dispose()
    {
        lock (_trava)
            _escritor.Dispose();
    }
}
