using IBUY.BD.Datos.Entity;
using Microsoft.EntityFrameworkCore;
using Proyecto2026.BD.Datos;

namespace IBUY.Repository.Repositorios
{
    public class UsuarioRepositorio : Repositorio<Usuario>, IUsuarioRepositorio
    {
        public UsuarioRepositorio(AppDbContext context) : base(context)
        {
        }

        public async Task<Usuario> InsertarConDepositos(Usuario usuario, List<int> depositoIds)
        {
            await using var tx = await context.Database.BeginTransactionAsync();

            await context.Set<Usuario>().AddAsync(usuario);
            await context.SaveChangesAsync();

            var depositos = await context.Set<Deposito>()
                .Where(d => depositoIds.Contains(d.Id))
                .ToListAsync();

            foreach (var deposito in depositos)
            {
                deposito.UsuarioResponsableId = usuario.Id;
            }

            await context.SaveChangesAsync();

            await tx.CommitAsync();

            return usuario;
        }

        public async Task<bool> ActualizarConDepositos(Usuario usuario, List<int> depositoIds)
        {
            if (!await Existe(usuario.Id))
            {
                return false;
            }

            await using var tx = await context.Database.BeginTransactionAsync();

            context.Set<Usuario>().Update(usuario);
            await context.SaveChangesAsync();

            var depositosActuales = await context.Set<Deposito>()
                .Where(d => d.UsuarioResponsableId == usuario.Id)
                .ToListAsync();

            foreach (var deposito in depositosActuales.Where(d => !depositoIds.Contains(d.Id)))
            {
                deposito.UsuarioResponsableId = null;
            }

            var depositosNuevos = await context.Set<Deposito>()
                .Where(d => depositoIds.Contains(d.Id))
                .ToListAsync();

            foreach (var deposito in depositosNuevos)
            {
                deposito.UsuarioResponsableId = usuario.Id;
            }

            await context.SaveChangesAsync();

            await tx.CommitAsync();

            return true;
        }

        public async Task<List<int>> ObtenerDepositoIds(int usuarioId)
        {
            return await context.Set<Deposito>()
                .Where(d => d.UsuarioResponsableId == usuarioId)
                .Select(d => d.Id)
                .ToListAsync();
        }

        public async Task<Usuario?> SelectPorEmail(string email)
        {
            // SQL Server usa por defecto una collation insensible a mayusculas, asi que la igualdad
            // traducida por EF ya ignora el caso y se resuelve en la base sin traer todos los usuarios.
            return await context.Set<Usuario>().FirstOrDefaultAsync(u => u.Email == email);
        }

        /// <summary>
        /// Crea la empresa y su primer usuario en una sola transacción: si falla el usuario,
        /// no queda una empresa sin nadie que pueda ingresar.
        /// </summary>
        public async Task<Usuario> RegistrarConEmpresa(Empresa empresa, Usuario usuario)
        {
            await using var tx = await context.Database.BeginTransactionAsync();

            await context.Set<Empresa>().AddAsync(empresa);
            await context.SaveChangesAsync();

            usuario.EmpresaId = empresa.Id;
            await context.Set<Usuario>().AddAsync(usuario);
            await context.SaveChangesAsync();

            await tx.CommitAsync();

            return usuario;
        }

        public async Task<bool> ExisteConRol(string rol)
        {
            return await context.Set<Usuario>().AnyAsync(u => u.Rol == rol);
        }

        public async Task<Deposito?> InsertarConNuevoDeposito(Usuario usuario, Deposito deposito)
        {
            // La comprobación de email y ambas escrituras comparten la misma transacción y contexto.
            await using var tx = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            if (await SelectPorEmail(usuario.Email) is not null)
            {
                return null;
            }

            await context.Set<Usuario>().AddAsync(usuario);
            await context.SaveChangesAsync();

            deposito.UsuarioResponsableId = usuario.Id;
            await context.Set<Deposito>().AddAsync(deposito);
            await context.SaveChangesAsync();
            await tx.CommitAsync();

            return deposito;
        }
    }
}
