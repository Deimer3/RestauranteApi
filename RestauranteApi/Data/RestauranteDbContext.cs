using Microsoft.EntityFrameworkCore;
using RestauranteApi.Models;

namespace RestauranteApi.Data
{
    public class RestauranteDbContext : DbContext
    {
        public RestauranteDbContext(DbContextOptions<RestauranteDbContext> options) : base(options) { }

        public DbSet<Usuario> Usuarios => Set<Usuario>();
        public DbSet<Turno> Turnos => Set<Turno>();
        public DbSet<Mesa> Mesas => Set<Mesa>();
        public DbSet<Plato> Platos => Set<Plato>();
        public DbSet<Pedido> Pedidos => Set<Pedido>();
        public DbSet<PedidoDetalle> PedidoDetalles => Set<PedidoDetalle>();
        public DbSet<RelevoPedido> RelevoPedidos => Set<RelevoPedido>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Relaciones múltiples hacia Usuario en Turno
            modelBuilder.Entity<Turno>()
                .HasOne(t => t.Usuario)
                .WithMany()
                .HasForeignKey(t => t.UsuarioId);

            modelBuilder.Entity<Turno>()
                .HasOne(t => t.UsuarioRelevo)
                .WithMany()
                .HasForeignKey(t => t.UsuarioRelevoId);

            // Relaciones múltiples hacia Usuario en Pedido
            modelBuilder.Entity<Pedido>()
                .HasOne(p => p.MeseroCreador)
                .WithMany()
                .HasForeignKey(p => p.MeseroCreadorId);

            modelBuilder.Entity<Pedido>()
                .HasOne(p => p.MeseroResponsable)
                .WithMany()
                .HasForeignKey(p => p.MeseroResponsableId);
        }
    }
}