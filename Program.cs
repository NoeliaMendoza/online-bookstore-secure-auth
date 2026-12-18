using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OnlineBookstore.Infraestructura;
using OnlineBookstore.Data;
using OnlineBookstore.Services;

var ejecutarSimulador = args.Length > 0 && args[0] == "--simulador-proveedor";
var asignarAdministrador = args.Length > 0 && args[0] == "--asignar-administrador";
if (asignarAdministrador && (args.Length != 2 || string.IsNullOrWhiteSpace(args[1])))
{
    Console.Error.WriteLine("Enter the email of a registered account after --asignar-administrador.");
    Environment.ExitCode = 1;
    return;
}

// Load .env before ASP.NET Core reads environment variables, preserving values already set by the process.
DotNetEnv.Env.NoClobber().Load();

var builder = WebApplication.CreateBuilder(ejecutarSimulador ? args[1..] :
    asignarAdministrador ? Array.Empty<string>() : args);

if (ejecutarSimulador)
{
    builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "http://127.0.0.1:5071");
    var simulador = builder.Build();
    SimuladorProveedorHttp.AgregarRutas(simulador);
    simulador.Run();
    return;
}

// Add services to the container.
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
builder.Services.AddControllersWithViews().AddDataAnnotationsLocalization(options =>
    options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create("UiValidation", typeof(UiText).Assembly.GetName().Name!))
    .ConfigureApiBehaviorOptions(opciones =>
{
    opciones.SuppressMapClientErrors = true;
    opciones.InvalidModelStateResponseFactory = ManejoErroresHttp.RespuestaValidacion;
});

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddAuthentication()
        .AddScheme<AuthenticationSchemeOptions, AutenticacionLaboratorio>(AutenticacionLaboratorio.Esquema, _ => { });
    builder.Services.AddAuthorizationBuilder().AddPolicy(AutenticacionLaboratorio.Politica, politica => politica
        .AddAuthenticationSchemes(AutenticacionLaboratorio.Esquema)
        .RequireAuthenticatedUser()
        .RequireRole(AutenticacionLaboratorio.RolAdministrador));
}

// Limits purchase API requests per IP address to five every 30 seconds.
builder.Services.AddRateLimiter(opciones =>
{
    opciones.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opciones.OnRejected = (contexto, _) =>
    {
        if (contexto.Lease.TryGetMetadata(MetadataName.RetryAfter, out var espera))
        {
            contexto.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(espera.TotalSeconds)).ToString();
        }
        return ValueTask.CompletedTask;
    };
    opciones.AddPolicy(ManejoErroresHttp.PoliticaLimiteCompras, contexto => RateLimitPartition.GetFixedWindowLimiter(
        contexto.Connection.RemoteIpAddress?.ToString() ?? "desconocido",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromSeconds(30),
            QueueLimit = 0
        }));
});

var connectionString = builder.Configuration.GetConnectionString("Bookstore")
    ?? throw new InvalidOperationException("ConnectionStrings:Bookstore is required.");

builder.Services.AddRazorPages();
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
builder.Services.AddDbContext<IdentidadDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDefaultIdentity<IdentityUser>(options => options.SignIn.RequireConfirmedAccount = false)
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<IdentidadDbContext>();

builder.Services.AddAuthentication()
    .AddGoogleSignIn(builder.Configuration)
    .AddGitHubSignIn(builder.Configuration);
builder.Services.AddTokenAuthentication(builder.Configuration);
builder.Services.AddHttpClient("AuthenticationLab", client => client.Timeout = TimeSpan.FromSeconds(15))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddScoped<ICatalogoLibros, CatalogoLibrosPostgres>();
builder.Services.AddScoped<IEdicionLibros, CatalogoLibrosPostgres>();
builder.Services.AddScoped<ClientesPostgres>();
builder.Services.AddScoped<CustomerAccounts>();
builder.Services.AddScoped<PedidosPostgres>();
// The purchase logic receives the transactional contract and registered observers.
builder.Services.AddScoped<ICompraTransaccional, CompraPostgres>();
builder.Services.AddScoped<IObservadorCompra, AuditoriaCompra>();
builder.Services.AddScoped<IObservadorCompra, NotificacionCompra>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ProveedorMensajesSimulado>();
var urlProveedor = builder.Configuration["Proveedor:Url"];
var proveedorHttp = !string.IsNullOrWhiteSpace(urlProveedor);
if (proveedorHttp)
{
    var destino = new Uri(urlProveedor!.TrimEnd('/') + "/", UriKind.Absolute);
    builder.Services.AddHttpClient<IProveedorMensajes, ProveedorMensajesHttp>(cliente =>
    {
        cliente.BaseAddress = destino;
        cliente.Timeout = TimeSpan.FromSeconds(2);
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
}
else
{
    builder.Services.AddSingleton<IProveedorMensajes>(servicios =>
        servicios.GetRequiredService<ProveedorMensajesSimulado>());
}

builder.Services.AddScoped<NotificacionAdapter>();
// Circuit state is shared across requests within this application instance.
builder.Services.AddSingleton<CircuitoNotificaciones>();
// Both channels implement the contract used by the observer.
switch (builder.Configuration["Notificaciones:Canal"] ?? "Adapter")
{
    case "Adapter":
        builder.Services.AddScoped<INotificadorCompra>(servicios => servicios.GetRequiredService<NotificacionAdapter>());
        break;
    case "Consola":
        builder.Services.AddScoped<INotificadorCompra, NotificadorConsola>();
        break;
    default:
        throw new InvalidOperationException("Notificaciones:Canal must be Adapter or Consola.");
}
builder.Services.AddScoped<CompraService>();
// The controller receives the proxy as the purchase entry point.
builder.Services.AddScoped<ICompraService, CompraProxy>();

var app = builder.Build();
if (asignarAdministrador)
{
    Environment.ExitCode = await AdministracionCuentas.AsignarRolAsync(app.Services, args[1]);
    await app.DisposeAsync();
    return;
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{

    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture("en-US"),
    SupportedCultures = [new("en-US"), new("es-EC")],
    SupportedUICultures = [new("en-US"), new("es-EC")],
    RequestCultureProviders = [new CookieRequestCultureProvider(), new CustomRequestCultureProvider(context =>
        Task.FromResult<ProviderCultureResult?>(context.Request.Path.StartsWithSegments("/api") &&
            context.Request.Headers.AcceptLanguage.ToString().StartsWith("es", StringComparison.OrdinalIgnoreCase)
            ? new ProviderCultureResult("en-US", "es-EC") : null))]
});
app.UseMiddleware<ManejoErroresHttp>();
app.UseStatusCodePages(contexto => ManejoErroresHttp.ResponderEstadoApiAsync(contexto.HttpContext));
app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api"), branch =>
    branch.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}"));
app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();
app.MapControllers();
app.MapRazorPages();

if (app.Environment.IsDevelopment())
{
    // Exposes a controlled failure to verify the 500 response and internal diagnostics.
    app.MapGet("/api/laboratorio/error-inesperado",
        static IResult () => throw new InvalidOperationException("Unexpected laboratory test failure."));

    app.MapGet("/api/administracion/pedidos", async (
        PedidosPostgres pedidos, HttpContext contexto, CancellationToken cancellationToken) =>
    {
        var pagina = await pedidos.ListarAsync(1, null, cancellationToken);
        contexto.Response.Headers.CacheControl = "no-store";
        return Results.Ok(pagina.Pedidos.Select(pedido => new { pedido.Id, pedido.Estado, pedido.Unidades, pedido.Total }));
    }).RequireAuthorization(AutenticacionLaboratorio.Politica);
}

if (app.Environment.IsDevelopment() && proveedorHttp)
{
    app.MapPost("/api/notificaciones/prueba", async (NotificacionAdapter adapter, CancellationToken cancellationToken) =>
    {
        await adapter.EnviarPruebaAsync(cancellationToken);
        return Results.Ok(new { aceptado = true });
    });
}

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Libros}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
