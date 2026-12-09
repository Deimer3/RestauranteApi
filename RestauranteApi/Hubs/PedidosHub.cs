using Microsoft.AspNetCore.SignalR;

namespace RestauranteApi.Hubs
{
    public class PedidosHub : Hub
    {
        // Por ahora queda vacío. Desde los controladores usaremos
        // IHubContext<PedidosHub> para enviar eventos en tiempo real
        // como "NuevoPedido" o "EstadoActualizado".
    }
}