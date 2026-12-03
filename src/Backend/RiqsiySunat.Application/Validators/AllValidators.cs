using FluentValidation;
using RiqsiySunat.Contracts.Auth;
using RiqsiySunat.Contracts.Empresas;
using RiqsiySunat.Contracts.SuperAdmin;

namespace RiqsiySunat.Application.Validators;

public class RegisterTenantRequestValidator : AbstractValidator<RegisterTenantRequest>
{
    public RegisterTenantRequestValidator()
    {
        RuleFor(x => x.NombreEstudio).NotEmpty().MinimumLength(3).MaximumLength(150);
        RuleFor(x => x.Nombres).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Apellidos).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(150);
        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(8).WithMessage("La contraseña debe tener al menos 8 caracteres.")
            .Matches("[A-Z]").WithMessage("Debe contener al menos una letra mayúscula.")
            .Matches("[a-z]").WithMessage("Debe contener al menos una letra minúscula.")
            .Matches("[0-9]").WithMessage("Debe contener al menos un número.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Debe contener al menos un carácter especial.");
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public class CreateEmpresaRequestValidator : AbstractValidator<CreateEmpresaRequest>
{
    public CreateEmpresaRequestValidator()
    {
        RuleFor(x => x.Ruc)
            .NotEmpty()
            .Matches(@"^(10|15|17|20)\d{9}$")
            .WithMessage("El RUC debe tener 11 dígitos válidos de SUNAT.");
        RuleFor(x => x.RazonSocial).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.UsuarioSol).NotEmpty().MinimumLength(3).MaximumLength(50);
        RuleFor(x => x.ClaveSol).NotEmpty().MinimumLength(3).MaximumLength(100);
        RuleFor(x => x.CorreoNotificacion)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.CorreoNotificacion));
    }
}

public class UpdateEmpresaRequestValidator : AbstractValidator<UpdateEmpresaRequest>
{
    public UpdateEmpresaRequestValidator()
    {
        RuleFor(x => x.RazonSocial).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.CorreoNotificacion)
            .EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.CorreoNotificacion));
    }
}

public class AdjustCreditsRequestValidator : AbstractValidator<AdjustCreditsRequest>
{
    public AdjustCreditsRequestValidator()
    {
        RuleFor(x => x.Cantidad).NotEqual(0).WithMessage("La cantidad de créditos no puede ser cero.");
        RuleFor(x => x.Motivo).NotEmpty().MaximumLength(250);
    }
}
