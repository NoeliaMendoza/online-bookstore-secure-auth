using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OnlineBookstore.Data;
using OnlineBookstore.Infraestructura;
using OnlineBookstore.Models;

namespace OnlineBookstore.Controllers;

[Authorize(Roles = AdministracionCuentas.Rol)]
public sealed class AdministracionController(PedidosPostgres pedidos, UserManager<IdentityUser> users, CustomerAccounts accounts,
    IdentidadDbContext database) : Controller
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var recientes = await pedidos.ListarAsync(1, null, cancellationToken);
        return View(recientes.Pedidos);
    }

    [HttpGet]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Accounts(CancellationToken cancellationToken)
    {
        var registered = await users.Users.OrderBy(user => user.Email).ToListAsync(cancellationToken);
        var administrators = (await users.GetUsersInRoleAsync(AdministracionCuentas.Rol)).Select(user => user.Id).ToHashSet();
        var currentId = users.GetUserId(User);
        var rows = new List<AccountAdminRow>();
        foreach (var user in registered)
        {
            rows.Add(new AccountAdminRow(user.Id, user.Email ?? user.UserName ?? "", administrators.Contains(user.Id),
                await accounts.FindIdAsync(user.Id, cancellationToken), user.Id == currentId));
        }
        return View(rows);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetAdministrator(string userId, bool administrator, CancellationToken cancellationToken)
    {
        if (userId == users.GetUserId(User)) return BadRequest();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await database.Database.ExecuteSqlInterpolatedAsync(
            $"""SELECT 1 FROM "AspNetRoles" WHERE "Name" = {AdministracionCuentas.Rol} FOR UPDATE""", cancellationToken);
        var actingUser = await users.GetUserAsync(User);
        if (actingUser is null || !await users.IsInRoleAsync(actingUser, AdministracionCuentas.Rol)) return Forbid();
        var account = await users.FindByIdAsync(userId);
        if (account is null) return NotFound();
        var current = await users.IsInRoleAsync(account, AdministracionCuentas.Rol);
        if (current != administrator)
        {
            var result = administrator ? await users.AddToRoleAsync(account, AdministracionCuentas.Rol) :
                await users.RemoveFromRoleAsync(account, AdministracionCuentas.Rol);
            if (!result.Succeeded)
            {
                TempData["AccountMessage"] = UiText.T("The role could not be updated.", "No se pudo actualizar el rol.");
                return RedirectToAction(nameof(Accounts));
            }
            var refreshed = await users.UpdateSecurityStampAsync(account);
            if (!refreshed.Succeeded)
            {
                TempData["AccountMessage"] = UiText.T("The role could not be updated.", "No se pudo actualizar el rol.");
                return RedirectToAction(nameof(Accounts));
            }
        }
        await transaction.CommitAsync(cancellationToken);
        TempData["AccountMessage"] = UiText.T("Account permissions updated.", "Permisos de la cuenta actualizados.");
        return RedirectToAction(nameof(Accounts));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LinkCustomer(string userId, long customerId, CancellationToken cancellationToken)
    {
        if (customerId <= 0 || await users.FindByIdAsync(userId) is null) return BadRequest();
        var linked = await accounts.LinkExistingAsync(userId, customerId, cancellationToken);
        TempData["AccountMessage"] = linked
            ? UiText.T("Customer record linked.", "Registro de cliente vinculado.")
            : UiText.T("The customer or account is already linked, or the customer ID does not exist.", "El cliente o la cuenta ya están vinculados, o el ID del cliente no existe.");
        return RedirectToAction(nameof(Accounts));
    }
}
