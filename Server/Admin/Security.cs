using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;

namespace Tide.Admin;

internal sealed class AdminOptions(IConfiguration config)
{
    internal bool Local { get; } = config["TIDE_LOCAL"] == "1";
    internal bool Test { get; } = config["TIDE_TEST"] == "1";
    internal string WebRoot { get; } = Path.GetFullPath(config["TIDE_WEB_ROOT"] ??
        Path.Combine(AppContext.BaseDirectory, "AdminWeb"));
    private string KeyFile => config["TIDE_ADMIN_KEY_FILE"] ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TideWorks", "admin.key");
    private string SetupFile => config["TIDE_ADMIN_BOOTSTRAP_FILE"] ?? KeyFile + ".bootstrap";
    internal string? BootstrapDigest { get; private set; }
    private byte[] _key = [];

    internal void Initialize(bool fresh)
    {
        string? key = config["TIDE_ADMIN_KEY"];
        if (string.IsNullOrWhiteSpace(key))
        {
            if (!Local && string.IsNullOrWhiteSpace(config["TIDE_ADMIN_KEY_FILE"]))
                throw new InvalidOperationException("生产环境须配置独立的 TIDE_ADMIN_KEY 或 TIDE_ADMIN_KEY_FILE。");
            key = ReadOrGenerate(KeyFile, fresh && Local);
        }
        _key = Convert.FromBase64String(key);
        if (_key.Length != 32) throw new InvalidOperationException("TIDE_ADMIN_KEY 必须为 32 字节随机值的 Base64。");
        if (!fresh) return;
        string? setup = config["TIDE_ADMIN_BOOTSTRAP"];
        if (string.IsNullOrWhiteSpace(setup))
        {
            if (!Local && string.IsNullOrWhiteSpace(config["TIDE_ADMIN_BOOTSTRAP_FILE"]))
                throw new InvalidOperationException("新环境须配置一次性 TIDE_ADMIN_BOOTSTRAP 或 TIDE_ADMIN_BOOTSTRAP_FILE。");
            setup = ReadOrGenerate(SetupFile, Local);
        }
        if (setup.Length < 32 || setup == key)
            throw new InvalidOperationException("初始化凭证过短或与加密密钥重复。");
        BootstrapDigest = Secure.Hash(setup);
    }

    private static string ReadOrGenerate(string file, bool generate)
    {
        var path = Path.GetFullPath(file);
        if (!File.Exists(path) && generate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var stream = File.Open(path, options);
            stream.Write(Encoding.ASCII.GetBytes(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
        }
        return File.ReadAllText(path).Trim();
    }

    internal bool Allow(HttpContext c)
    {
        if (!Local) return c.Request.IsHttps;
        IPAddress? ip = c.Connection.RemoteIpAddress;
        if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
        string host = c.Request.Host.Host;
        return ip != null && IPAddress.IsLoopback(ip) &&
            (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host is "127.0.0.1" or "[::1]" or "::1");
    }

    // Bind the OTP envelope to the administrator; enrollment tickets have their own purpose.
    internal byte[] Seal(ReadOnlySpan<byte> clear, string purpose)
    {
        byte[] result = new byte[12 + 16 + clear.Length];
        RandomNumberGenerator.Fill(result.AsSpan(0, 12));
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(result.AsSpan(0, 12), clear, result.AsSpan(28), result.AsSpan(12, 16), Encoding.UTF8.GetBytes(purpose));
        return result;
    }

    internal byte[] Open(ReadOnlySpan<byte> sealedBytes, string purpose)
    {
        if (sealedBytes.Length < 28) throw new CryptographicException();
        byte[] result = new byte[sealedBytes.Length - 28];
        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(sealedBytes[..12], sealedBytes[28..], sealedBytes.Slice(12, 16), result, Encoding.UTF8.GetBytes(purpose));
        return result;
    }
}

internal static partial class Secure
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 12 };
    internal static string Format(object? o) => JsonSerializer.Serialize(o, Json);
    internal static T Parse<T>(string s) => JsonSerializer.Deserialize<T>(s, Json) ?? throw new JsonException();
    internal static string Token() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    internal static bool Equal(string? a, string? b) => a != null && b != null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
    [GeneratedRegex(@"\A[a-z][a-z0-9_.-]{2,31}\z", RegexOptions.CultureInvariant)]
    internal static partial Regex Name();
    [GeneratedRegex(@"\A[0-9]{6}\z")]
    internal static partial Regex Code();
    [GeneratedRegex(@"\A(0|[1-9]\d{0,3})\.(0|[1-9]\d{0,3})\.(0|[1-9]\d{0,3})\z", RegexOptions.CultureInvariant)]
    internal static partial Regex Version();

    internal static string HashPassword(string password, string? stored = null)
    {
        byte[] salt = stored != null ? Convert.FromBase64String(stored.Split('.')[0]) : RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 600_000, HashAlgorithmName.SHA256, 32);
        return Convert.ToBase64String(salt) + "." + Convert.ToBase64String(hash);
    }

    internal static string Base32(byte[] data)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        int bits = 0, buffer = 0;
        var result = new StringBuilder();
        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                result.Append(alphabet[(buffer >> bits) & 31]);
            }
        }
        if (bits > 0) result.Append(alphabet[(buffer << (5 - bits)) & 31]);
        return result.ToString();
    }

    // RFC 6238. Counter commits use a guarded UPDATE to reject concurrent reuse.
    internal static long Totp(byte[] key, string code)
    {
        if (!Code().IsMatch(code)) return -1;
        long slot = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        Span<byte> time = stackalloc byte[8];
        for (long step = slot - 1; step <= slot + 1; step++)
        {
            BinaryPrimitives.WriteInt64BigEndian(time, step);
            var mac = HMACSHA1.HashData(key, time);
            int n = BinaryPrimitives.ReadInt32BigEndian(mac.AsSpan(mac[^1] & 15)) & int.MaxValue;
            if (Equal((n % 1_000_000).ToString("D6", CultureInfo.InvariantCulture), code)) return step;
        }
        return -1;
    }
}

internal sealed record Actor(string Name, string Role, string Digest, DateTimeOffset ExpiresAt)
{
    internal object Public => new { Name, Role, ExpiresAt };
    internal bool Can(string action)
    {
        if (Role == "root") return true;
        return action switch
        {
            "overview" or "trend" or "nodes" or "rooms" or "policy" or "platform" => true,
            "players" or "platformUsers" or "standings" => Role is "reader" or "support",
            "player" => Role == "support",
            "replay" => Role is "support" or "engineer",
            AdminActions.Drain or AdminActions.Resume or AdminActions.Capacity or AdminActions.Abort => Role == "engineer",
            AdminActions.Dissolve => Role is "support" or "engineer",
            AdminActions.Kick or AdminActions.Ban or AdminActions.Unban or AdminActions.Notify or AdminActions.Reply => Role == "support",
            "policy.publish" or "policy.rollback" => Role == "operator",
            "platformHistory" or "platform.publish" or "platform.rollback" => Role == "operator",
            _ => false
        };
    }
}
