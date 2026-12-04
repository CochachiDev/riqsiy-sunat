using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using RiqsiySunat.Application.Common.Interfaces;

namespace RiqsiySunat.Infrastructure.Sunat;

public sealed record SunatDomInputField(
    string Value,
    string Id,
    string Name,
    string Placeholder,
    string Label);

public sealed record SunatFrameSnapshot(
    IReadOnlyList<SunatDomInputField> Inputs,
    IReadOnlyList<string> CheckedScopes,
    string BodyText);

public class PlaywrightSunatEngine : ISunatAutomationEngine
{
    private const string MenuInternetUrl = "https://e-menu.sunat.gob.pe/cl-ti-itmenu/MenuInternet.htm";
    private readonly PlaywrightBrowserPool _pool;
    private readonly ILogger<PlaywrightSunatEngine> _logger;

    public PlaywrightSunatEngine(PlaywrightBrowserPool pool, ILogger<PlaywrightSunatEngine> logger)
    {
        _pool = pool;
        _logger = logger;
    }

    public Task<SunatSessionPayload> LoginAndCaptureSessionAsync(
        string ruc,
        string usuarioSol,
        string claveSol,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default)
    {
        return _pool.ExecuteWithContextAsync(async context =>
        {
            var page = await context.NewPageAsync();
            string? capturedToken = null;
            string? capturedUrl = null;
            var tokenTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnRequest(object? _, IRequest request)
            {
                try
                {
                    if (request.Headers.TryGetValue("authorization", out var auth) &&
                        !string.IsNullOrWhiteSpace(auth) &&
                        auth.StartsWith("Bearer eyJ", StringComparison.OrdinalIgnoreCase))
                    {
                        var jwt = auth[7..].Trim();
                        var url = request.Url ?? string.Empty;
                        var isCpeHost = url.Contains("api-cpe.sunat.gob.pe", StringComparison.OrdinalIgnoreCase)
                            || url.Contains("e-factura.sunat.gob.pe", StringComparison.OrdinalIgnoreCase);

                        // Preferir siempre el token de api-cpe/e-factura; guardar otros solo como respaldo
                        if (isCpeHost)
                        {
                            capturedToken = jwt;
                            capturedUrl = url;
                            tokenTcs.TrySetResult(jwt);
                        }
                        else if (capturedToken is null)
                        {
                            capturedToken = jwt;
                            capturedUrl = url;
                        }
                    }
                }
                catch { /* ignore header inspection error */ }
            }

            try
            {
                var tipoUsuario = await LoginToMenuInternetAsync(page, ruc, usuarioSol, claveSol, onProgress, ct);

                if (onProgress is not null)
                    await onProgress(65, "Abriendo módulo de comprobantes para generar sesión interna...");

                // Suscribir listener DESPUÉS del login para capturar específicamente el JWT de api-cpe.sunat.gob.pe
                page.Request += OnRequest;
                await OpenConsultaCpeModuleAsync(page);

                var completed = await Task.WhenAny(tokenTcs.Task, Task.Delay(25000, ct));
                if (completed != tokenTcs.Task && string.IsNullOrWhiteSpace(capturedToken))
                {
                    capturedToken = await TryExtractTokenFromFramesStorageAsync(page);
                }

                if (string.IsNullOrWhiteSpace(capturedToken))
                {
                    throw new InvalidOperationException("Se inició sesión en SUNAT SOL, pero no se pudo obtener el token interno de comprobantes. Verifica los permisos de tu usuario SOL.");
                }

                // Esperar a que e-factura/api-cpe terminen de devolver sus cookies F5 WAF (TS01...) antes de cerrar el contexto
                await page.WaitForTimeoutAsync(3500);

                if (onProgress is not null)
                    await onProgress(90, "Guardando sesión cifrada en memoria segura...");

                var rawCookies = await context.CookiesAsync();
                var cookies = rawCookies.Select(c => new SunatCookieData(
                    c.Name, c.Value, c.Domain, c.Path, c.Expires, c.HttpOnly, c.Secure, c.SameSite.ToString())).ToList();

                _logger.LogInformation(
                    "Sesión api-cpe capturada para RUC={Ruc} desde {Url} ({CookieCount} cookies, e-factura TS={HasTs}).",
                    ruc,
                    capturedUrl ?? "storage",
                    cookies.Count,
                    cookies.Any(c => c.Domain.Contains("e-factura", StringComparison.OrdinalIgnoreCase)));

                var expiresUtc = ExtractJwtExpirationOrDefault(capturedToken);
                return new SunatSessionPayload(ruc, capturedToken, cookies, tipoUsuario, DateTime.UtcNow, expiresUtc);
            }
            finally
            {
                page.Request -= OnRequest;
            }
        }, ruc, ct);
    }

    public Task<SunatApiCredentialsResult> HarvestApiCredentialsAsync(
        string ruc,
        string usuarioSol,
        string claveSol,
        bool obtenerSire,
        bool obtenerCpe,
        Func<int, string, Task>? onProgress = null,
        CancellationToken ct = default)
    {
        return _pool.ExecuteWithContextAsync(async context =>
        {
            var page = await context.NewPageAsync();
            var credLock = new object();
            string? sireClientId = null;
            string? sireClientSecret = null;
            string? cpeClientId = null;
            string? cpeClientSecret = null;

            async void OnResponse(object? _, IResponse response)
            {
                try
                {
                    var url = response.Url;
                    if (!url.Contains("sunat.gob.pe", StringComparison.OrdinalIgnoreCase)) return;
                    if (!url.Contains("credencial", StringComparison.OrdinalIgnoreCase) &&
                        !url.Contains("aplicativo", StringComparison.OrdinalIgnoreCase) &&
                        !url.Contains("aplicacion", StringComparison.OrdinalIgnoreCase) &&
                        !url.Contains("oauth", StringComparison.OrdinalIgnoreCase) &&
                        !url.Contains("client", StringComparison.OrdinalIgnoreCase) &&
                        !url.Contains("api", StringComparison.OrdinalIgnoreCase))
                        return;

                    var contentType = response.Headers.TryGetValue("content-type", out var ctVal) ? ctVal : "";
                    if (!contentType.Contains("json", StringComparison.OrdinalIgnoreCase)) return;

                    var body = await response.TextAsync();
                    if (string.IsNullOrWhiteSpace(body)) return;

                    string? sId = null, sSec = null, cId = null, cSec = null;
                    TryParseCredentialsFromJson(body, ref sId, ref sSec, ref cId, ref cSec);

                    if (sId is not null || cId is not null)
                    {
                        lock (credLock)
                        {
                            sireClientId ??= sId;
                            sireClientSecret ??= sSec;
                            cpeClientId ??= cId;
                            cpeClientSecret ??= cSec;
                        }
                    }
                }
                catch { /* ignore non-JSON or closed frame responses */ }
            }

            page.Response += OnResponse;
            try
            {
                var tipoUsuario = await LoginToMenuInternetAsync(page, ruc, usuarioSol, claveSol, onProgress, ct);

                if (onProgress is not null)
                    await onProgress(58, "Accediendo al módulo Gestión Credenciales de API SUNAT...");

                var openedMainApi = await OpenApiCredentialsModuleAsync(page, ct);
                if (openedMainApi && tipoUsuario == "Secundario")
                {
                    tipoUsuario = "Primario";
                }

                if (onProgress is not null)
                    await onProgress(75, "Leyendo credenciales configuradas en API SUNAT...");

                // Esperar dinámicamente hasta que carguen los <input> del iframe (máx 15s)
                var deadline = DateTime.UtcNow.AddSeconds(15);
                while (DateTime.UtcNow < deadline)
                {
                    ct.ThrowIfCancellationRequested();
                    var extracted = await ExtractCredentialsFromAllFramesAsync(page, obtenerSire, obtenerCpe);
                    if (extracted.FoundAny)
                    {
                        lock (credLock)
                        {
                            sireClientId ??= extracted.SireId;
                            sireClientSecret ??= extracted.SireSecret;
                            cpeClientId ??= extracted.CpeId;
                            cpeClientSecret ??= extracted.CpeSecret;
                        }
                        if (extracted.CheckedScopes.Count > 0)
                        {
                            _logger.LogInformation(
                                "Credenciales API SUNAT detectadas para RUC={Ruc}. Ámbitos activos: {Scopes}",
                                ruc, string.Join(" | ", extracted.CheckedScopes.Take(10)));
                        }
                        break;
                    }

                    await page.WaitForTimeoutAsync(750);
                }

                // Si falta CPE y se solicitó, navegar a Comprobantes de pago -> SEE-SOL -> Consulta de Validez -> Credenciales de API SUNAT
                var needsCpe = obtenerCpe && (string.IsNullOrWhiteSpace(cpeClientId) || string.IsNullOrWhiteSpace(cpeClientSecret));
                if (needsCpe)
                {
                    if (onProgress is not null)
                        await onProgress(84, "Accediendo a Consulta de Validez -> Credenciales de API SUNAT...");

                    var validezCode = await OpenValidezCpeCredentialsModuleAsync(page, ct);
                    _logger.LogInformation("Navegación a Validación CPE (Consulta de Validez) para RUC={Ruc}: resultado={Code}",
                        ruc, validezCode ?? "no-encontrado");

                    if (!string.IsNullOrWhiteSpace(validezCode))
                    {
                        var cpeDeadline = DateTime.UtcNow.AddSeconds(15);
                        while (DateTime.UtcNow < cpeDeadline)
                        {
                            ct.ThrowIfCancellationRequested();
                            var extractedCpe = await ExtractCredentialsFromAllFramesAsync(
                                page, wantSire: false, wantCpe: true, forceAssignCpe: true, excludeId: sireClientId);
                            if (!string.IsNullOrWhiteSpace(extractedCpe.CpeId) && !string.IsNullOrWhiteSpace(extractedCpe.CpeSecret))
                            {
                                lock (credLock)
                                {
                                    cpeClientId = extractedCpe.CpeId;
                                    cpeClientSecret = extractedCpe.CpeSecret;
                                }
                                _logger.LogInformation("Credenciales de Validación CPE extraídas correctamente para RUC={Ruc}.", ruc);
                                break;
                            }
                            await page.WaitForTimeoutAsync(750);
                        }
                    }
                }

                string? finalSireId, finalSireSecret, finalCpeId, finalCpeSecret;
                lock (credLock)
                {
                    finalSireId = sireClientId;
                    finalSireSecret = sireClientSecret;
                    finalCpeId = cpeClientId;
                    finalCpeSecret = cpeClientSecret;
                }

                var foundAny = (!string.IsNullOrWhiteSpace(finalSireId) && !string.IsNullOrWhiteSpace(finalSireSecret))
                    || (!string.IsNullOrWhiteSpace(finalCpeId) && !string.IsNullOrWhiteSpace(finalCpeSecret));

                if (!foundAny)
                {
                    return new SunatApiCredentialsResult(
                        Exito: false,
                        SireClientId: finalSireId,
                        SireClientSecret: finalSireSecret,
                        CpeClientId: finalCpeId,
                        CpeClientSecret: finalCpeSecret,
                        TipoUsuarioSol: tipoUsuario,
                        MensajeError: "Acceso SOL verificado, pero no encontramos credenciales API SUNAT creadas en tu cuenta (o el usuario SOL es secundario sin permiso de Credenciales API). Crea el aplicativo en SUNAT o ingrésalas manualmente.");
                }

                return new SunatApiCredentialsResult(
                    Exito: true,
                    SireClientId: obtenerSire ? finalSireId : null,
                    SireClientSecret: obtenerSire ? finalSireSecret : null,
                    CpeClientId: obtenerCpe ? finalCpeId : null,
                    CpeClientSecret: obtenerCpe ? finalCpeSecret : null,
                    TipoUsuarioSol: tipoUsuario,
                    MensajeError: null);
            }
            finally
            {
                page.Response -= OnResponse;
            }
        }, ct);
    }

    internal async Task<string> LoginToMenuInternetAsync(
        IPage page,
        string ruc,
        string usuarioSol,
        string claveSol,
        Func<int, string, Task>? onProgress,
        CancellationToken ct)
    {
        if (onProgress is not null)
            await onProgress(15, "Conectando con el portal de SUNAT SOL...");

        await page.GotoAsync(MenuInternetUrl, new PageGotoOptions
        {
            WaitUntil = WaitUntilState.DOMContentLoaded,
            Timeout = 45000
        });

        await page.WaitForSelectorAsync("#txtRuc", new PageWaitForSelectorOptions { Timeout = 20000 });
        await page.WaitForSelectorAsync("#btnAceptar", new PageWaitForSelectorOptions { Timeout = 10000 });
        try { await page.WaitForLoadStateAsync(LoadState.Load, new PageWaitForLoadStateOptions { Timeout = 8000 }); } catch { /* continuar */ }
        await page.WaitForTimeoutAsync(500);

        if (onProgress is not null)
            await onProgress(30, "Enviando credenciales SOL de forma segura...");

        async Task FillAndSubmitAsync()
        {
            await page.FillAsync("#txtRuc", ruc.Trim());
            await page.FillAsync("#txtUsuario", usuarioSol.Trim());
            await page.FillAsync("#txtContrasena", claveSol.Trim());
            await page.ClickAsync("#btnAceptar");
        }

        await FillAndSubmitAsync();

        // Esperar dinámicamente hasta 25s a que SUNAT complete el redirect OAuth2 hacia e-menu.sunat.gob.pe/.../MenuInternet.htm
        // Importante: la URL de login contiene "?originalUrl=...AutenticaMenuInternet.htm", por eso validamos Host + Path exacto + DOM del menú.
        var loginStarted = DateTime.UtcNow;
        var loginDeadline = loginStarted.AddSeconds(25);
        var retriedClick = false;
        var menuLoaded = false;
        while (DateTime.UtcNow < loginDeadline)
        {
            ct.ThrowIfCancellationRequested();

            if (IsMenuInternetUrl(page.Url))
            {
                try
                {
                    await DismissPostLoginModalsAsync(page);
                    var hasMenuDom = await page.EvaluateAsync<bool>(
                        @"() => document.querySelector('li.nivel1, #nivel1_11, #nivel1_80, #divOpcionServicio2') !== null");
                    if (hasMenuDom)
                    {
                        menuLoaded = true;
                        break;
                    }
                }
                catch
                {
                    // Ignorar mientras termina de cargar el DOM de MenuInternet
                }
            }
            else
            {
                try
                {
                    var loginError = await page.EvaluateAsync<string?>(@"() => {
                        const errEl = document.querySelector('#divError, .alert-danger, .mensaje-error, #txtError, #divMensajeError');
                        if (errEl && errEl.innerText && errEl.innerText.trim().length > 3) {
                            return errEl.innerText.trim();
                        }
                        return null;
                    }");

                    if (!string.IsNullOrWhiteSpace(loginError) &&
                        (page.Url.Contains("oauth2", StringComparison.OrdinalIgnoreCase) ||
                         page.Url.Contains("login", StringComparison.OrdinalIgnoreCase)))
                    {
                        throw new InvalidOperationException($"SUNAT rechazó las credenciales: {loginError}");
                    }

                    // Si tras 6s seguimos en el formulario de login sin error (el primer clic pudo dispararse antes de que jQuery enlazara #btnAceptar), re-enviar 1 vez
                    if (!retriedClick && (DateTime.UtcNow - loginStarted).TotalSeconds >= 6)
                    {
                        var stillOnLoginForm = await page.EvaluateAsync<bool>(
                            @"() => document.querySelector('#txtRuc') !== null && document.querySelector('#btnAceptar') !== null");
                        if (stillOnLoginForm)
                        {
                            retriedClick = true;
                            _logger.LogDebug("Re-enviando formulario SOL para RUC={Ruc} tras 6s sin redirección...", ruc);
                            await FillAndSubmitAsync();
                            await page.WaitForTimeoutAsync(1000);
                            continue;
                        }
                    }

                    // Si SUNAT muestra pantalla intermedia (actualización de datos/correo), intentar omitirla
                    await DismissPostLoginModalsAsync(page);
                }
                catch (InvalidOperationException)
                {
                    throw;
                }
                catch
                {
                    // Ignorar errores transitorios mientras la página está navegando/redirigiendo
                }
            }

            await page.WaitForTimeoutAsync(750);
        }

        if (!IsMenuInternetUrl(page.Url))
        {
            _logger.LogWarning("Timeout esperando redirección a MenuInternet para RUC={Ruc}. URL actual: {Url}", ruc, page.Url);
            throw new InvalidOperationException("SUNAT tardó demasiado en completar el inicio de sesión o rechazó el acceso. Verifica RUC, usuario y clave e inténtalo nuevamente.");
        }

        if (!menuLoaded)
        {
            await page.WaitForTimeoutAsync(2000);
        }

        if (onProgress is not null)
            await onProgress(48, "Sesión iniciada. Verificando tipo de usuario SOL...");

        await DismissPostLoginModalsAsync(page);

        var domText = await page.EvaluateAsync<string>(@"() => {
            return document.body ? (document.body.textContent || document.body.innerText || '') : '';
        }");

        var tipoUsuario = DetectTipoUsuarioFromText(domText);
        if (tipoUsuario == "Secundario")
        {
            foreach (var frame in page.Frames)
            {
                try
                {
                    var fText = await frame.EvaluateAsync<string>(@"() => document.body ? (document.body.textContent || '') : ''");
                    if (DetectTipoUsuarioFromText(fText) == "Primario")
                    {
                        tipoUsuario = "Primario";
                        break;
                    }
                }
                catch { /* ignore detached/cross-origin frame */ }
            }
        }

        _logger.LogInformation("Login SOL exitoso para RUC={Ruc} (TipoUsuario={Tipo}).", ruc, tipoUsuario);
        return tipoUsuario;
    }

    private static async Task DismissPostLoginModalsAsync(IPage page)
    {
        string[] selectors =
        [
            "button:has-text('Continuar')",
            "button:has-text('Entendido')",
            "a:has-text('Continuar sin actualizar')",
            "a:has-text('Omitir')",
            "#btnContinuar"
        ];

        foreach (var sel in selectors)
        {
            try
            {
                var el = await page.QuerySelectorAsync(sel);
                if (el is not null && await el.IsVisibleAsync())
                {
                    await el.ClickAsync();
                    await page.WaitForTimeoutAsync(1000);
                }
            }
            catch { /* ignore non-blocking modals */ }
        }
    }

    private static async Task OpenConsultaCpeModuleAsync(IPage page)
    {
        await ClickEmpresasTabAsync(page);

        await page.EvaluateAsync(@"() => {
            const el = document.getElementById('nivel4_11_38_1_1_1');
            if (el) {
                const label = el.querySelector('.spanNivelDescripcion');
                (label || el).click();
                if (window.jQuery || window.$) {
                    const $ = window.jQuery || window.$;
                    $(label || el).trigger('click');
                }
            }
            if (typeof window.ejecuta === 'function') {
                try {
                    window.ejecuta('MenuInternet.htm?action=execute&code=11.38.1.1.1', false, 'Nueva Consulta de comprobantes de pago', '#nivel1_11', '11.38.1.1.1');
                } catch {}
            }
        }");
    }

    private static async Task<bool> OpenApiCredentialsModuleAsync(IPage page, CancellationToken ct)
    {
        await ClickEmpresasTabAsync(page);

        // Jerarquía exacta verificada en MenuInternet.htm:
        //   #nivel1_80 -> #nivel2_80_1 -> #nivel3_80_1_1 -> #nivel4_80_1_1_1 ("Gestión Credenciales de API SUNAT", code=80.1.1.1)
        // Importante: hacer clic en .spanNivelDescripcion y NUNCA en .estrella (Agregar a favoritos).
        var openedByExactId = await page.EvaluateAsync<bool>(@"() => {
            const clickEl = (el) => {
                if (!el) return;
                el.click();
                if (window.jQuery || window.$) {
                    const $ = window.jQuery || window.$;
                    $(el).trigger('click');
                }
            };

            const leaf = document.getElementById('nivel4_80_1_1_1');
            if (leaf) {
                clickEl(document.getElementById('nivel1_80'));
                clickEl(document.getElementById('nivel2_80_1'));
                clickEl(document.getElementById('nivel3_80_1_1'));
                const label = leaf.querySelector('.spanNivelDescripcion');
                clickEl(label || leaf);
                if (typeof window.ejecuta === 'function') {
                    try {
                        window.ejecuta('MenuInternet.htm?action=execute&code=80.1.1.1', false, 'Gestión Credenciales de API SUNAT', '#nivel1_80', '80.1.1.1');
                    } catch {}
                }
                return true;
            }
            return false;
        }");

        if (openedByExactId)
        {
            await page.WaitForTimeoutAsync(1500);
            return true;
        }

        // Fallback por texto normalizado si SUNAT cambiara el código 80.1.1.1
        for (var pass = 0; pass < 3; pass++)
        {
            ct.ThrowIfCancellationRequested();

            var clickedLeaf = await page.EvaluateAsync<bool>(@"() => {
                const norm = (s) => (s || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/\s+/g, ' ').trim();
                const trigger = (el) => {
                    el.click();
                    if (window.jQuery || window.$) {
                        const $ = window.jQuery || window.$;
                        $(el).trigger('click');
                    }
                };

                const leafLabels = Array.from(document.querySelectorAll('.spanNivelDescripcion, li.nivel4 span, li a'));
                const leaf = leafLabels.find(n => {
                    if (n.classList.contains('estrella')) return false;
                    const txt = norm(n.textContent);
                    return txt.includes('gestion') && txt.includes('credenciales') && txt.includes('api sunat') && txt.length < 90;
                });

                if (leaf) {
                    const li = leaf.closest('li');
                    trigger(leaf);
                    if (li) {
                        const code = li.getAttribute('data-id');
                        const padre1 = li.getAttribute('data-padre1');
                        if (code && typeof window.ejecuta === 'function') {
                            try {
                                window.ejecuta(`MenuInternet.htm?action=execute&code=${code}`, false, leaf.textContent.trim(), padre1 || '', code);
                            } catch {}
                        }
                    }
                    return true;
                }

                const parents = Array.from(document.querySelectorAll('li.nivel1, li.nivel2, li.nivel3')).filter(n => {
                    const txt = norm(n.textContent);
                    return txt.includes('credenciales de api sunat') && !txt.includes('gestion') && txt.length < 80;
                });
                for (const p of parents.slice(0, 4)) {
                    trigger(p);
                }
                return false;
            }");

            if (clickedLeaf)
            {
                await page.WaitForTimeoutAsync(1500);
                return true;
            }

            await page.WaitForTimeoutAsync(700);
        }

        return false;
    }

    private static async Task<string?> OpenValidezCpeCredentialsModuleAsync(IPage page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // Volver al menú principal si estamos dentro de otro submódulo ("Ir al inicio")
        try
        {
            await page.EvaluateAsync(@"() => {
                const norm = (s) => (s || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().trim();
                const inicio = Array.from(document.querySelectorAll('a, span, div, button'))
                    .find(el => norm(el.textContent) === 'ir al inicio' && el.offsetParent !== null);
                if (inicio) inicio.click();
            }");
            await page.WaitForTimeoutAsync(900);
        }
        catch { /* ignore */ }

        await ClickEmpresasTabAsync(page);

        // Jerarquía exacta en MenuInternet.htm:
        //   Empresas -> Comprobantes de pago -> SEE - SOL -> Consulta de Validez de Comprobante de Pago -> Credenciales de API SUNAT
        var code = await page.EvaluateAsync<string?>(@"() => {
            const norm = (s) => (s || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/\s+/g, ' ').trim();
            const clickEl = (el) => {
                if (!el) return;
                el.click();
                if (window.jQuery || window.$) {
                    const $ = window.jQuery || window.$;
                    $(el).trigger('click');
                }
            };

            // 1) Localizar el nodo nivel3 'Consulta de Validez de Comprobante de Pago'
            const nivel3Nodes = Array.from(document.querySelectorAll('li.nivel3, li[id^=""nivel3_""]'));
            const validezParents = nivel3Nodes.filter(li => {
                const txt = norm(li.textContent);
                return txt.includes('consulta de validez') && txt.includes('comprobante');
            });

            for (const parentLi of validezParents) {
                const id2 = parentLi.getAttribute('data-id2') || (parentLi.id || '').replace('nivel3_', '');
                const cuerpo = (id2 ? document.getElementById('nivel3Cuerpo_' + id2) : null) || parentLi.nextElementSibling;
                if (!cuerpo) continue;

                const leafNodes = Array.from(cuerpo.querySelectorAll('li.nivel4, li[id^=""nivel4_""]'));
                const credLeaf = leafNodes.find(li => {
                    const desc = li.querySelector('.spanNivelDescripcion');
                    const txt = norm(desc ? desc.textContent : li.textContent);
                    return txt.includes('credenciales de api sunat');
                });

                if (credLeaf) {
                    const p1 = credLeaf.getAttribute('data-padre1');
                    const p2 = credLeaf.getAttribute('data-padre2');
                    const p3 = credLeaf.getAttribute('data-padre3');
                    if (p1) clickEl(document.querySelector(p1));
                    if (p2) clickEl(document.querySelector(p2));
                    if (p3) clickEl(document.querySelector(p3));

                    const label = credLeaf.querySelector('.spanNivelDescripcion');
                    clickEl(label || credLeaf);

                    const dataId = credLeaf.getAttribute('data-id') || '';
                    if (dataId && typeof window.ejecuta === 'function') {
                        try {
                            window.ejecuta(`MenuInternet.htm?action=execute&code=${dataId}`, false, 'Credenciales de API SUNAT', p1 || '#nivel1_11', dataId);
                        } catch {}
                    }
                    return dataId || credLeaf.id || 'clicked';
                }
            }

            return null;
        }");

        if (!string.IsNullOrWhiteSpace(code))
        {
            await page.WaitForTimeoutAsync(1500);
        }

        return code;
    }

    private static async Task ClickEmpresasTabAsync(IPage page)
    {
        await page.WaitForTimeoutAsync(1200);
        try
        {
            var clicked = await page.EvaluateAsync<bool>(@"() => {
                const norm = (s) => (s || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().trim();
                const byId = document.getElementById('divOpcionServicio2');
                if (byId) { byId.click(); return true; }
                const candidates = Array.from(document.querySelectorAll('a, div, span, li'));
                const tab = candidates.find(el => norm(el.textContent) === 'empresas' && el.offsetParent !== null);
                if (tab) { tab.click(); return true; }
                return false;
            }");

            if (!clicked)
            {
                var tabEmpresas = await page.QuerySelectorAsync("a:has-text('Empresas'), div:has-text('Empresas'), span:has-text('Empresas')");
                if (tabEmpresas is not null && await tabEmpresas.IsVisibleAsync())
                {
                    await tabEmpresas.ClickAsync();
                }
            }
            await page.WaitForTimeoutAsync(1200);
        }
        catch { /* ignore */ }
    }

    private sealed record FrameCredentialsExtraction(
        bool FoundAny,
        string? SireId,
        string? SireSecret,
        string? CpeId,
        string? CpeSecret,
        IReadOnlyList<string> CheckedScopes);

    private static async Task<FrameCredentialsExtraction> ExtractCredentialsFromAllFramesAsync(
        IPage page,
        bool wantSire,
        bool wantCpe,
        bool forceAssignCpe = false,
        string? excludeId = null)
    {
        string? sireId = null;
        string? sireSecret = null;
        string? cpeId = null;
        string? cpeSecret = null;
        var allScopes = new List<string>();

        foreach (var frame in page.Frames)
        {
            try
            {
                var rawJson = await frame.EvaluateAsync<string>(@"() => {
                    const inputs = Array.from(document.querySelectorAll('input, textarea')).map((el) => {
                        const type = (el.type || '').toLowerCase();
                        if (type === 'checkbox' || type === 'radio' || type === 'hidden' || type === 'submit' || type === 'button') return null;
                        const val = (el.value || '').trim();
                        if (!val) return null;

                        let labelText = '';
                        if (el.id) {
                            const lbl = document.querySelector(`label[for=""${el.id.replace(/""/g, '\\""')}""]`);
                            if (lbl) labelText = (lbl.textContent || '').trim();
                        }
                        if (!labelText) {
                            const prev = el.previousElementSibling;
                            if (prev) labelText = (prev.textContent || '').trim();
                        }
                        if (!labelText) {
                            const container = el.closest('div, td, tr, .form-group');
                            if (container) {
                                const lbl = container.querySelector('label, span, th, p');
                                labelText = (lbl ? lbl.textContent : container.textContent || '').trim().slice(0, 80);
                            }
                        }

                        return {
                            Value: val,
                            Id: (el.id || '').toLowerCase(),
                            Name: (el.name || '').toLowerCase(),
                            Placeholder: (el.placeholder || '').toLowerCase(),
                            Label: labelText.toLowerCase()
                        };
                    }).filter(Boolean);

                    const checkedScopes = Array.from(document.querySelectorAll('input[type=""checkbox""]:checked')).map((cb) => {
                        const parent = cb.closest('li, label, tr, div');
                        return parent ? (parent.textContent || '').replace(/\s+/g, ' ').trim() : '';
                    }).filter(Boolean);

                    const bodyText = document.body ? (document.body.innerText || document.body.textContent || '') : '';
                    return JSON.stringify({ Inputs: inputs, CheckedScopes: checkedScopes, BodyText: bodyText });
                }");

                if (string.IsNullOrWhiteSpace(rawJson)) continue;

                var snapshot = JsonSerializer.Deserialize<SunatFrameSnapshot>(rawJson);
                if (snapshot is null) continue;

                if (snapshot.CheckedScopes.Count > 0)
                    allScopes.AddRange(snapshot.CheckedScopes);

                ExtractCredentialsFromSnapshot(
                    snapshot, wantSire, wantCpe, forceAssignCpe,
                    ref sireId, ref sireSecret, ref cpeId, ref cpeSecret,
                    excludeId);
            }
            catch { /* cross-origin or detached frame */ }
        }

        var foundAny = (!string.IsNullOrWhiteSpace(sireId) && !string.IsNullOrWhiteSpace(sireSecret))
            || (!string.IsNullOrWhiteSpace(cpeId) && !string.IsNullOrWhiteSpace(cpeSecret));

        return new FrameCredentialsExtraction(foundAny, sireId, sireSecret, cpeId, cpeSecret, allScopes);
    }

    public static bool IsMenuInternetUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;

        return uri.Host.Equals("e-menu.sunat.gob.pe", StringComparison.OrdinalIgnoreCase)
            && uri.AbsolutePath.EndsWith("/MenuInternet.htm", StringComparison.OrdinalIgnoreCase);
    }

    public static string DetectTipoUsuarioFromText(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return "Secundario";

        var norm = NormalizeText(rawText);
        if (norm.Contains("administracion de usuarios secundarios") ||
            norm.Contains("administrar usuarios secundarios") ||
            norm.Contains("gestion credenciales de api sunat") ||
            norm.Contains("credenciales de api sunat"))
        {
            return "Primario";
        }

        return "Secundario";
    }

    public static void ExtractCredentialsFromSnapshot(
        SunatFrameSnapshot snapshot,
        bool wantSire,
        bool wantCpe,
        bool forceAssignCpe,
        ref string? sireId,
        ref string? sireSecret,
        ref string? cpeId,
        ref string? cpeSecret,
        string? excludeId = null)
    {
        string? foundId = null;
        string? foundSecret = null;

        bool IsExcluded(string val) =>
            !string.IsNullOrWhiteSpace(excludeId) &&
            string.Equals(val.Trim(), excludeId.Trim(), StringComparison.OrdinalIgnoreCase);

        // 1) Extraer desde <input> (en Angular de SUNAT los campos exactos son #id-api y #clave, ambos <input disabled>)
        var uuidRegex = new Regex(@"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$");
        var secretValueRegex = new Regex(@"^[A-Za-z0-9+/=_\-]{12,128}$");

        var exactIdInput = snapshot.Inputs.FirstOrDefault(i => i.Id == "id-api" && !string.IsNullOrWhiteSpace(i.Value) && !IsExcluded(i.Value));
        var exactClaveInput = snapshot.Inputs.FirstOrDefault(i => i.Id == "clave" && !string.IsNullOrWhiteSpace(i.Value));
        if (exactIdInput is not null && exactClaveInput is not null)
        {
            foundId = exactIdInput.Value;
            foundSecret = exactClaveInput.Value;
        }

        int idIndex = -1;
        if (foundId is null)
        {
            for (var i = 0; i < snapshot.Inputs.Count; i++)
            {
                var inp = snapshot.Inputs[i];
                if (uuidRegex.IsMatch(inp.Value) && !IsExcluded(inp.Value))
                {
                    foundId = inp.Value;
                    idIndex = i;
                    break;
                }
            }
        }

        if (foundId is not null && foundSecret is null)
        {
            // Prioridad 1: input etiquetado explícitamente como CLAVE / SECRET
            foreach (var inp in snapshot.Inputs)
            {
                if (string.Equals(inp.Value, foundId, StringComparison.OrdinalIgnoreCase)) continue;
                var meta = NormalizeText($"{inp.Label} {inp.Id} {inp.Name} {inp.Placeholder}");
                if ((meta.Contains("clave") || meta.Contains("secret")) &&
                    !meta.Contains("clave sol") &&
                    inp.Value.Length >= 10)
                {
                    foundSecret = inp.Value;
                    break;
                }
            }

            // Prioridad 2: input inmediatamente siguiente al campo ID con formato de token/Base64 (no URL ni nombre)
            if (foundSecret is null && idIndex >= 0 && idIndex + 1 < snapshot.Inputs.Count)
            {
                var nextVal = snapshot.Inputs[idIndex + 1].Value;
                if (!nextVal.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
                    !nextVal.StartsWith("www.", StringComparison.OrdinalIgnoreCase) &&
                    secretValueRegex.IsMatch(nextVal))
                {
                    foundSecret = nextVal;
                }
            }
        }

        // 2) Fallback: texto plano si los valores no vinieron en <input>
        if (foundId is null || foundSecret is null)
        {
            var uuidMatch = Regex.Match(snapshot.BodyText ?? string.Empty,
                @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            var secretMatch = Regex.Match(snapshot.BodyText ?? string.Empty,
                @"(?:Clave|Secret)\s*[:\-]?\s*([A-Za-z0-9+/=_\-]{12,128})", RegexOptions.IgnoreCase);

            if (uuidMatch.Success && secretMatch.Success && !IsExcluded(uuidMatch.Value))
            {
                foundId ??= uuidMatch.Value;
                foundSecret ??= secretMatch.Groups[1].Value;
            }
        }

        if (string.IsNullOrWhiteSpace(foundId) || string.IsNullOrWhiteSpace(foundSecret))
            return;

        if (forceAssignCpe)
        {
            if (wantCpe)
            {
                cpeId ??= foundId;
                cpeSecret ??= foundSecret;
            }
            return;
        }

        var normalizedScopes = snapshot.CheckedScopes.Select(NormalizeText).ToList();
        var hasScopesList = normalizedScopes.Count > 0;
        var hasSireScope = !hasScopesList || normalizedScopes.Any(s =>
            s.Contains("sire") || s.Contains("migeigv") || s.Contains("rce") || s.Contains("rvie"));
        var hasCpeScope = !hasScopesList || normalizedScopes.Any(s =>
            s.Contains("validez") || s.Contains("validar") || s.Contains("integrada") || s.Contains("consultacpe"));

        if (wantSire && hasSireScope)
        {
            sireId ??= foundId;
            sireSecret ??= foundSecret;
        }

        if (wantCpe && hasCpeScope)
        {
            cpeId ??= foundId;
            cpeSecret ??= foundSecret;
        }
    }

    public static string NormalizeText(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var decomposed = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(ch));
        }
        return Regex.Replace(sb.ToString().Normalize(NormalizationForm.FormC), @"\s+", " ").Trim();
    }

    private static async Task<string?> TryExtractTokenFromFramesStorageAsync(IPage page)
    {
        foreach (var frame in page.Frames)
        {
            try
            {
                var token = await frame.EvaluateAsync<string?>(@"() => {
                    try {
                        for (const store of [sessionStorage, localStorage]) {
                            for (let i = 0; i < store.length; i++) {
                                const val = store.getItem(store.key(i));
                                if (val && val.includes('eyJ') && val.includes('.')) return val;
                            }
                        }
                    } catch {}
                    return null;
                }");

                if (string.IsNullOrWhiteSpace(token)) continue;

                if (token.Trim().StartsWith('{'))
                {
                    using var doc = JsonDocument.Parse(token);
                    foreach (var prop in new[] { "access_token", "token", "id_token" })
                    {
                        if (doc.RootElement.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.String)
                            return p.GetString();
                    }
                }
                else if (token.Contains("eyJ"))
                {
                    return token.Trim();
                }
            }
            catch { /* ignore */ }
        }
        return null;
    }

    private static DateTime ExtractJwtExpirationOrDefault(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length >= 2)
            {
                var payload = parts[1].Replace('-', '+').Replace('_', '/');
                payload += (payload.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var seconds))
                {
                    return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime.AddMinutes(-2);
                }
            }
        }
        catch { /* fallback */ }

        return DateTime.UtcNow.AddMinutes(48);
    }

    private static void TryParseCredentialsFromJson(
        string json,
        ref string? sireId, ref string? sireSecret,
        ref string? cpeId, ref string? cpeSecret)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            ScanElement(doc.RootElement, ref sireId, ref sireSecret, ref cpeId, ref cpeSecret);
        }
        catch { /* ignore non-matching JSON */ }
    }

    private static void ScanElement(
        JsonElement el,
        ref string? sireId, ref string? sireSecret,
        ref string? cpeId, ref string? cpeSecret)
    {
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
                ScanElement(item, ref sireId, ref sireSecret, ref cpeId, ref cpeSecret);
            return;
        }

        if (el.ValueKind != JsonValueKind.Object) return;

        string? id = null;
        string? secret = null;
        var rawText = el.GetRawText().ToLowerInvariant();

        foreach (var prop in el.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String)
            {
                var name = prop.Name.ToLowerInvariant();
                var val = prop.Value.GetString();
                if (name is "clientid" or "client_id" or "codclientid" or "idcliente" or "codapp" ||
                    (name == "id" && !string.IsNullOrWhiteSpace(val) && Regex.IsMatch(val, @"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")))
                    id = val;
                else if (name is "clientsecret" or "client_secret" or "codclientsecret" or "clave" or "desclave" or "codclave" or "secret")
                    secret = val;
            }
            else if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            {
                ScanElement(prop.Value, ref sireId, ref sireSecret, ref cpeId, ref cpeSecret);
            }
        }

        if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(secret))
        {
            var mentionsSire = rawText.Contains("sire") || rawText.Contains("migeigv") || rawText.Contains("rvie") || rawText.Contains("rce");
            var mentionsCpe = rawText.Contains("validez") || rawText.Contains("validar") || rawText.Contains("integrada") || rawText.Contains("consultacpe");

            if (mentionsSire)
            {
                sireId ??= id;
                sireSecret ??= secret;
            }
            if (mentionsCpe)
            {
                cpeId ??= id;
                cpeSecret ??= secret;
            }
            if (!mentionsSire && !mentionsCpe)
            {
                sireId ??= id;
                sireSecret ??= secret;
                cpeId ??= id;
                cpeSecret ??= secret;
            }
        }
    }
}
