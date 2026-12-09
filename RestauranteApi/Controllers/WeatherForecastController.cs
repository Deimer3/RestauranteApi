using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RestauranteApi.Data;
using RestauranteApi.Models;

namespace RestauranteApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PlatosController : ControllerBase
    {
        private readonly RestauranteDbContext _context;

        public PlatosController(RestauranteDbContext context)
        {
            _context = context;
        }

        // GET: api/platos
        [HttpGet]
        public async Task<ActionResult<IEnumerable<Plato>>> GetPlatos()
        {
            return await _context.Platos.OrderBy(p => p.Id).ToListAsync();
        }

        // PATCH: api/platos/1/disponibilidad?disponible=false
        [HttpPatch("{id}/disponibilidad")]
        public async Task<IActionResult> CambiarDisponibilidad(int id, [FromQuery] bool disponible)
        {
            var plato = await _context.Platos.FindAsync(id);
            if (plato == null) return NotFound("Plato no encontrado");

            plato.Disponible = disponible;
            await _context.SaveChangesAsync();
            return Ok(plato);
        }
    }
}