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
                // 1. Abrir turno del mesero entrante (o usar el que ya tenga abierto)
                var turnoEntrante = await _context.Turnos
                    .FirstOrDefaultAsync(t => t.UsuarioId == entrante.Id && t.Estado == EstadoTurno.Abierto);

                if (turnoEntrante == null)
                {
                    turnoEntrante = new Turno { UsuarioId = entrante.Id };
                    _context.Turnos.Add(turnoEntrante);
                    await _context.SaveChangesAsync();
                }

                // 2. Buscar pedidos activos del mesero saliente
                var pedidosActivos = await _context.Pedidos
                    .Where(p => p.MeseroResponsableId == saliente.Id &&
                                (p.Estado == EstadoPedido.EnPreparacion ||
                                 p.Estado == EstadoPedido.Listo ||
                                 p.Estado == EstadoPedido.Entregado))
                    .ToListAsync();

                // 3. Transferir responsabilidad y registrar en relevo_pedidos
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

                // 4. Calcular totales del turno saliente y cerrarlo
                var pedidosDelTurno = await _context.Pedidos
                    .Include(p => p.Detalles).ThenInclude(d => d.Plato)
                    .Where(p => p.TurnoId == turnoSaliente.Id && p.Estado != EstadoPedido.Cancelado)
                    .ToListAsync();

                turnoSaliente.TotalAlmuerzosVendidos = pedidosDelTurno
                    .SelectMany(p => p.Detalles)
                    .Where(d => d.Plato?.Categoria == CategoriaPlato.AlmuerzoDia)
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
    }
}