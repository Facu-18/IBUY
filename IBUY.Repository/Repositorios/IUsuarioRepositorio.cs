using IBUY.BD.Datos.Entity;

namespace IBUY.Repository.Repositorios
{
    public interface IUsuarioRepositorio : IRepositorio<Usuario>
    {
        Task<Usuario> InsertarConDepositos(Usuario usuario, List<int> depositoIds);

        Task<bool> ActualizarConDepositos(Usuario usuario, List<int> depositoIds);

        Task<List<int>> ObtenerDepositoIds(int usuarioId);

        Task<Usuario?> SelectPorEmail(string email);

        Task<Usuario> RegistrarConEmpresa(Empresa empresa, Usuario usuario);

        /// <summary>Crea ambos registros o ninguno; null indica que el email ya está registrado.</summary>
        Task<Deposito?> InsertarConNuevoDeposito(Usuario usuario, Deposito deposito);

        Task<bool> ExisteConRol(string rol);
    }
}
