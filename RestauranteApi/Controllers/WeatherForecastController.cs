using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using RestauranteApi.Data;
using RestauranteApi.Hubs;
using RestauranteApi.Models;
using Microsoft.AspNetCore.Authorization;

namespace RestauranteApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PlatosController : ControllerBase
    {
        private readonly RestauranteDbContext _context;
        private readonly IHubContext<PedidosHub> _hub;

        public PlatosController(RestauranteDbContext context, IHubContext<PedidosHub> hub)
        {
            _context = context;
            _hub = hub;
        }

        // GET: api/Platos
        [HttpGet]
        public async Task<IActionResult> GetPlatos()
        {
            var platos = await _context.Platos
                .OrderBy(p => p.Id)
                .ToListAsync();

            return Ok(platos);
        }

        // PATCH: api/Platos/{id}/disponibilidad
        [HttpPatch("{id}/disponibilidad")]
        public async Task<IActionResult> CambiarDisponibilidad(int id, [FromBody] DisponibilidadPlatoDto dto)
        {
            var plato = await _context.Platos.FindAsync(id);
            if (plato == null)
                return NotFound("Plato no encontrado.");

            plato.Disponible = dto.Disponible;
            await _context.SaveChangesAsync();

            // Avisa en tiempo real a meseros y cocina que cambió el menú
            await _hub.Clients.All.SendAsync("MenuActualizado", plato.Id);

            return Ok(new
            {
                id = plato.Id,
                nombre = plato.Nombre,
                disponible = plato.Disponible
            });
        }
    }

    public record DisponibilidadPlatoDto(bool Disponible);
}
public record CambiarEstadoDetalleDto(string NuevoEstado);
