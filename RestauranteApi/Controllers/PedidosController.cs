using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RestauranteApi.Data;
using RestauranteApi.DTOs;
using RestauranteApi.Hubs;
using RestauranteApi.Models;
using Microsoft.AspNetCore.Authorization;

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
                        d.Estado,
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
                return BadRequest("El pedido debe contener al menos un plato.");

            // 1. Calcular los nuevos detalles y su subtotal
            var nuevosDetalles = new List<PedidoDetalle>();
            decimal totalAdicional = 0;
            int tiempoMaxPreparacion = 0;

            foreach (var item in dto.Detalles)
            {
                var plato = await _context.Platos.FindAsync(item.PlatoId);
                if (plato == null || !plato.Disponible)
                    return BadRequest($"El plato con ID {item.PlatoId} no existe o está agotado.");

                var subtotal = plato.Valor * item.Cantidad;
                totalAdicional += subtotal;

                if (plato.TiempoPreparacionMin > tiempoMaxPreparacion)
                    tiempoMaxPreparacion = plato.TiempoPreparacionMin;

                nuevosDetalles.Add(new PedidoDetalle
                {
                    PlatoId = plato.Id,
                    Cantidad = item.Cantidad,
                    PrecioUnitario = plato.Valor,
                    ComponentesExcluidos = item.ComponentesExcluidos ?? new List<string>(),
                    Observaciones = item.Observaciones
                });
            }

            // 2. Si es en mesa, buscar si ya existe una factura activa (la más antigua sin pagar ni cancelar)
            if (!dto.EsParaLlevar && dto.MesaId.HasValue)
            {
                var pedidoExistente = await _context.Pedidos
                    .Include(p => p.Detalles)
                    .Where(p => p.MesaId == dto.MesaId.Value
                                && p.Estado != EstadoPedido.Pagado
                                && p.Estado != EstadoPedido.Cancelado)
                    .OrderBy(p => p.HoraCreacion)
                    .FirstOrDefaultAsync();

                if (pedidoExistente != null)
                {
                    foreach (var detalle in nuevosDetalles)
                    {
                        detalle.PedidoId = pedidoExistente.Id;
                        pedidoExistente.Detalles.Add(detalle);
                    }

                    pedidoExistente.Total += totalAdicional;
                    // Vuelve a EnPreparacion para que Cocina vea los nuevos platos
                    pedidoExistente.Estado = EstadoPedido.EnPreparacion;
                    pedidoExistente.HoraEstimadaEntrega = DateTime.UtcNow.AddMinutes(tiempoMaxPreparacion);

                    await _context.SaveChangesAsync();

                    // Avisa a Cocina (con sonido) y a Meseros en tiempo real
                    await _hub.Clients.All.SendAsync("NuevoPedido", pedidoExistente.Id);

                    return Ok(new
                    {
                        id = pedidoExistente.Id,
                        estado = pedidoExistente.Estado.ToString(),
                        horaEstimadaEntrega = pedidoExistente.HoraEstimadaEntrega,
                        total = pedidoExistente.Total,
                        agregadoACuentaExistente = true
                    });
                }
            }

            // 3. Si no había cuenta activa (o es Para llevar), crear un pedido nuevo
            if (!dto.EsParaLlevar && dto.MesaId.HasValue)
            {
                var mesa = await _context.Mesas.FindAsync(dto.MesaId.Value);
                if (mesa == null) return NotFound("La mesa no existe.");
                mesa.Estado = EstadoMesa.Ocupada;
            }

            var nuevoPedido = new Pedido
            {
                MesaId = dto.EsParaLlevar ? null : dto.MesaId,
                EsParaLlevar = dto.EsParaLlevar,
                NombreCliente = dto.NombreCliente,
                TurnoId = dto.TurnoId,
                MeseroCreadorId = dto.MeseroId,
                MeseroResponsableId = dto.MeseroId,
                Estado = EstadoPedido.EnPreparacion,
                HoraCreacion = DateTime.UtcNow,
                HoraEstimadaEntrega = DateTime.UtcNow.AddMinutes(tiempoMaxPreparacion),
                Total = totalAdicional,
                Detalles = nuevosDetalles
            };

            _context.Pedidos.Add(nuevoPedido);
            await _context.SaveChangesAsync();

            await _hub.Clients.All.SendAsync("NuevoPedido", nuevoPedido.Id);

            return CreatedAtAction(nameof(GetPedidosActivos), new { id = nuevoPedido.Id }, new
            {
                id = nuevoPedido.Id,
                estado = nuevoPedido.Estado.ToString(),
                horaEstimadaEntrega = nuevoPedido.HoraEstimadaEntrega,
                total = nuevoPedido.Total,
                agregadoACuentaExistente = false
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
        [HttpPatch("detalles/{detalleId}/estado")]
        public async Task<IActionResult> CambiarEstadoDetalle(int detalleId, [FromBody] CambiarEstadoDetalleDto dto)
        {
            var estadosValidos = new[] { "EnPreparacion", "Listo", "Entregado", "Cancelado" };
            if (!estadosValidos.Contains(dto.NuevoEstado))
                return BadRequest("Estado inválido. Usa: EnPreparacion, Listo, Entregado o Cancelado.");

            var detalle = await _context.Set<PedidoDetalle>()
                .Include(d => d.Pedido)
                    .ThenInclude(p => p.Detalles)
                .Include(d => d.Pedido)
                    .ThenInclude(p => p.Mesa)
                .FirstOrDefaultAsync(d => d.Id == detalleId);

            if (detalle == null)
                return NotFound("Plato del pedido no encontrado.");

            detalle.Estado = dto.NuevoEstado;

            var pedido = detalle.Pedido;
            var activos = pedido.Detalles.Where(d => d.Estado != "Cancelado").ToList();

            // Recalcular total solo con platos no cancelados
            pedido.Total = activos.Sum(d => d.PrecioUnitario * d.Cantidad);

            // Recalcular estado general de la cuenta
            if (!activos.Any())
            {
                pedido.Estado = EstadoPedido.Cancelado;
                if (pedido.Mesa != null)
                    pedido.Mesa.Estado = EstadoMesa.Disponible;
            }
            else if (activos.All(d => d.Estado == "Entregado"))
            {
                pedido.Estado = EstadoPedido.Entregado;
            }
            else if (activos.All(d => d.Estado == "Listo" || d.Estado == "Entregado"))
            {
                pedido.Estado = EstadoPedido.Listo;
            }
            else
            {
                pedido.Estado = EstadoPedido.EnPreparacion;
            }

            await _context.SaveChangesAsync();
            await _hub.Clients.All.SendAsync("EstadoActualizado", pedido.Id);

            return Ok(new
            {
                detalleId = detalle.Id,
                estadoDetalle = detalle.Estado,
                estadoPedido = pedido.Estado.ToString(),
                total = pedido.Total
            });
        }
        [HttpPatch("{id}/cancelar")]
        public async Task<IActionResult> CancelarPedido(int id)
        {
            var pedido = await _context.Pedidos
                .Include(p => p.Detalles)
                .Include(p => p.Mesa)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (pedido == null)
                return NotFound("Pedido no encontrado.");

            if (pedido.Estado == EstadoPedido.Pagado)
                return BadRequest("No se puede cancelar un pedido que ya fue pagado.");

            // Nueva regla: si ya se entregó al menos un plato, no se puede cancelar la cuenta
            if (pedido.Detalles.Any(d => d.Estado == "Entregado"))
                return BadRequest("No se puede cancelar el pedido porque ya tiene platos entregados. Cancela solo los platos pendientes y cobra los entregados.");

            foreach (var d in pedido.Detalles)
                d.Estado = "Cancelado";

            pedido.Estado = EstadoPedido.Cancelado;
            pedido.Total = 0;

            if (pedido.Mesa != null)
                pedido.Mesa.Estado = EstadoMesa.Disponible;

            await _context.SaveChangesAsync();
            await _hub.Clients.All.SendAsync("EstadoActualizado", pedido.Id);

            return Ok(new { id = pedido.Id, estado = pedido.Estado.ToString() });
        }
    }
}
