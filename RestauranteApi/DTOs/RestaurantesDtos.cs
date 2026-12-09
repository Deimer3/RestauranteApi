using RestauranteApi.Models;

namespace RestauranteApi.DTOs
{
    public record AbrirTurnoDto(string PinAcceso);

    public record RelevoTurnoDto(string PinSaliente, string PinEntrante, string? ObservacionesCierre);

    public record DetallePedidoInputDto(
        int PlatoId,
        int Cantidad,
        List<string> ComponentesExcluidos,
        string? Observaciones
    );

    public record CrearPedidoDto(
        int? MesaId,
        bool EsParaLlevar,
        string? NombreCliente,
        int TurnoId,
        int MeseroId,
        List<DetallePedidoInputDto> Detalles
    );

    public record CambiarEstadoPedidoDto(
        EstadoPedido NuevoEstado,
        MetodoPago? MetodoPago,
        string? MotivoCancelacion
    );
}