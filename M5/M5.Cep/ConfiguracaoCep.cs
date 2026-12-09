using M5.Comum;

namespace M5.Cep;

public sealed class ConfiguracaoCep
{
    public int CasasParaAlarme { get; init; } = 50;

    public double RaioVizinhancaMetros { get; init; } = 100;

    public TimeSpan JanelaTempo { get; init; } = TimeSpan.FromSeconds(10);

    public double PorcentagemRetomadas { get; init; } = 90;

    public int MinimoVizinhas { get; init; } = 3;

    public int MaximoCasasPorAlarme { get; init; } = 20_000;

    public int TamanhoLote { get; init; } = 5_000;

    public TimeSpan EsperaT2 { get; init; } = TimeSpan.FromMilliseconds(200);

    public int PortaRecepcao { get; init; } = Portas.Local;

    public int PortaModuloTres { get; init; } = Portas.ModuloTres;

    // com wi-fi e cabo ligados, use o broadcast da rede do switch (ex. 192.168.0.255)
    public string EnderecoBroadcast { get; init; } = "255.255.255.255";

    public int BufferRecepcaoBytes { get; init; } = 4 * 1024 * 1024;

    public TimeSpan IntervaloAtualizacao { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan PeriodoEstado { get; init; } = TimeSpan.FromSeconds(10);

    public int TamanhoMaximoParteBytes { get; init; } = 1_200;

    public int PartesPorSegundo { get; init; } = 2_000;

    public int RajadaPartes { get; init; } = 100;

    public TimeSpan EsperaMaximaT4 { get; init; } = TimeSpan.FromSeconds(2);

    public int CasasEsperadas { get; init; } = 300_000;

    public TimeSpan JanelaConferencia { get; init; } = TimeSpan.FromSeconds(11);

    public TimeSpan JanelaPerdidos { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan DuracaoJanelaHistorico { get; init; } = TimeSpan.FromSeconds(10);

    public int JanelasHistorico { get; init; } = 60;
}
