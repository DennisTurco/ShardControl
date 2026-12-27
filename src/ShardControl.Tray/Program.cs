namespace ShardControl.Tray;

/// <summary>
/// App nella barra di Windows: icona con lo stato del PC e finestra con l'interfaccia (WebView2).
/// Gira nella sessione dell'utente; i controlli li fa il servizio Windows "ShardControl".
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // una sola istanza per utente
        using var mutex = new Mutex(true, @"Local\ShardControl.Tray", out var first);
        if (!first)
        {
            ShowExistingWindow();
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext(startHidden: args.Contains("--minimized")));
    }

    private static void ShowExistingWindow()
    {
        // segnala all'istanza già aperta di mostrarsi
        using var evt = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ShardControl.Tray.Show");
        evt.Set();
    }
}
