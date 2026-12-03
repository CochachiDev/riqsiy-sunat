using RiqsiySunat.Infrastructure.Sunat;

namespace RiqsiySunat.Tests;

public class PlaywrightSunatParserTests
{
    [Fact]
    public void IsMenuInternetUrl_RejectsOAuthLoginUrlWithOriginalUrlQuery_AndAcceptsRealPortal()
    {
        Assert.False(PlaywrightSunatEngine.IsMenuInternetUrl(
            "https://api-seguridad.sunat.gob.pe/v1/clientessol/4f3b88b3-d9d6-402a-b85d-6a0bc857742a/oauth2/loginMenuSol?originalUrl=https://e-menu.sunat.gob.pe/cl-ti-itmenu/AutenticaMenuInternet.htm&state=abc"));

        Assert.False(PlaywrightSunatEngine.IsMenuInternetUrl(
            "https://e-menu.sunat.gob.pe/cl-ti-itmenu/AutenticaMenuInternet.htm"));

        Assert.True(PlaywrightSunatEngine.IsMenuInternetUrl(
            "https://e-menu.sunat.gob.pe/cl-ti-itmenu/MenuInternet.htm?pestana=*&agrupacion=*"));
    }

    [Fact]
    public void DetectTipoUsuarioFromText_RecognizesPrimaryFromHiddenDomMenus()
    {
        Assert.Equal("Primario", PlaywrightSunatEngine.DetectTipoUsuarioFromText(
            "Bienvenido, EMPRESA SAC Administración de Usuarios Secundarios Salir"));

        Assert.Equal("Primario", PlaywrightSunatEngine.DetectTipoUsuarioFromText(
            "Empresas > Credenciales de API SUNAT > Gestión Credenciales de API SUNAT"));

        Assert.Equal("Secundario", PlaywrightSunatEngine.DetectTipoUsuarioFromText(
            "Bienvenido, EMPRESA SAC Comprobantes de Pago Nueva Consulta Salir"));
    }

    [Fact]
    public void ExtractCredentialsFromSnapshot_ReadsDisabledInputFields_WhenInnerTextHasNoValues()
    {
        // Simula exactamente la pantalla real de SUNAT "REGISTRE SU APLICACIÓN"
        // donde ID y CLAVE están en <input disabled> (ausentes en document.body.innerText)
        var snapshot = new SunatFrameSnapshot(
            Inputs:
            [
                new SunatDomInputField("DemoApp", "txtNombre", "nombre", "", "nombre de su aplicación:"),
                new SunatDomInputField("www.demo.com", "txtUrl", "url", "", "url de su aplicación:"),
                new SunatDomInputField("11111111-2222-3333-4444-555555555555", "id-api", "", "", "id:"),
                new SunatDomInputField("AbCdEfGhIjKlMnOpQrStUv==", "clave", "", "", "clave:")
            ],
            CheckedScopes:
            [
                "MIGE Gestion Factoring /v1/contribuyente/controlcpe",
                "MIGE RCE y RVIE - SIRE /v1/contribuyente/migeigv",
                "GRE Emision de Comprobantes /v1/contribuyente/gem"
            ],
            BodyText: "API SUNAT\nREGISTRE SU APLICACIÓN\nNombre de su aplicación:\nURL de su aplicación:\nID:\nCLAVE:");

        string? sireId = null, sireSecret = null, cpeId = null, cpeSecret = null;

        PlaywrightSunatEngine.ExtractCredentialsFromSnapshot(
            snapshot,
            wantSire: true,
            wantCpe: true,
            forceAssignCpe: false,
            ref sireId, ref sireSecret, ref cpeId, ref cpeSecret);

        Assert.Equal("11111111-2222-3333-4444-555555555555", sireId);
        Assert.Equal("AbCdEfGhIjKlMnOpQrStUv==", sireSecret);
        // No se marca CPE falsamente si el aplicativo solo tiene ámbitos SIRE/GRE/Factoring
        Assert.Null(cpeId);
        Assert.Null(cpeSecret);
    }

    [Fact]
    public void ExtractCredentialsFromSnapshot_AssignsBoth_WhenValidezScopeIsChecked()
    {
        var snapshot = new SunatFrameSnapshot(
            Inputs:
            [
                new SunatDomInputField("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", "id", "id", "", "id:"),
                new SunatDomInputField("ZzYyXxWwVvUuTtSsRrQqPp==", "clave", "clave", "", "clave:")
            ],
            CheckedScopes:
            [
                "MIGE RCE y RVIE - SIRE /v1/contribuyente/migeigv",
                "Consulta Integrada de Validez de Comprobantes de Pago"
            ],
            BodyText: "");

        string? sireId = null, sireSecret = null, cpeId = null, cpeSecret = null;

        PlaywrightSunatEngine.ExtractCredentialsFromSnapshot(
            snapshot,
            wantSire: true,
            wantCpe: true,
            forceAssignCpe: false,
            ref sireId, ref sireSecret, ref cpeId, ref cpeSecret);

        Assert.Equal("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", sireId);
        Assert.Equal("ZzYyXxWwVvUuTtSsRrQqPp==", sireSecret);
        Assert.Equal("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", cpeId);
        Assert.Equal("ZzYyXxWwVvUuTtSsRrQqPp==", cpeSecret);
    }

    [Fact]
    public void ExtractCredentialsFromSnapshot_ExtractsValidezCpeCard_AndSkipsExcludedSireId()
    {
        // Simula la pantalla "APLICACIONES REGISTRADAS" de Consulta de Validez -> Credenciales de API SUNAT
        var snapshot = new SunatFrameSnapshot(
            Inputs:
            [
                new SunatDomInputField("22222222-3333-4444-5555-666666666666", "txtIdApp", "", "", "id :"),
                new SunatDomInputField("SecretCpeValidezToken==", "txtClaveApp", "", "", "clave :")
            ],
            CheckedScopes: [],
            BodyText: "APLICACIONES REGISTRADAS\nId :\nClave :");

        string? sireId = "11111111-2222-3333-4444-555555555555", sireSecret = "SireSecret==", cpeId = null, cpeSecret = null;

        PlaywrightSunatEngine.ExtractCredentialsFromSnapshot(
            snapshot,
            wantSire: false,
            wantCpe: true,
            forceAssignCpe: true,
            ref sireId, ref sireSecret, ref cpeId, ref cpeSecret,
            excludeId: sireId);

        Assert.Equal("22222222-3333-4444-5555-666666666666", cpeId);
        Assert.Equal("SecretCpeValidezToken==", cpeSecret);
    }
}
