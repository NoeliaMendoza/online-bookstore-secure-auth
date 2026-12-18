using Microsoft.AspNetCore.Identity;

namespace OnlineBookstore.Infraestructura;

public static class AdministracionCuentas
{
    public const string Rol = "Administrador";

    public static async Task<int> AsignarRolAsync(IServiceProvider servicios, string correo)
    {
        await using var alcance = servicios.CreateAsyncScope();
        var usuarios = alcance.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var roles = alcance.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        var usuario = await usuarios.FindByNameAsync(correo.Trim());
        if (usuario is null)
        {
            Console.Error.WriteLine("Account not found. Register it before assigning the role.");
            return 1;
        }

        if (!await roles.RoleExistsAsync(Rol))
        {
            var creado = await roles.CreateAsync(new IdentityRole(Rol));
            if (!creado.Succeeded && !await roles.RoleExistsAsync(Rol))
            {
                return RegistrarError("The role could not be created", creado);
            }
        }

        if (!await usuarios.IsInRoleAsync(usuario, Rol))
        {
            var asignado = await usuarios.AddToRoleAsync(usuario, Rol);
            if (!asignado.Succeeded && !await usuarios.IsInRoleAsync(usuario, Rol))
            {
                return RegistrarError("The role could not be assigned", asignado);
            }
        }

        Console.WriteLine("The account has the Administrator role. Sign out and sign in again to refresh permissions.");
        return 0;
    }

    private static int RegistrarError(string mensaje, IdentityResult resultado)
    {
        Console.Error.WriteLine($"{mensaje} ({string.Join(", ", resultado.Errors.Select(error => error.Code))}).");
        return 1;
    }
}
