using System.Net;
using System.Net.Sockets;
using System.Text;
using M5.Comum;

namespace M5.Ferramentas;

public static class Injetor
{
    private static byte[] Pacote(int idCasa, int codEvento, int numPct, double x = 0, double y = 0)
    {
        var (lat, lon) = Geo.ParaGraus(x, y);
        return new PacoteEvento(idCasa, codEvento, lat, lon, DateTime.UtcNow, numPct).ParaBytes();
    }

    public static List<byte[]> Pacotes(string modo, int quantidade = 7)
    {
        switch (modo)
        {
            case "invalidos":
            {
                string valido = Encoding.UTF8.GetString(Pacote(1, CodEvento.Telemetria, 1));
                var tipos = new[]
                {
                    "isso nao é json",
                    "{}",
                    valido.Replace("\"numPct\":1", "\"numPct\":0"),
                    valido.Replace("\"idCasa\":1", "\"idCasa\":0"),
                    valido.Replace("\"idCasa\":1", "\"idCasa\":300001"),
                    valido.Replace("\"codEvento\":0", "\"codEvento\":9"),
                    valido.Replace(",\"lat\":", ",\"latitude\":"),
                };
                return Enumerable.Range(0, quantidade).Select(i => Encoding.UTF8.GetBytes(tipos[i % tipos.Length])).ToList();
            }

            case "perdidos":
                return new List<byte[]> { Pacote(1, CodEvento.Telemetria, 1), Pacote(1, CodEvento.Telemetria, 5) };

            case "repetidos":
            {
                var pacotes = new List<byte[]>();
                for (int i = 0; i < 60; i++)
                    pacotes.Add(Pacote(i + 1, CodEvento.Queda, 1, (i % 10) * 9, (i / 10) * 9));
                for (int i = 0; i < 5; i++)
                    pacotes.Add(Pacote(i + 1, CodEvento.Queda, 1, (i % 10) * 9, (i / 10) * 9));
                pacotes.Add(Pacote(10, CodEvento.Retomada, 2, 81, 0));
                pacotes.Add(Pacote(10, CodEvento.Retomada, 2, 81, 0));
                return pacotes;
            }

            default:
                return new List<byte[]>();
        }
    }

    public static void Executar(string modo, int quantidade, int porta)
    {
        var pacotes = Pacotes(modo, quantidade);
        if (pacotes.Count == 0)
        {
            Console.WriteLine($"injetor: modo desconhecido: {modo} (use invalidos <n>, perdidos ou repetidos)");
            return;
        }

        using var socket = new UdpClient();
        var destino = new IPEndPoint(IPAddress.Loopback, porta);
        for (int i = 0; i < pacotes.Count; i++)
        {
            if (modo == "repetidos" && i == 60) Thread.Sleep(500);
            socket.Send(pacotes[i], pacotes[i].Length, destino);
        }
        Console.WriteLine($"injetor: {pacotes.Count} pacotes ({modo}) enviados para 127.0.0.1:{porta}");
    }
}
