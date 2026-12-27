using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ShardControl.Tray;

/// <summary>
/// Finestra con l'interfaccia di Shard Control, servita dal servizio locale e mostrata in WebView2.
/// Il token locale viene aggiunto qui a ogni richiesta /api: la pagina non lo vede mai.
/// </summary>
internal sealed class MainWindow : Form
{
    /// <summary>Indirizzi di Windows che la pagina può chiedere di aprire. Nient'altro.</summary>
    private static readonly HashSet<string> AllowedUris = new(StringComparer.OrdinalIgnoreCase)
    {
        "ms-settings:windowsupdate",
        "ms-settings:storagesense",
    };

    private readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };

    public MainWindow()
    {
        Text = "Shard Control";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Width = 1280;
        Height = 860;
        MinimumSize = new Size(960, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.Black;
        Controls.Add(web);
        Load += async (_, _) => await InitAsync();
    }

    private async Task InitAsync()
    {
        // i dati di WebView2 vanno nel profilo dell'utente, non nella cartella del programma
        var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Shard", "ShardControl", "WebView2");
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userData);
            await web.EnsureCoreWebView2Async(env);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(this,
                "Per mostrare Shard Control serve Microsoft Edge WebView2, che di solito è già installato in Windows. Chiedi assistenza a Shard.",
                "Shard Control", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Hide();
            return;
        }

        var core = web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;

        core.AddWebResourceRequestedFilter($"{ServiceConnection.BaseUri}api/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            var token = ServiceConnection.ReadToken();
            if (token is not null) e.Request.Headers.SetHeader(ServiceConnection.TokenHeader, token);
        };

        // la pagina resta sul servizio locale: ogni altro indirizzo si apre nel browser predefinito
        core.NavigationStarting += (_, e) =>
        {
            if (!e.Uri.StartsWith(ServiceConnection.BaseUri.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                e.Cancel = true;
                if (e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) OpenExternal(e.Uri);
            }
        };
        core.NewWindowRequested += (_, e) => { e.Handled = true; if (e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) OpenExternal(e.Uri); };
        core.WebMessageReceived += (_, e) => HandleMessage(e.WebMessageAsJson);

        web.Source = ServiceConnection.BaseUri;
    }

    private static void HandleMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("type", out var type) && type.GetString() == "open-uri" &&
                root.TryGetProperty("uri", out var uri) && uri.GetString() is { } value && AllowedUris.Contains(value))
            {
                OpenExternal(value);
            }
        }
        catch (JsonException)
        {
            // messaggio non riconosciuto: ignorato
        }
    }

    private static void OpenExternal(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // chiudere la finestra non chiude l'app: resta l'icona nella barra
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }
}
