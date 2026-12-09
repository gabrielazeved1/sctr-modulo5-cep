using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace M5.Cep.Tela;

public partial class App : Application
{
    public static bool LogCompleto { get; set; }

    public static ConfiguracaoCep Configuracao { get; set; } = new();

    public static void Abrir(string[] args) =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new JanelaCep(Configuracao, LogCompleto);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
