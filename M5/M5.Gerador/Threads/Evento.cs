using System.Net.Sockets;
using M5.Comum;
using M5.Gerador.Logica;
using M5.Gerador.Rede;

namespace M5.Gerador.Threads;

public enum EstadoEvento
{
    V1Criando,
    V2Ativo,
    V3Apagando,
    V4Apagado,
}

public sealed class Evento
{
    private readonly Cadastro _cadastro;
    private readonly ContagemEventos _contagem;
    private readonly Func<IEnviador> _criarEnviador;
    private readonly Action<Evento> _aoTerminar;
    private readonly Action<Exception> _aoFalhar;
    private readonly Thread _thread;

    // fica ligado depois do Set, assim um apagar durante o V1 nao se perde
    private readonly ManualResetEventSlim _pedidoApagar = new(false);

    private volatile bool _cancelado;
    private volatile EstadoEvento _estado = EstadoEvento.V1Criando;

    public int Numero { get; }

    public PedidoEvento Pedido { get; }

    public int[] Casas { get; }

    public int CasasNoRaio { get; }

    public EstadoEvento Estado => _estado;

    public Evento(int numero, PedidoEvento pedido, int[] casas, int casasNoRaio,
        Cadastro cadastro, ContagemEventos contagem, Func<IEnviador> criarEnviador,
        Action<Evento> aoTerminar, Action<Exception> aoFalhar)
    {
        Numero = numero;
        Pedido = pedido;
        Casas = casas;
        CasasNoRaio = casasNoRaio;
        _cadastro = cadastro;
        _contagem = contagem;
        _criarEnviador = criarEnviador;
        _aoTerminar = aoTerminar;
        _aoFalhar = aoFalhar;

        _thread = new Thread(Executar) { IsBackground = true, Name = $"evento {numero}" };
    }

    public void Iniciar() => _thread.Start();

    public void PedirApagar() => _pedidoApagar.Set();

    public void Cancelar()
    {
        _cancelado = true;
        _pedidoApagar.Set();
    }

    public void EsperarTerminar() => _thread.Join();

    public string DescricaoCasas() => Pedido.Modo switch
    {
        ModoCasas.Todas => $"todas: {Casas.Length} casas",
        ModoCasas.Sorteadas => $"sorteadas: {Casas.Length} de {CasasNoRaio} casas no raio",
        _ => $"vizinhas: {Casas.Length} de {CasasNoRaio} casas no raio",
    };

    private void Executar()
    {
        try
        {
            using IEnviador enviador = _criarEnviador();

            foreach (int idCasa in Casas)
            {
                if (_cancelado) return;
                _contagem.Entrar(idCasa, numPct =>
                    enviador.Enviar(_cadastro.CriarPacote(idCasa, CodEvento.Queda, numPct)));
            }

            _estado = EstadoEvento.V2Ativo;
            _pedidoApagar.Wait();
            if (_cancelado) return;

            _estado = EstadoEvento.V3Apagando;
            foreach (int idCasa in Casas)
            {
                _contagem.Sair(idCasa, numPct =>
                    enviador.Enviar(_cadastro.CriarPacote(idCasa, CodEvento.Retomada, numPct)));
            }
        }
        catch (SocketException erro)
        {
            _aoFalhar(erro);
        }
        finally
        {
            _estado = EstadoEvento.V4Apagado;
            _aoTerminar(this);
        }
    }
}
