using M5.Comum;

namespace M5.Gerador;

public sealed class ConfiguracaoGerador
{
    public int QuantidadeCasas { get; init; } = 300_000;

    public int SementeCadastro { get; init; } = 5;

    public double LadoGradeMetros { get; init; } = 100;

    public int ThreadsTelemetria { get; init; } = 4;

    public TimeSpan PeriodoTelemetria { get; init; } = TimeSpan.FromSeconds(10);

    public double RaioPadraoMetros { get; init; } = 100;

    public int MaximoCasasPorEvento { get; init; } = 20_000;

    public int MaximoEventosAtivos { get; init; } = 50;

    public bool RuasNoMiniMapa { get; init; } = true;

    public int ZoomRuas { get; init; } = 14;

    public string PastaRuas { get; init; } = "mapa";

    public int EventosAleatorios { get; init; } = 20;

    public TimeSpan IntervaloAleatorio { get; init; } = TimeSpan.FromSeconds(1);

    public int QuedasIsoladas { get; init; } = 0;

    public int PortaDestino { get; init; } = Portas.Local;

    public int DescartarCadaPacotes { get; init; } = 0;

    public int DescartarCadaRetomadas { get; init; } = 0;
}
