using System.Net.Http.Json;
using System.Text.Json.Nodes;
using IBUY.BD.Datos.Entity;
using IBUY.Repository.Repositorios;
using IBUY.Server.Controllers;
using IBUY.Server.Seguridad;
using IBUY.Shared.DTO;
using Microsoft.EntityFrameworkCore;
using Proyecto2026.BD.Datos;

var nombreBase = $"IBUY_Verificacion_{Guid.NewGuid():N}";
var conexion = $"Server=(localdb)\\MSSQLLocalDB;Database={nombreBase};Trusted_Connection=True;TrustServerCertificate=True";
var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(conexion));
builder.Services.AddScoped(typeof(IRepositorio<>), typeof(Repositorio<>));
builder.Services.AddScoped<IUsuarioRepositorio, UsuarioRepositorio>();
builder.Services.AddScoped<IPermisosUsuario, PermisosUsuario>();
builder.Services.AddControllers().AddApplicationPart(typeof(DepositoController).Assembly);
await using var app = builder.Build();
app.Use(async (contexto, siguiente) =>
{
    try { await siguiente(); }
    catch { contexto.Response.StatusCode = 500; }
});
app.MapControllers();
await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(conexion).Options);
try
{
    Exigir(await db.Database.EnsureCreatedAsync(), "La base de verificación debe ser nueva.");
    var empresas = new[] { new Empresa { RazonSocial = "A", Rubro = "Obra", Cuit = "20123456789", Email = "a@prueba.test" },
        new Empresa { RazonSocial = "B", Rubro = "Obra", Cuit = "20987654321", Email = "b@prueba.test" } };
    db.Empresas.AddRange(empresas);
    await db.SaveChangesAsync();
    var usuarios = new[] { CrearUsuario(Roles.Ventas, true), CrearUsuario(Roles.EncargadoDeposito, true),
        CrearUsuario(Roles.SuperAdmin, true), CrearUsuario(Roles.Ventas, false) };
    db.Usuarios.AddRange(usuarios);
    await db.SaveChangesAsync();
    await app.StartAsync();
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
    var empresa = empresas[0].Id;
    var otraEmpresa = empresas[1].Id;
    var clave = Guid.NewGuid().ToString("N");

    JsonObject Pedido(int? empresaId = null) => new()
    {
        ["deposito"] = new JsonObject { ["nombre"] = "Nuevo", ["tipo"] = "Central", ["direccion"] = "Calle 1", ["empresaId"] = empresaId ?? empresa },
        ["responsable"] = new JsonObject { ["nombre"] = "Responsable", ["email"] = "nuevo@prueba.test", ["contrasena"] = clave }
    };
    async Task<int> Enviar(JsonObject pedido, int? usuario, int esperado, string ruta = "api/deposito/con-responsable")
    {
        using var mensaje = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = JsonContent.Create(pedido) };
        if (usuario.HasValue) mensaje.Headers.Add(IPermisosUsuario.Encabezado, usuario.ToString());
        using var respuesta = await http.SendAsync(mensaje);
        Exigir((int)respuesta.StatusCode == esperado, $"{ruta}: esperado {esperado}, recibido {(int)respuesta.StatusCode}.");
        return esperado == 200 ? await respuesta.Content.ReadFromJsonAsync<int>() : 0;
    }
    async Task SinCambios(JsonObject pedido, int? usuario, int estado)
    {
        var antes = (await db.Usuarios.CountAsync(), await db.Depositos.CountAsync());
        await Enviar(pedido, usuario, estado);
        Exigir(antes == (await db.Usuarios.CountAsync(), await db.Depositos.CountAsync()), "La operación rechazada dejó registros parciales.");
    }

    await SinCambios(Pedido(), null, 401);
    await SinCambios(Pedido(), int.MaxValue, 401);
    await SinCambios(Pedido(), usuarios[3].Id, 401);
    await SinCambios(Pedido(), usuarios[1].Id, 403);
    await SinCambios(Pedido(otraEmpresa), usuarios[0].Id, 403);
    var invalido = Pedido();
    invalido["responsable"]!["email"] = "invalido";
    await SinCambios(invalido, usuarios[0].Id, 400);
    invalido = Pedido();
    invalido["responsable"]!["contrasena"] = "";
    await SinCambios(invalido, usuarios[0].Id, 400);
    invalido = Pedido();
    invalido["responsable"] = null;
    await SinCambios(invalido, usuarios[0].Id, 400);
    invalido = Pedido();
    invalido["deposito"] = null;
    await SinCambios(invalido, usuarios[0].Id, 400);
    invalido = Pedido();
    invalido["responsable"]!["nombre"] = new string('X', 101);
    await SinCambios(invalido, usuarios[0].Id, 400);
    invalido = Pedido();
    invalido["deposito"]!["usuarioResponsableId"] = usuarios[0].Id;
    await SinCambios(invalido, usuarios[0].Id, 400);
    invalido = Pedido();
    invalido["deposito"]!["nombre"] = "";
    await SinCambios(invalido, usuarios[0].Id, 400);
    await SinCambios(Pedido(int.MaxValue), usuarios[2].Id, 400);
    var duplicado = Pedido();
    duplicado["responsable"]!["email"] = usuarios[0].Email.ToUpperInvariant();
    await SinCambios(duplicado, usuarios[0].Id, 400);

    var valido = Pedido();
    valido["responsable"]!["rol"] = Roles.SuperAdmin;
    valido["responsable"]!["estado"] = false;
    valido["responsable"]!["empresaId"] = otraEmpresa;
    var id = await Enviar(valido, usuarios[0].Id, 200);
    var deposito = await db.Depositos.AsNoTracking().SingleAsync(d => d.Id == id);
    var responsable = await db.Usuarios.AsNoTracking().SingleAsync(u => u.Id == deposito.UsuarioResponsableId);
    Exigir(responsable.Rol == Roles.EncargadoDeposito && responsable.Estado && responsable.EmpresaId == empresa
        && deposito.EmpresaId == empresa && HashContrasenas.Verificar(clave, responsable.Contrasena)
        && responsable.Contrasena != clave, "Rol, estado, empresa, enlace o hash incorrecto.");
    await SinCambios(Pedido(), usuarios[0].Id, 400);

    var super = Pedido(otraEmpresa);
    super["responsable"]!["email"] = "super@prueba.test";
    await Enviar(super, usuarios[2].Id, 200);
    var comun = new JsonObject { ["nombre"] = "Existente", ["tipo"] = "Central", ["direccion"] = "Calle 2", ["empresaId"] = empresa,
        ["usuarioResponsableId"] = responsable.Id };
    var existenteId = await Enviar(comun, usuarios[0].Id, 200, "api/deposito");
    comun["nombre"] = "Existente editado";
    comun["direccion"] = "Calle 3";
    comun["activo"] = false;
    using var editar = new HttpRequestMessage(HttpMethod.Put, $"api/deposito/{existenteId}") { Content = JsonContent.Create(comun) };
    editar.Headers.Add(IPermisosUsuario.Encabezado, usuarios[0].Id.ToString());
    using var edicion = await http.SendAsync(editar);
    Exigir(edicion.IsSuccessStatusCode && await edicion.Content.ReadFromJsonAsync<bool>(), "La edición existente debe devolver true.");
    var editado = await db.Depositos.AsNoTracking().SingleAsync(d => d.Id == existenteId);
    Exigir(editado.Nombre == "Existente editado" && editado.Direccion == "Calle 3" && editado.Tipo == "Central"
        && !editado.Activo && editado.EmpresaId == empresa && editado.UsuarioResponsableId == responsable.Id,
        "La edición debe persistir los campos y conservar la empresa y el responsable seleccionados.");
    await Enviar(new JsonObject { ["nombre"] = "Sin depósito", ["email"] = "sin@prueba.test", ["contrasena"] = clave,
        ["rol"] = Roles.EncargadoDeposito, ["empresaId"] = empresa, ["depositoIds"] = new JsonArray() }, usuarios[0].Id, 400, "api/usuario");

    // Las solicitudes simultáneas comparten email: solo una puede crear el par completo.
    var antesConcurrente = (await db.Usuarios.CountAsync(), await db.Depositos.CountAsync());
    async Task<(int Estado, int Id, int Indice)> CrearConcurrente(int indice)
    {
        var pedido = Pedido();
        pedido["responsable"]!["email"] = "concurrente@prueba.test";
        pedido["deposito"]!["nombre"] = $"Concurrente-{indice}";
        using var mensaje = new HttpRequestMessage(HttpMethod.Post, "api/deposito/con-responsable") { Content = JsonContent.Create(pedido) };
        mensaje.Headers.Add(IPermisosUsuario.Encabezado, usuarios[0].Id.ToString());
        using var respuesta = await http.SendAsync(mensaje);
        var estado = (int)respuesta.StatusCode;
        Exigir(estado is 200 or 400 or 409, $"Creación concurrente: estado inesperado {estado}.");
        if (estado != 200)
        {
            var texto = await respuesta.Content.ReadAsStringAsync();
            Exigir(texto.Contains(estado == 400 ? "Ya existe un usuario registrado con ese email." : "Vuelva a intentar guardar."),
                "La respuesta concurrente debe explicar el duplicado o indicar un reintento controlado.");
        }
        return (estado, estado == 200 ? await respuesta.Content.ReadFromJsonAsync<int>() : 0, indice);
    }
    var concurrentes = await Task.WhenAll(Enumerable.Range(0, 4).Select(CrearConcurrente));
    var exitosos = concurrentes.Where(r => r.Estado == 200).ToArray();
    Exigir(exitosos.Length == 1, "Debe crearse exactamente un par para el email concurrente.");
    var responsableConcurrente = await db.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "concurrente@prueba.test");
    var depositoConcurrente = await db.Depositos.AsNoTracking().SingleAsync(d => d.Nombre.StartsWith("Concurrente-"));
    Exigir((await db.Usuarios.CountAsync(), await db.Depositos.CountAsync()) == (antesConcurrente.Item1 + 1, antesConcurrente.Item2 + 1)
        && depositoConcurrente.Id == exitosos[0].Id && depositoConcurrente.Nombre == $"Concurrente-{exitosos[0].Indice}"
        && depositoConcurrente.UsuarioResponsableId == responsableConcurrente.Id && depositoConcurrente.EmpresaId == empresa
        && responsableConcurrente.EmpresaId == empresa && responsableConcurrente.Estado && responsableConcurrente.Rol == Roles.EncargadoDeposito,
        "La concurrencia no debe dejar duplicados ni registros huérfanos.");

    // La segunda escritura falla en SQL después de insertar al usuario; debe revertirse todo.
    await db.Database.ExecuteSqlRawAsync("ALTER TABLE [Depositos] ADD CONSTRAINT [CK_Verificacion_Fallo] CHECK ([Nombre] <> N'Fallo')");
    var fallo = Pedido();
    fallo["deposito"]!["nombre"] = "Fallo";
    fallo["responsable"]!["email"] = "rollback@prueba.test";
    await SinCambios(fallo, usuarios[0].Id, 500);
    Console.WriteLine("GREEN: autorización, validación anidada, duplicados, rol/hash/enlace, edición, concurrencia e integridad transaccional.");

    Usuario CrearUsuario(string rol, bool activo) => new()
    {
        Nombre = rol, Email = $"{Guid.NewGuid():N}@prueba.test", Contrasena = "no-utilizada", Rol = rol, Estado = activo, EmpresaId = empresas[0].Id
    };
}
finally
{
    await app.StopAsync();
    await db.Database.EnsureDeletedAsync();
}

static void Exigir(bool condicion, string mensaje)
{
    if (!condicion) throw new InvalidOperationException(mensaje);
}
