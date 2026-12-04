using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using RiqsiySunat.Application.Auth;
using RiqsiySunat.Application.Buzon;
using RiqsiySunat.Application.Comprobantes;
using RiqsiySunat.Application.Descargas;
using RiqsiySunat.Application.Empresas;
using RiqsiySunat.Application.Planes;
using RiqsiySunat.Application.Sire;
using RiqsiySunat.Application.Spot;
using RiqsiySunat.Application.Sunat;
using RiqsiySunat.Application.SuperAdmin;
using RiqsiySunat.Application.Tareas;

namespace RiqsiySunat.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IEmpresaService, EmpresaService>();
        services.AddScoped<ISuperAdminService, SuperAdminService>();
        services.AddScoped<IPlanSuscripcionService, PlanSuscripcionService>();
        services.AddScoped<ISunatOnboardingService, SunatOnboardingService>();
        services.AddScoped<ISireService, SireService>();
        services.AddScoped<IValidacionCpeService, ValidacionCpeService>();
        services.AddScoped<IDescargaCpeService, DescargaCpeService>();
        services.AddScoped<IBuzonService, BuzonService>();
        services.AddScoped<ITareasProgramadasService, TareasProgramadasService>();
        services.AddScoped<ISpotService, SpotService>();
        return services;
    }
}
