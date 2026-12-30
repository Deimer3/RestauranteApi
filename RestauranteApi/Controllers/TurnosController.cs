using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestauranteApi.Data;
using RestauranteApi.DTOs;
using RestauranteApi.Models;
using RestauranteApi.Services;
using System.Security.Claims;


namespace RestauranteApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class TurnosController : ControllerBase
    {
        private readonly RestauranteDbContext _context;
        private readonly JwtService _jwtService;

        public TurnosController(RestauranteDbContext context, JwtService jwtService)
        {
            _context = context;
            _jwtService = jwtService;
        }

        // POST: api/turnos/abrir
        [HttpPost("abrir")]
        [AllowAnonymous]
        public async Task<IActionResult> AbrirTurno([FromBody] AbrirTurnoDto dto)
        {
            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u => u.PinAcceso == dto.PinAcceso && u.Activo);

            if (usuario == null) return Unauthorized("PIN inválido o usuario inactivo.");

            var turno = await _context.Turnos
                .FirstOrDefaultAsync(t => t.UsuarioId == usuario.Id && t.Estado == EstadoTurno.Abierto);

            var mensaje = "Ya tienes un turno abierto.";
            if (turno == null)
            {
                turno = new Turno { UsuarioId = usuario.Id };
                _context.Turnos.Add(turno);
                await _context.SaveChangesAsync();
                mensaje = $"Turno abierto para {usuario.Nombre}";
            }

            var token = _jwtService.GenerarToken(usuario, turno.Id);

            return Ok(new
            {
                mensaje,
                turno,
                token,
                usuario = new
                {
                    id = usuario.Id,
                    nombre = usuario.Nombre,
                    rol = usuario.Rol.ToString()
                }
            });
        }

        // POST: api/turnos/relevo
        [HttpPost("relevo")]
        [Authorize(Roles = "Administrador,Cajero,Mesero")]
        public async Task<IActionResult> RelevoTurno([FromBody] RelevoTurnoDto dto)
        {
            var usuarioActualIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(usuarioActualIdStr, out var usuarioActualId))
                return Unauthorized("Sesión inválida.");

            var saliente = await _context.Usuarios.FirstOrDefaultAsync(u => u.PinAcceso == dto.PinSaliente && u.Activo);
            var entrante = await _context.Usuarios.FirstOrDefaultAsync(u => u.PinAcceso == dto.PinEntrante && u.Activo);

            if (saliente == null || entrante == null)
                return BadRequest("PIN de mesero saliente o entrante inválido.");

            if (saliente.Id != usuarioActualId)
                return BadRequest("El PIN saliente debe corresponder al usuario que tiene la sesión activa en este turno.");

            if (saliente.Id == entrante.Id)
                return BadRequest("El mesero entrante debe ser diferente al saliente.");

            if (entrante.Rol == RolUsuario.Cocinero)
                return BadRequest("No puedes transferir un turno de salón a un usuario con rol Cocinero.");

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

                var tokenEntrante = _jwtService.GenerarToken(entrante, turnoEntrante.Id);

                return Ok(new
                {
                    mensaje = $"Relevo completado de {saliente.Nombre} a {entrante.Nombre}.",
                    pedidosTransferidos = pedidosActivos.Count,
                    resumenSaliente = new
                    {
                        turnoSaliente.TotalAlmuerzosVendidos,
                        turnoSaliente.TotalRecaudado
                    },
                    turnoEntranteId = turnoEntrante.Id,
                    tokenEntrante,
                    usuarioEntrante = new
                    {
                        id = entrante.Id,
                        nombre = entrante.Nombre,
                        rol = entrante.Rol.ToString()
                    }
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
        [Authorize(Roles = "Administrador,Cajero")]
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
        [Authorize(Roles = "Administrador,Cajero")]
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

        // GET: api/turnos/historial?desde=2026-12-01&hasta=2026-12-31&usuarioId=1
        [HttpGet("historial")]
        [Authorize(Roles = "Administrador,Cajero")]
        public async Task<IActionResult> ObtenerHistorialTurnos(
            [FromQuery] DateTime? desde,
            [FromQuery] DateTime? hasta,
            [FromQuery] int? usuarioId)
        {
            var query = _context.Turnos
                .Include(t => t.Usuario)
                .Include(t => t.UsuarioRelevo)
                .Where(t => t.Estado == EstadoTurno.Cerrado && t.FechaCierre != null);

            if (usuarioId.HasValue)
                query = query.Where(t => t.UsuarioId == usuarioId.Value);

            // Fechas de filtro en hora local Colombia (UTC-5) convertidas a UTC para PostgreSQL
            if (desde.HasValue)
            {
                var desdeUtc = DateTime.SpecifyKind(desde.Value.Date.AddHours(5), DateTimeKind.Utc);
                query = query.Where(t => t.FechaCierre >= desdeUtc);
            }

            if (hasta.HasValue)
            {
                var hastaUtc = DateTime.SpecifyKind(hasta.Value.Date.AddDays(1).AddHours(5), DateTimeKind.Utc);
                query = query.Where(t => t.FechaCierre < hastaUtc);
            }

            var turnos = await query
                .OrderByDescending(t => t.FechaCierre)
                .ToListAsync();

            var turnoIds = turnos.Select(t => t.Id).ToList();
            var pedidos = await _context.Pedidos
                .Where(p => turnoIds.Contains(p.TurnoId))
                .ToListAsync();

            var pedidosPorTurno = pedidos
                .GroupBy(p => p.TurnoId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var turnosDto = turnos.Select(t =>
            {
                var lista = pedidosPorTurno.TryGetValue(t.Id, out var peds) ? peds : new List<Pedido>();
                var pagados = lista.Where(p => p.Estado == EstadoPedido.Pagado).ToList();
                var cancelados = lista.Count(p => p.Estado == EstadoPedido.Cancelado);
                var fechaLocal = t.FechaCierre!.Value.AddHours(-5);

                return new
                {
                    turnoId = t.Id,
                    usuarioId = t.UsuarioId,
                    mesero = t.Usuario?.Nombre ?? "Sin asignar",
                    relevo = t.UsuarioRelevo?.Nombre,
                    fechaInicio = t.FechaInicio,
                    fechaCierre = t.FechaCierre,
                    fechaLocal,
                    observacionesCierre = t.ObservacionesCierre,
                    cantidadPedidosPagados = pagados.Count,
                    cantidadPedidosCancelados = cancelados,
                    totalAlmuerzosVendidos = t.TotalAlmuerzosVendidos,
                    totalRecaudado = t.TotalRecaudado,
                    porMetodoPago = new
                    {
                        efectivo = pagados.Where(p => p.MetodoPago == MetodoPago.Efectivo).Sum(p => p.Total),
                        transferencia = pagados.Where(p => p.MetodoPago == MetodoPago.Transferencia).Sum(p => p.Total),
                        tarjeta = pagados.Where(p => p.MetodoPago == MetodoPago.Tarjeta).Sum(p => p.Total),
                        mixto = pagados.Where(p => p.MetodoPago == MetodoPago.Mixto).Sum(p => p.Total)
                    }
                };
            }).ToList();

            var resumenDiario = turnosDto
                .GroupBy(t => t.fechaLocal.ToString("yyyy-MM-dd"))
                .Select(g => new
                {
                    fecha = g.Key,
                    turnos = g.Count(),
                    pedidosPagados = g.Sum(x => x.cantidadPedidosPagados),
                    totalAlmuerzos = g.Sum(x => x.totalAlmuerzosVendidos),
                    totalRecaudado = g.Sum(x => x.totalRecaudado)
                })
                .OrderByDescending(x => x.fecha)
                .ToList();

            var resumenSemanal = turnosDto
                .GroupBy(t => InicioSemanaLunes(t.fechaLocal))
                .Select(g => new
                {
                    semanaInicio = g.Key.ToString("yyyy-MM-dd"),
                    semanaFin = g.Key.AddDays(6).ToString("yyyy-MM-dd"),
                    turnos = g.Count(),
                    pedidosPagados = g.Sum(x => x.cantidadPedidosPagados),
                    totalAlmuerzos = g.Sum(x => x.totalAlmuerzosVendidos),
                    totalRecaudado = g.Sum(x => x.totalRecaudado)
                })
                .OrderByDescending(x => x.semanaInicio)
                .ToList();

            var usuarios = await _context.Usuarios
                .Where(u => u.Activo)
                .OrderBy(u => u.Nombre)
                .Select(u => new
                {
                    id = u.Id,
                    nombre = u.Nombre,
                    rol = u.Rol.ToString()
                })
                .ToListAsync();

            return Ok(new
            {
                resumenPeriodo = new
                {
                    totalTurnos = turnosDto.Count,
                    totalPedidosPagados = turnosDto.Sum(t => t.cantidadPedidosPagados),
                    totalAlmuerzos = turnosDto.Sum(t => t.totalAlmuerzosVendidos),
                    totalRecaudado = turnosDto.Sum(t => t.totalRecaudado),
                    porMetodoPago = new
                    {
                        efectivo = turnosDto.Sum(t => t.porMetodoPago.efectivo),
                        transferencia = turnosDto.Sum(t => t.porMetodoPago.transferencia),
                        tarjeta = turnosDto.Sum(t => t.porMetodoPago.tarjeta),
                        mixto = turnosDto.Sum(t => t.porMetodoPago.mixto)
                    }
                },
                resumenDiario,
                resumenSemanal,
                turnos = turnosDto,
                usuarios
            });
        }

        private static DateTime InicioSemanaLunes(DateTime fechaLocal)
        {
            int diff = (7 + (fechaLocal.DayOfWeek - DayOfWeek.Monday)) % 7;
            return fechaLocal.Date.AddDays(-diff);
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
