using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.Sunat;

/// <summary>
/// Resuelve de forma determinística (Sticky Session por RUC) un proxy ISP Perú del pool configurado.
/// Soporta:
///   - Sunat:ProxyPool (lista separada por comas o array en appsettings/env, p.ej. "http://user:pass@ip1:port,http://user:pass@ip2:port")
///   - Sunat:ProxyServer + Sunat:ProxyUsername + Sunat:ProxyPassword (proxy único de respaldo)
/// Garantiza que cada RUC salga siempre por la misma IP residencial/ISP tanto en Playwright como en SocketsHttpHandler.
/// </summary>
public sealed class StickyProxyResolver : IStickyProxyResolver
{
    private readonly List<ResolvedProxyConfig> _pool = [];

    public StickyProxyResolver(IConfiguration configuration)
    {
        var defaultUser = configuration["Sunat:ProxyUsername"];
        var defaultPass = configuration["Sunat:ProxyPassword"];

        var entries = new List<string>();
        var sectionItems = configuration.GetSection("Sunat:ProxyPool").Get<string[]>();
        if (sectionItems is { Length: > 0 })
        {
            entries.AddRange(sectionItems);
        }
        else
        {
            var rawCsv = configuration["Sunat:ProxyPool"];
            if (!string.IsNullOrWhiteSpace(rawCsv))
            {
                entries.AddRange(rawCsv.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }

        if (entries.Count == 0)
        {
            var single = configuration["Sunat:ProxyServer"];
            if (!string.IsNullOrWhiteSpace(single))
                entries.Add(single.Trim());
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var parsed = ParseProxyEntry(entries[i], defaultUser, defaultPass, i);
            if (parsed is not null)
                _pool.Add(parsed);
        }
    }

    public int PoolSize => _pool.Count;

    public ResolvedProxyConfig? ResolveForRuc(string? ruc)
    {
        if (_pool.Count == 0) return null;
        if (_pool.Count == 1 || string.IsNullOrWhiteSpace(ruc)) return _pool[0];

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(ruc.Trim()));
        var bucket = BitConverter.ToUInt32(hash, 0) % (uint)_pool.Count;
        return _pool[(int)bucket];
    }

    private static ResolvedProxyConfig? ParseProxyEntry(string raw, string? fallbackUser, string? fallbackPass, int slot)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        if (!trimmed.Contains("://", StringComparison.Ordinal))
            trimmed = $"http://{trimmed}";

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return null;

        var server = $"{uri.Scheme}://{uri.Host}{(uri.IsDefaultPort ? string.Empty : $":{uri.Port}")}";
        string? user = fallbackUser;
        string? pass = fallbackPass;

        if (!string.IsNullOrWhiteSpace(uri.UserInfo))
        {
            var parts = uri.UserInfo.Split(':', 2);
            user = Uri.UnescapeDataString(parts[0]);
            pass = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;
        }

        return new ResolvedProxyConfig(server, user, pass, slot);
    }
}
