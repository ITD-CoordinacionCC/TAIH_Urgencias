using Urgencias.Application.ModulosExternos;
using Urgencias.Application.ModulosExternos.Contratos;
using Urgencias.Domain.Enums;

namespace Urgencias.Infrastructure.ModulosExternos.Simulados;

/// <summary>
/// SIMULADO. Acepta todos los estudios y, al consultarlos, entrega un resultado de ejemplo.
/// </summary>
public sealed class ImagenologiaClienteSimulado : ModuloExternoSimuladoBase<SolicitudEstudioImagen>, IImagenologiaCliente
{
    public ImagenologiaClienteSimulado()
        : base(DepartamentoExterno.Imagenologia, "IMG")
    {
    }

    protected override string? GenerarResultado() =>
        "Resultado simulado del estudio. Se reemplaza cuando exista la API de Imagenología.";
}
