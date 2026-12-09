using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RestauranteApi.Data;
using RestauranteApi.DTOs;
using RestauranteApi.Hubs;
using RestauranteApi.Models;

namespace RestauranteApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PedidosController : ControllerBase
    {
        private readonly RestauranteDbContext _context;
        private readonly IHubContext<PedidosHub> _hub;

        public PedidosController(RestauranteDbContext context, IHubContext<PedidosHub> hub)
        {
            _context = context;
            _hub = hub;
        }

        // GET: api/pedidos/activos
        [HttpGet("activos")]
        public async Task<IActionResult> GetPedidosActivos()
        {
            var pedidos = await _context.Pedidos
                .Include(p => p.Mesa)
                .Include(p => p.MeseroCreador)
                .Include(p => p.MeseroResponsable)
                .Include(p => p.Detalles).ThenInclude(d => d.Plato)
                .Where(p => p.Estado != EstadoPedido.Pagado && p.Estado != EstadoPedido.Cancelado)
                .OrderBy(p => p.HoraCreacion)
                .Select(p => new
                {
                    p.Id,
                    Mesa = p.Mesa != null ? p.Mesa.Numero : "Para llevar",
                    p.EsParaLlevar,
                    p.NombreCliente,
                    p.Estado,
                    p.HoraCreacion,
                    p.HoraEstimadaEntrega,
                    p.Total,
                    MeseroVenta = p.MeseroCreador!.Nombre,
                    MeseroActual = p.MeseroResponsable!.Nombre,
                    Detalles = p.Detalles.Select(d => new
                    {
                        d.Id,
                        Plato = d.Plato!.Nombre,
                        d.Cantidad,
                        d.PrecioUnitario,
                        d.Subtotal,
                        d.ComponentesExcluidos,
                        d.Observaciones
                    })
                })
                .ToListAsync();

            return Ok(pedidos);
        }

        // POST: api/pedidos
        [HttpPost]
        public async Task<IActionResult> CrearPedido([FromBody] CrearPedidoDto dto)
        {
            if (dto.Detalles == null || !dto.Detalles.Any())
                return BadRequest("El pedido debe incluir al menos un plato.");

            var platoIds = dto.Detalles.Select(d => d.PlatoId).Distinct().ToList();
            var platosDb = await _context.Platos.Where(p => platoIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

            if (platosDb.Count != platoIds.Count)
                return BadRequest("Uno o más platos no existen.");

            int maxTiempoMin = 0;
            decimal totalPedido = 0;
            var detalles = new List<PedidoDetalle>();

            foreach (var item in dto.Detalles)
            {
                var plato = platosDb[item.PlatoId];
                if (!plato.Disponible)
                    return BadRequest($"El plato '{plato.Nombre}' está agotado.");

                if (plato.TiempoPreparacionMin > maxTiempoMin)
                    maxTiempoMin = plato.TiempoPreparacionMin;

                totalPedido += plato.Valor * item.Cantidad;

                detalles.Add(new PedidoDetalle
                {
                    PlatoId = plato.Id,
                    Cantidad = item.Cantidad,
                    PrecioUnitario = plato.Valor,
                    ComponentesExcluidos = item.ComponentesExcluidos ?? new List<string>(),
                    Observaciones = item.Observaciones
                });
            }

            var ahora = DateTime.UtcNow;
            var pedido = new Pedido
            {
                MesaId = dto.EsParaLlevar ? null : dto.MesaId,
                EsParaLlevar = dto.EsParaLlevar,
                NombreCliente = dto.NombreCliente,
                TurnoId = dto.TurnoId,
                MeseroCreadorId = dto.MeseroId,
                MeseroResponsableId = dto.MeseroId,
                Estado = EstadoPedido.EnPreparacion,
                HoraCreacion = ahora,
                HoraEstimadaEntrega = ahora.AddMinutes(maxTiempoMin),
                Total = totalPedido,
                Detalles = detalles
            };

            if (!dto.EsParaLlevar && dto.MesaId.HasValue)
            {
                var mesa = await _context.Mesas.FindAsync(dto.MesaId.Value);
                if (mesa == null) return BadRequest("Mesa no encontrada.");
                mesa.Estado = EstadoMesa.Ocupada;
            }

            _context.Pedidos.Add(pedido);
            await _context.SaveChangesAsync();

            // Avisar en tiempo real a cocina y caja
            await _hub.Clients.All.SendAsync("NuevoPedido", new { pedido.Id, pedido.MesaId, pedido.Total, pedido.HoraEstimadaEntrega });

            return CreatedAtAction(nameof(GetPedidosActivos), new { id = pedido.Id }, new
            {
                pedido.Id,
                pedido.Estado,
                pedido.HoraEstimadaEntrega,
                pedido.Total
            });
        }

        // PATCH: api/pedidos/1/estado
        [HttpPatch("{id}/estado")]
        public async Task<IActionResult> CambiarEstado(int id, [FromBody] CambiarEstadoPedidoDto dto)
        {
            var pedido = await _context.Pedidos.FindAsync(id);
            if (pedido == null) return NotFound("Pedido no encontrado.");

            pedido.Estado = dto.NuevoEstado;

            if (dto.NuevoEstado == EstadoPedido.Listo) pedido.HoraListo = DateTime.UtcNow;
            if (dto.NuevoEstado == EstadoPedido.Entregado) pedido.HoraEntrega = DateTime.UtcNow;
            if (dto.NuevoEstado == EstadoPedido.Cancelado) pedido.MotivoCancelacion = dto.MotivoCancelacion;

            if (dto.NuevoEstado == EstadoPedido.Pagado)
            {
                if (dto.MetodoPago == null) return BadRequest("Debes indicar el método de pago.");
                pedido.HoraPago = DateTime.UtcNow;
                pedido.MetodoPago = dto.MetodoPago;
            }

            // Liberar mesa si el pedido se pagó o canceló y no hay otros pedidos activos en esa mesa
            if ((dto.NuevoEstado == EstadoPedido.Pagado || dto.NuevoEstado == EstadoPedido.Cancelado) && pedido.MesaId.HasValue)
            {
                bool hayOtrosActivos = await _context.Pedidos.AnyAsync(p =>
                    p.MesaId == pedido.MesaId && p.Id != pedido.Id &&
                    p.Estado != EstadoPedido.Pagado && p.Estado != EstadoPedido.Cancelado);

                if (!hayOtrosActivos)
                {
                    var mesa = await _context.Mesas.FindAsync(pedido.MesaId.Value);
                    if (mesa != null) mesa.Estado = EstadoMesa.Disponible;
                }
            }

            await _context.SaveChangesAsync();

            // Avisar en tiempo real a todas las pantallas
            await _hub.Clients.All.SendAsync("EstadoActualizado", new { pedido.Id, pedido.Estado });

            return Ok(new { pedido.Id, pedido.Estado, pedido.Total, pedido.MetodoPago });
        }
    }
}