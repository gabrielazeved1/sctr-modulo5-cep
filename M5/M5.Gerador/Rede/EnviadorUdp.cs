using System.Net;
using System.Net.Sockets;
using M5.Comum;

namespace M5.Gerador.Rede;

public sealed class EnviadorUdp : IEnviador
{
    private readonly UdpClient _socket;
    private readonly IPEndPoint _destino;

    public EnviadorUdp(int portaDestino)
    {
        _socket = new UdpClient();
        _destino = new IPEndPoint(IPAddress.Loopback, portaDestino);
    }

    public void Enviar(PacoteEvento pacote)
    {
        byte[] bytes = pacote.ParaBytes();
        _socket.Send(bytes, bytes.Length, _destino);
    }

    public void Dispose() => _socket.Dispose();
}
