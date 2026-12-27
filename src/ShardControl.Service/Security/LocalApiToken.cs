using System.Security.Cryptography;
using ShardControl.Service.Storage;

namespace ShardControl.Service.Security;

/// <summary>
/// Token che l'interfaccia deve mandare (intestazione X-ShardControl-Token) per usare le API locali.
/// Si rigenera a ogni avvio del servizio e si legge dal file ui-token nella cartella dei dati.
/// L'app nella barra lo aggiunge da sola alle richieste di WebView2; in sviluppo lo aggiunge il proxy di Vite.
/// Il file si scrive solo quando il server ascolta davvero (<see cref="Publish"/>): un secondo avvio che trova
/// la porta occupata non deve sostituire il token del servizio già in esecuzione.
/// </summary>
public sealed class LocalApiToken(DataPaths paths)
{
    public const string HeaderName = "X-ShardControl-Token";

    public string Value { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    /// <summary>Scrive il token nel file ui-token (da chiamare a server avviato).</summary>
    public void Publish()
    {
        var tmp = paths.UiToken + ".tmp";
        File.WriteAllText(tmp, Value);
        File.Move(tmp, paths.UiToken, overwrite: true);
    }

    public bool IsValid(string? candidate) =>
        candidate is not null &&
        CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(candidate), System.Text.Encoding.UTF8.GetBytes(Value));
}

/// <summary>Filtro che protegge gli endpoint /api con il token locale.</summary>
public sealed class LocalTokenFilter(LocalApiToken token) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var header = context.HttpContext.Request.Headers[LocalApiToken.HeaderName].ToString();
        return token.IsValid(header)
            ? next(context)
            : ValueTask.FromResult<object?>(Results.Problem("Token locale mancante o non valido", statusCode: StatusCodes.Status401Unauthorized));
    }
}
