using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.Sunat;

/// <summary>
/// Pool acotado de contextos Chromium con reciclaje periódico para evitar fugas de RAM (OOM)
/// y soporte Sticky Proxy ISP Perú por RUC.
/// </summary>
public sealed class PlaywrightBrowserPool : IAsyncDisposable
{
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36";
    private const int RecycleAfterContexts = 40;

    private readonly SemaphoreSlim _slotSemaphore;
    private readonly SemaphoreSlim _browserInitLock = new(1, 1);
    private readonly bool _headless;
    private readonly IStickyProxyResolver _proxyResolver;
    private readonly ILogger<PlaywrightBrowserPool> _logger;

    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private int _contextsServed;

    public PlaywrightBrowserPool(
        IConfiguration configuration,
        IStickyProxyResolver proxyResolver,
        ILogger<PlaywrightBrowserPool> logger)
    {
        _proxyResolver = proxyResolver;
        _logger = logger;
        var maxConcurrent = int.TryParse(configuration["Sunat:MaxConcurrentBrowsers"], out var max) ? max : 3;
        _slotSemaphore = new SemaphoreSlim(Math.Clamp(maxConcurrent, 1, 8));
        _headless = !bool.TryParse(configuration["Sunat:Headless"], out var hl) || hl;
    }

    public Task<T> ExecuteWithContextAsync<T>(Func<IBrowserContext, Task<T>> action, CancellationToken ct = default)
        => ExecuteWithContextAsync(action, stickyRuc: null, ct);

    public async Task<T> ExecuteWithContextAsync<T>(Func<IBrowserContext, Task<T>> action, string? stickyRuc, CancellationToken ct = default)
    {
        await _slotSemaphore.WaitAsync(ct);
        IBrowserContext? context = null;
        try
        {
            var browser = await EnsureBrowserAsync(ct);
            var resolvedProxy = _proxyResolver.ResolveForRuc(stickyRuc);
            Proxy? pwProxy = resolvedProxy is null
                ? null
                : new Proxy
                {
                    Server = resolvedProxy.Server,
                    Username = resolvedProxy.Username,
                    Password = resolvedProxy.Password
                };

            context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                UserAgent = UserAgent,
                ViewportSize = new ViewportSize { Width = 1366, Height = 768 },
                Locale = "es-PE",
                TimezoneId = "America/Lima",
                BypassCSP = true,
                IgnoreHTTPSErrors = true,
                Proxy = pwProxy
            });

            return await action(context);
        }
        finally
        {
            if (context is not null)
            {
                try { await context.CloseAsync(); } catch { /* ignore cleanup error */ }
            }
            _slotSemaphore.Release();
        }
    }

    private async Task<IBrowser> EnsureBrowserAsync(CancellationToken ct)
    {
        await _browserInitLock.WaitAsync(ct);
        try
        {
            if (_browser is not null && _browser.IsConnected && _contextsServed < RecycleAfterContexts)
            {
                _contextsServed++;
                return _browser;
            }

            if (_browser is not null)
            {
                _logger.LogInformation("Reciclando instancia Chromium del PlaywrightBrowserPool tras {Count} contextos.", _contextsServed);
                try { await _browser.CloseAsync(); } catch { /* ignore */ }
                _browser = null;
            }

            _playwright ??= await Playwright.CreateAsync();
            _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = _headless,
                Args =
                [
                    "--disable-blink-features=AutomationControlled",
                    "--no-sandbox",
                    "--disable-setuid-sandbox",
                    "--disable-dev-shm-usage",
                    "--disable-gpu"
                ]
            });

            _contextsServed = 1;
            return _browser;
        }
        finally
        {
            _browserInitLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_browser is not null)
        {
            try { await _browser.CloseAsync(); } catch { /* ignore */ }
        }
        _playwright?.Dispose();
        _slotSemaphore.Dispose();
        _browserInitLock.Dispose();
    }
}
