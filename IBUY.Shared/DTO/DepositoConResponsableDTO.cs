using System.ComponentModel.DataAnnotations;

namespace IBUY.Shared.DTO
{
    public class DepositoConResponsableDTO
    {
        [Required(ErrorMessage = "Los datos del depósito son obligatorios.")]
        public DepositoDTO Deposito { get; set; } = null!;

        [Required(ErrorMessage = "Los datos del nuevo responsable son obligatorios.")]
        public NuevoResponsableDTO Responsable { get; set; } = null!;
    }
}
