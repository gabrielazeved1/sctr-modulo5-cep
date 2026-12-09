using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using M5.Comum;

namespace M5.Ferramentas;

public sealed record AlarmeNoMapa(int IdAlarme, int Casas, long NumMsg);

public sealed class EstadoCapturador
{
    private sealed class Montagem
    {
        public required string Tipo;
        public required int TotalPartes;
        public required DateTime PrimeiraParte;
        public readonly Dictionary<int, byte[]> Partes = new();
    }

    private readonly bool _perderAlarme;
    private readonly bool _perderFim;
    private readonly TimeSpan _prazoMontagem;
    private readonly Dictionary<long, Montagem> _montagens = new();
    private readonly SortedDictionary<int, AlarmeNoMapa> _mapa = new();
    private readonly HashSet<int> _encerrados = new();
    private long? _numMsgPerdido;
    private bool _alarmePerdido, _fimPerdido;

    public string Sessao { get; private set; } = "";

    public IReadOnlyList<AlarmeNoMapa> Mapa => _mapa.Values.ToList();

    public EstadoCapturador(bool perderAlarme, bool perderFim, TimeSpan prazoMontagem)
    {
        _perderAlarme = perderAlarme;
        _perderFim = perderFim;
        _prazoMontagem = prazoMontagem;
    }

    public List<string> Receber(byte[] dados, DateTime agora)
    {
        var linhas = new List<string>();
        DescartarIncompletas(agora, linhas);

        string tipo;
        long numMsg;
        int parte, totalPartes;
        try
        {
            using var documento = JsonDocument.Parse(dados);
            var raiz = documento.RootElement;
            tipo = raiz.GetProperty("tipo").GetString() ?? "?";
            numMsg = raiz.GetProperty("numMsg").GetInt64();
            parte = raiz.GetProperty("parte").GetInt32();
            totalPartes = raiz.GetProperty("totalPartes").GetInt32();
        }
        catch (Exception erro) when (erro is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            linhas.Add("   (parte ignorada: json sem os campos combinados)");
            return linhas;
        }

        if (_numMsgPerdido == numMsg) return linhas;
        if ((_perderAlarme && !_alarmePerdido && tipo == TipoM3.Alarme) || (_perderFim && !_fimPerdido && tipo == TipoM3.Fim))
        {
            if (tipo == TipoM3.Alarme) _alarmePerdido = true; else _fimPerdido = true;
            _numMsgPerdido = numMsg;
            linhas.Add($"   XX perdido de propósito: {tipo} (numMsg {numMsg})");
            return linhas;
        }

        if (!_montagens.TryGetValue(numMsg, out var montagem))
            _montagens[numMsg] = montagem = new Montagem { Tipo = tipo, TotalPartes = totalPartes, PrimeiraParte = agora };
        montagem.Partes[parte] = dados;
        if (montagem.Partes.Count < montagem.TotalPartes)
            return linhas;

        _montagens.Remove(numMsg);
        linhas.AddRange(Aplicar(montagem));
        return linhas;
    }

    private void DescartarIncompletas(DateTime agora, List<string> linhas)
    {
        foreach (var (numMsg, montagem) in _montagens.ToList())
            if (agora - montagem.PrimeiraParte > _prazoMontagem)
            {
                _montagens.Remove(numMsg);
                linhas.Add($"   (descartada incompleta: {montagem.Tipo} numMsg {numMsg}, {montagem.Partes.Count} de {montagem.TotalPartes} partes)");
            }
    }

    private List<string> Aplicar(Montagem montagem)
    {
        var linhas = new List<string>();
        var primeira = montagem.Partes[1];
        string idSessao;
        using (var documento = JsonDocument.Parse(primeira))
            idSessao = documento.RootElement.GetProperty("idSessao").GetString() ?? "";

        if (idSessao != Sessao)
        {
            if (Sessao.Length > 0) linhas.Add($"   sessão nova ({idSessao}): {_mapa.Count} alarme(s) da sessão antiga apagados");
            _mapa.Clear();
            _encerrados.Clear();
            Sessao = idSessao;
        }

        switch (montagem.Tipo)
        {
            case TipoM3.Alarme:
            case TipoM3.Atualizacao:
                var partes = montagem.Partes.OrderBy(p => p.Key).Select(p => MensagensM3.Ler<MensagemAlarmeM3>(p.Value)!).ToList();
                var base0 = partes[0];
                int casas = partes.Sum(p => p.Casas.Length);
                if (_encerrados.Contains(base0.IdAlarme))
                    linhas.Add($"<< {montagem.Tipo} #{base0.IdAlarme} ignorada: o alarme já foi encerrado");
                else if (_mapa.TryGetValue(base0.IdAlarme, out var atual) && atual.NumMsg > base0.NumMsg)
                    linhas.Add($"<< {montagem.Tipo} #{base0.IdAlarme} ignorada: numMsg {base0.NumMsg} é mais antigo que {atual.NumMsg}");
                else
                {
                    _mapa[base0.IdAlarme] = new AlarmeNoMapa(base0.IdAlarme, casas, base0.NumMsg);
                    linhas.Add($"<< {montagem.Tipo} #{base0.IdAlarme} (regra {base0.Regra}, codEvento {base0.CodEvento}): " +
                               $"{casas} casas, {partes.Count} parte(s), raio {base0.RaioM} m | numMsg {base0.NumMsg}");
                }
                break;

            case TipoM3.Fim:
                var fim = MensagensM3.Ler<MensagemFimM3>(primeira)!;
                _mapa.Remove(fim.IdAlarme);
                _encerrados.Add(fim.IdAlarme);
                linhas.Add($"<< FIM #{fim.IdAlarme} (regra {fim.Regra}) | numMsg {fim.NumMsg}");
                break;

            case TipoM3.Sessao:
                var sessao = MensagensM3.Ler<MensagemSessaoM3>(primeira)!;
                var sumidos = _mapa.Keys.Where(id => !sessao.IdsAlarmesAtivos.Contains(id)).ToList();
                foreach (int id in sumidos) { _mapa.Remove(id); _encerrados.Add(id); }
                linhas.Add($"<< SESSAO_CEP: ativos [{string.Join(", ", sessao.IdsAlarmesAtivos)}]" +
                           (sumidos.Count > 0 ? $" → apagados do mapa: [{string.Join(", ", sumidos)}]" : ""));
                break;

            case TipoM3.InicioSessao:
                linhas.Add($"<< INICIO_SESSAO ({idSessao})");
                break;
        }
        return linhas;
    }
}

public static class Capturador
{
    public static void Executar(int porta, bool perderAlarme, bool perderFim, CancellationToken parar)
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Any, porta));
        socket.Client.ReceiveTimeout = 200;
        using var arquivo = new RegistroLog("capturador", extensao: "jsonl");
        var estado = new EstadoCapturador(perderAlarme, perderFim, TimeSpan.FromSeconds(1));
        var origem = new IPEndPoint(IPAddress.Any, 0);

        Console.WriteLine($"capturador: escutando a porta {porta}; arquivo em {arquivo.Caminho}" +
                          (perderAlarme ? "; vai perder o 1º ALARME" : "") + (perderFim ? "; vai perder o 1º FIM" : ""));

        while (!parar.IsCancellationRequested)
        {
            byte[] dados;
            try { dados = socket.Receive(ref origem); }
            catch (SocketException erro) when (erro.SocketErrorCode == SocketError.TimedOut) { continue; }

            string json = Encoding.UTF8.GetString(dados);
            arquivo.Escrever($"{{\"chegada\":\"{DateTime.Now:O}\",\"mensagem\":{json}}}");
            arquivo.Descarregar();

            var linhas = estado.Receber(dados, DateTime.UtcNow);
            foreach (string linha in linhas) Console.WriteLine(linha);
            if (linhas.Any(linha => linha.StartsWith("<<")))
                Console.WriteLine("   mapa: " + (estado.Mapa.Count == 0 ? "vazio" :
                    string.Join(" | ", estado.Mapa.Select(alarme => $"#{alarme.IdAlarme}: {alarme.Casas} casas"))));
        }
    }
}
