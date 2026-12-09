using M5.Comum;

namespace M5.Gerador.Rede;

public interface IEnviador : IDisposable
{
    void Enviar(PacoteEvento pacote);
}
