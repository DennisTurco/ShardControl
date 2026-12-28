using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ShardControl.Contracts;

namespace ShardControl.Service.Storage;

/// <summary>Collegamento del PC a Shard, salvato dopo l'attivazione.</summary>
public sealed record DeviceState(
    string DeviceId,
    string ProtectedToken,
    string CustomerName,
    Tier Tier,
    PlanSource PlanSource,
    DateTimeOffset? PlanUntil,
    DateTimeOffset? LastSync,
    DateOnly? WarrantyUntil = null,
    string? WarrantyProvider = null);

/// <summary>Protegge il token del PC. Su Windows usa DPAPI (legato alla macchina).</summary>
public interface ISecretProtector
{
    string Protect(string secret);
    string Unprotect(string protectedSecret);
}

public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = "ShardControl.DeviceToken"u8.ToArray();

    public string Protect(string secret)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.LocalMachine));
    }

    public string Unprotect(string protectedSecret)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedSecret), Entropy, DataProtectionScope.LocalMachine));
    }
}

/// <summary>Solo per lo sviluppo fuori da Windows: il token NON è cifrato.</summary>
public sealed class DevelopmentSecretProtector : ISecretProtector
{
    public string Protect(string secret) => "dev:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(secret));
    public string Unprotect(string protectedSecret) =>
        Encoding.UTF8.GetString(Convert.FromBase64String(protectedSecret.StartsWith("dev:") ? protectedSecret[4..] : protectedSecret));
}

/// <summary>Legge e scrive lo stato del collegamento a Shard (device.json).</summary>
public sealed class DeviceStateStore(DataPaths paths, ISecretProtector protector, JsonSerializerOptions json)
{
    private readonly Lock gate = new();

    public DeviceState? Load()
    {
        lock (gate)
        {
            if (!File.Exists(paths.DeviceState)) return null;
            return JsonSerializer.Deserialize<DeviceState>(File.ReadAllText(paths.DeviceState), json);
        }
    }

    public void Save(DeviceState state)
    {
        lock (gate)
        {
            var tmp = paths.DeviceState + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(state, json));
            File.Move(tmp, paths.DeviceState, overwrite: true);
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            if (File.Exists(paths.DeviceState)) File.Delete(paths.DeviceState);
        }
    }

    public string ProtectToken(string token) => protector.Protect(token);
    public string Token(DeviceState state) => protector.Unprotect(state.ProtectedToken);
}
