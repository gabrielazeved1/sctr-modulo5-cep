using System.Collections.Concurrent;
using System.Net.Sockets;
using M5.Comum;
using M5.Gerador.Rede;

namespace M5.Testes.Falsos;

public sealed class EnviadorFalso : IEnviador
{
    public ConcurrentQueue<PacoteEvento> Pacotes { get; }

    public bool Falhar { get; set; }

    public int VezesFechado { get; private set; }

    public EnviadorFalso(ConcurrentQueue<PacoteEvento>? pacotes = null) =>
        Pacotes = pacotes ?? new ConcurrentQueue<PacoteEvento>();

    public void Enviar(PacoteEvento pacote)
    {
        if (Falhar)
            throw new SocketException((int)SocketError.NetworkDown);
        Pacotes.Enqueue(pacote);
    }

    public void Dispose() => VezesFechado++;
}
