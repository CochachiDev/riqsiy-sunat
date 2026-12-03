namespace RiqsiySunat.Domain.Constants;

public static class Permissions
{
    public static class Empresas
    {
        public const string Ver = "Empresas.Ver";
        public const string Crear = "Empresas.Crear";
        public const string Editar = "Empresas.Editar";
        public const string Eliminar = "Empresas.Eliminar";
        public const string ValidarCredenciales = "Empresas.ValidarCredenciales";
    }

    public static class Sire
    {
        public const string Ver = "Sire.Ver";
        public const string Consultar = "Sire.Consultar";
        public const string Exportar = "Sire.Exportar";
    }

    public static class Comprobantes
    {
        public const string Ver = "Comprobantes.Ver";
        public const string Validar = "Comprobantes.Validar";
        public const string Descargar = "Comprobantes.Descargar";
        public const string ConvertirPdf = "Comprobantes.ConvertirPdf";
    }

    public static class Buzon
    {
        public const string Ver = "Buzon.Ver";
        public const string Sincronizar = "Buzon.Sincronizar";
    }

    public static class Spot
    {
        public const string Ver = "Spot.Ver";
        public const string Consultar = "Spot.Consultar";
    }

    public static class Tareas
    {
        public const string Ver = "Tareas.Ver";
        public const string Gestionar = "Tareas.Gestionar";
    }

    public static class Creditos
    {
        public const string Ver = "Creditos.Ver";
    }

    public static class SuperAdmin
    {
        public const string GestionarTenants = "SuperAdmin.GestionarTenants";
        public const string GestionarCreditos = "SuperAdmin.GestionarCreditos";
    }

    public static IReadOnlyList<string> GetAll() =>
    [
        Empresas.Ver, Empresas.Crear, Empresas.Editar, Empresas.Eliminar, Empresas.ValidarCredenciales,
        Sire.Ver, Sire.Consultar, Sire.Exportar,
        Comprobantes.Ver, Comprobantes.Validar, Comprobantes.Descargar, Comprobantes.ConvertirPdf,
        Buzon.Ver, Buzon.Sincronizar,
        Spot.Ver, Spot.Consultar,
        Tareas.Ver, Tareas.Gestionar,
        Creditos.Ver,
        SuperAdmin.GestionarTenants, SuperAdmin.GestionarCreditos
    ];

    public static IReadOnlyList<string> GetTenantOwnerPermissions() =>
    [
        Empresas.Ver, Empresas.Crear, Empresas.Editar, Empresas.Eliminar, Empresas.ValidarCredenciales,
        Sire.Ver, Sire.Consultar, Sire.Exportar,
        Comprobantes.Ver, Comprobantes.Validar, Comprobantes.Descargar, Comprobantes.ConvertirPdf,
        Buzon.Ver, Buzon.Sincronizar,
        Spot.Ver, Spot.Consultar,
        Tareas.Ver, Tareas.Gestionar,
        Creditos.Ver
    ];
}
