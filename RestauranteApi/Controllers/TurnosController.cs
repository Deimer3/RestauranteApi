using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestauranteApi.Data;
using RestauranteApi.DTOs;
using RestauranteApi.Models;

namespace RestauranteApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TurnosController : ControllerBase
    {
        private readonly RestauranteDbContext _context;

        public TurnosController(RestauranteDbContext context)
        {
            _context = context;
        }

        // POST: api/turnos/abrir
        [HttpPost("abrir")]
        public async Task<IActionResult> AbrirTurno([FromBody] AbrirTurnoDto dto)
        {
            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u => u.PinAcceso == dto.PinAcceso && u.Activo);

            if (usuario == null) return Unauthorized("PIN inválido o usuario inactivo.");

            var turnoAbierto = await _context.Turnos
                .FirstOrDefaultAsync(t => t.UsuarioId == usuario.Id && t.Estado == EstadoTurno.Abierto);

            if (turnoAbierto != null)
                return Ok(new { mensaje = "Ya tienes un turno abierto.", turno = turnoAbierto });

            var nuevoTurno = new Turno { UsuarioId = usuario.Id };
            _context.Turnos.Add(nuevoTurno);
            await _context.SaveChangesAsync();

            return Ok(new { mensaje = $"Turno abierto para {usuario.Nombre}", turno = nuevoTurno });
        }

        // POST: api/turnos/relevo
        [HttpPost("relevo")]
        public async Task<IActionResult> RelevoTurno([FromBody] RelevoTurnoDto dto)
        {
            var saliente = await _context.Usuarios.FirstOrDefaultAsync(u => u.PinAcceso == dto.PinSaliente && u.Activo);
            var entrante = await _context.Usuarios.FirstOrDefaultAsync(u => u.PinAcceso == dto.PinEntrante && u.Activo);

            if (saliente == null || entrante == null)
                return BadRequest("PIN de mesero saliente o entrante inválido.");

            if (saliente.Id == entrante.Id)
                return BadRequest("El mesero entrante debe ser diferente al saliente.");

            var turnoSaliente = await _context.Turnos
                .FirstOrDefaultAsync(t => t.UsuarioId == saliente.Id && t.Estado == EstadoTurno.Abierto);

            if (turnoSaliente == null)
                return BadRequest("El mesero saliente no tiene un turno abierto.");

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var turnoEntrante = await _context.Turnos
                    .FirstOrDefaultAsync(t => t.UsuarioId == entrante.Id && t.Estado == EstadoTurno.Abierto);

                if (turnoEntrante == null)
                {
                    turnoEntrante = new Turno { UsuarioId = entrante.Id };
                    _context.Turnos.Add(turnoEntrante);
                    await _context.SaveChangesAsync();
                }

                var pedidosActivos = await _context.Pedidos
                    .Where(p => p.MeseroResponsableId == saliente.Id &&
                                (p.Estado == EstadoPedido.EnPreparacion ||
                                 p.Estado == EstadoPedido.Listo ||
                                 p.Estado == EstadoPedido.Entregado))
                    .ToListAsync();

                foreach (var pedido in pedidosActivos)
                {
                    _context.RelevoPedidos.Add(new RelevoPedido
                    {
                        TurnoSalienteId = turnoSaliente.Id,
                        TurnoEntranteId = turnoEntrante.Id,
                        PedidoId = pedido.Id,
                        EstadoAlTransferir = pedido.Estado
                    });

                    pedido.MeseroResponsableId = entrante.Id;
                }

                var pedidosDelTurno = await _context.Pedidos
                    .Include(p => p.Detalles).ThenInclude(d => d.Plato)
                    .Where(p => p.TurnoId == turnoSaliente.Id && p.Estado != EstadoPedido.Cancelado)
                    .ToListAsync();

                turnoSaliente.TotalAlmuerzosVendidos = pedidosDelTurno
                    .SelectMany(p => p.Detalles)
                    .Where(d => d.Estado != "Cancelado" && d.Plato?.Categoria == CategoriaPlato.AlmuerzoDia)
                    .Sum(d => d.Cantidad);

                turnoSaliente.TotalRecaudado = pedidosDelTurno
                    .Where(p => p.Estado == EstadoPedido.Pagado)
                    .Sum(p => p.Total);

                turnoSaliente.UsuarioRelevoId = entrante.Id;
                turnoSaliente.Estado = EstadoTurno.Cerrado;
                turnoSaliente.FechaCierre = DateTime.UtcNow;
                turnoSaliente.ObservacionesCierre = dto.ObservacionesCierre;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return Ok(new
                {
                    mensaje = $"Relevo completado de {saliente.Nombre} a {entrante.Nombre}.",
                    pedidosTransferidos = pedidosActivos.Count,
                    resumenSaliente = new
                    {
                        turnoSaliente.TotalAlmuerzosVendidos,
                        turnoSaliente.TotalRecaudado
                    },
                    turnoEntranteId = turnoEntrante.Id
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return StatusCode(500, $"Error en el relevo de turno: {ex.Message}");
            }
        }

        // GET: api/turnos/{id}/resumen
        [HttpGet("{id}/resumen")]
        public async Task<IActionResult> ObtenerResumenTurno(int id)
        {
            var turno = await _context.Turnos
                .Include(t => t.Usuario)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (turno == null)
                return NotFound("Turno no encontrado.");

            var resumen = await ConstruirResumenTurnoAsync(turno);
            return Ok(resumen);
        }

        // POST: api/turnos/{id}/cerrar
        [HttpPost("{id}/cerrar")]
        public async Task<IActionResult> CerrarTurno(int id, [FromBody] CerrarTurnoDto? dto)
        {
            var turno = await _context.Turnos
                .Include(t => t.Usuario)
                .FirstOrDefaultAsync(t => t.Id == id);

            if (turno == null)
                return NotFound("Turno no encontrado.");

            if (turno.Estado == EstadoTurno.Cerrado)
                return BadRequest("Este turno ya se encuentra cerrado.");

            var pedidosPendientes = await _context.Pedidos
                .CountAsync(p => (p.TurnoId == turno.Id || p.MeseroResponsableId == turno.UsuarioId) &&
                                 (p.Estado == EstadoPedido.EnPreparacion ||
                                  p.Estado == EstadoPedido.Listo ||
                                  p.Estado == EstadoPedido.Entregado));

            if (pedidosPendientes > 0)
                return BadRequest($"No puedes cerrar el turno: aún hay {pedidosPendientes} pedido(s) activo(s) sin cobrar o cancelar.");

            var pedidosPagados = await _context.Pedidos
                .Include(p => p.Detalles).ThenInclude(d => d.Plato)
                .Where(p => p.TurnoId == turno.Id && p.Estado == EstadoPedido.Pagado)
                .ToListAsync();

            turno.TotalAlmuerzosVendidos = pedidosPagados
                .SelectMany(p => p.Detalles)
                .Where(d => d.Estado != "Cancelado" && d.Plato?.Categoria == CategoriaPlato.AlmuerzoDia)
                .Sum(d => d.Cantidad);

            turno.TotalRecaudado = pedidosPagados.Sum(p => p.Total);
            turno.Estado = EstadoTurno.Cerrado;
            turno.FechaCierre = DateTime.UtcNow;
            turno.ObservacionesCierre = dto?.ObservacionesCierre;

            await _context.SaveChangesAsync();

            var resumenFinal = await ConstruirResumenTurnoAsync(turno);
            return Ok(new
            {
                mensaje = $"Turno #{turno.Id} cerrado correctamente.",
                resumen = resumenFinal
            });
        }

        private async Task<object> ConstruirResumenTurnoAsync(Turno turno)
        {
            var pedidosDelTurno = await _context.Pedidos
                .Include(p => p.Detalles).ThenInclude(d => d.Plato)
                .Where(p => p.TurnoId == turno.Id)
                .ToListAsync();

            var pedidosActivosCount = await _context.Pedidos
                .CountAsync(p => (p.TurnoId == turno.Id || p.MeseroResponsableId == turno.UsuarioId) &&
                                 (p.Estado == EstadoPedido.EnPreparacion ||
                                  p.Estado == EstadoPedido.Listo ||
                                  p.Estado == EstadoPedido.Entregado));

            var pagados = pedidosDelTurno.Where(p => p.Estado == EstadoPedido.Pagado).ToList();
            var cancelados = pedidosDelTurno.Where(p => p.Estado == EstadoPedido.Cancelado).ToList();

            var platosCancelados = pedidosDelTurno
                .SelectMany(p => p.Detalles)
                .Where(d => d.Estado == "Cancelado")
                .Sum(d => d.Cantidad);

            var platosVendidos = pagados
                .SelectMany(p => p.Detalles)
                .Where(d => d.Estado != "Cancelado")
                .GroupBy(d => new
                {
                    d.PlatoId,
                    Nombre = d.Plato?.Nombre ?? "Plato",
                    Categoria = d.Plato?.Categoria.ToString() ?? ""
                })
                .Select(g => new
                {
                    platoId = g.Key.PlatoId,
                    nombre = g.Key.Nombre,
                    categoria = g.Key.Categoria,
                    cantidad = g.Sum(d => d.Cantidad),
                    subtotal = g.Sum(d => d.Subtotal > 0 ? d.Subtotal : d.PrecioUnitario * d.Cantidad)
                })
                .OrderByDescending(x => x.cantidad)
                .ToList();

            var totalAlmuerzos = pagados
                .SelectMany(p => p.Detalles)
                .Where(d => d.Estado != "Cancelado" && d.Plato?.Categoria == CategoriaPlato.AlmuerzoDia)
                .Sum(d => d.Cantidad);

            return new
            {
                turnoId = turno.Id,
                mesero = turno.Usuario?.Nombre ?? "Sin asignar",
                estado = turno.Estado.ToString(),
                fechaInicio = turno.FechaInicio,
                fechaCierre = turno.FechaCierre,
                observacionesCierre = turno.ObservacionesCierre,
                pedidosPendientes = pedidosActivosCount,
                puedeCerrar = pedidosActivosCount == 0 && turno.Estado == EstadoTurno.Abierto,
                cantidadPedidosPagados = pagados.Count,
                cantidadPedidosCancelados = cancelados.Count,
                cantidadPlatosCancelados = platosCancelados,
                totalAlmuerzosVendidos = totalAlmuerzos,
                totalRecaudado = pagados.Sum(p => p.Total),
                porMetodoPago = new
                {
                    efectivo = pagados.Where(p => p.MetodoPago == MetodoPago.Efectivo).Sum(p => p.Total),
                    transferencia = pagados.Where(p => p.MetodoPago == MetodoPago.Transferencia).Sum(p => p.Total),
                    tarjeta = pagados.Where(p => p.MetodoPago == MetodoPago.Tarjeta).Sum(p => p.Total),
                    mixto = pagados.Where(p => p.MetodoPago == MetodoPago.Mixto).Sum(p => p.Total)
                },
                platosVendidos
            };
        }
    }
    public record CerrarTurnoDto(string? ObservacionesCierre);
}