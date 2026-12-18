using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace OnlineBookstore.Data.Migrations.Identidad;

[DbContext(typeof(IdentidadDbContext))]
[Migration("20261218204000_LinkCustomerAccounts")]
public sealed class LinkCustomerAccounts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE public.customer_accounts (
                user_id text PRIMARY KEY REFERENCES public."AspNetUsers"("Id") ON DELETE CASCADE,
                customer_id bigint NOT NULL UNIQUE REFERENCES public.clientes(cliente_id)
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE public.customer_accounts;");
    }
}
