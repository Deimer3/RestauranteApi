using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace RestauranteApi.Models
{
    [Table("usuarios")]
    public class Usuario
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("nombre")] public string Nombre { get; set; } = string.Empty;
        [Column("rol")] public RolUsuario Rol { get; set; }
        [Column("pin_acceso")] public string PinAcceso { get; set; } = string.Empty;
        [Column("activo")] public bool Activo { get; set; } = true;
        [Column("creado_en")] public DateTime CreadoEn { get; set; } = DateTime.UtcNow;
    }

    [Table("turnos")]
    public class Turno
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("usuario_id")] public int UsuarioId { get; set; }
        [Column("usuario_relevo_id")] public int? UsuarioRelevoId { get; set; }
        [Column("fecha_inicio")] public DateTime FechaInicio { get; set; } = DateTime.UtcNow;
        [Column("fecha_cierre")] public DateTime? FechaCierre { get; set; }
        [Column("estado")] public EstadoTurno Estado { get; set; } = EstadoTurno.Abierto;
        [Column("total_almuerzos_vendidos")] public int TotalAlmuerzosVendidos { get; set; }
        [Column("total_recaudado")] public decimal TotalRecaudado { get; set; }
        [Column("observaciones_cierre")] public string? ObservacionesCierre { get; set; }

        public Usuario? Usuario { get; set; }
        public Usuario? UsuarioRelevo { get; set; }
    }

    [Table("mesas")]
    public class Mesa
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("numero")] public string Numero { get; set; } = string.Empty;
        [Column("capacidad")] public int Capacidad { get; set; } = 4;
        [Column("estado")] public EstadoMesa Estado { get; set; } = EstadoMesa.Disponible;
        [Column("activa")] public bool Activa { get; set; } = true;
    }

    [Table("platos")]
    public class Plato
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("nombre")] public string Nombre { get; set; } = string.Empty;
        [Column("categoria")] public CategoriaPlato Categoria { get; set; } = CategoriaPlato.AlmuerzoDia;
        [Column("componentes_incluidos", TypeName = "jsonb")] public List<string> ComponentesIncluidos { get; set; } = new();
        [Column("valor")] public decimal Valor { get; set; }
        [Column("tiempo_preparacion_min")] public int TiempoPreparacionMin { get; set; } = 15;
        [Column("disponible")] public bool Disponible { get; set; } = true;
        [Column("creado_en")] public DateTime CreadoEn { get; set; } = DateTime.UtcNow;
    }

    [Table("pedidos")]
    public class Pedido
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("mesa_id")] public int? MesaId { get; set; }
        [Column("es_para_llevar")] public bool EsParaLlevar { get; set; }
        [Column("nombre_cliente")] public string? NombreCliente { get; set; }
        [Column("turno_id")] public int TurnoId { get; set; }
        [Column("mesero_creador_id")] public int MeseroCreadorId { get; set; }
        [Column("mesero_responsable_id")] public int MeseroResponsableId { get; set; }
        [Column("estado")] public EstadoPedido Estado { get; set; } = EstadoPedido.EnPreparacion;
        [Column("hora_creacion")] public DateTime HoraCreacion { get; set; } = DateTime.UtcNow;
        [Column("hora_estimada_entrega")] public DateTime HoraEstimadaEntrega { get; set; }
        [Column("hora_listo")] public DateTime? HoraListo { get; set; }
        [Column("hora_entrega")] public DateTime? HoraEntrega { get; set; }
        [Column("hora_pago")] public DateTime? HoraPago { get; set; }
        [Column("total")] public decimal Total { get; set; }
        [Column("metodo_pago")] public MetodoPago? MetodoPago { get; set; }
        [Column("motivo_cancelacion")] public string? MotivoCancelacion { get; set; }

        public Mesa? Mesa { get; set; }
        public Turno? Turno { get; set; }
        public Usuario? MeseroCreador { get; set; }
        public Usuario? MeseroResponsable { get; set; }
        public List<PedidoDetalle> Detalles { get; set; } = new();
    }

    [Table("pedido_detalles")]
    public class PedidoDetalle
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("estado")] public string Estado { get; set; } = "EnPreparacion";
        [Column("pedido_id")] public int PedidoId { get; set; }
        [Column("plato_id")] public int PlatoId { get; set; }
        [Column("cantidad")] public int Cantidad { get; set; } = 1;
        [Column("precio_unitario")] public decimal PrecioUnitario { get; set; }
        [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
        [Column("subtotal")] public decimal Subtotal { get; private set; }
        [Column("componentes_excluidos", TypeName = "jsonb")] public List<string> ComponentesExcluidos { get; set; } = new();
        [Column("observaciones")] public string? Observaciones { get; set; }

        public Pedido? Pedido { get; set; }
        public Plato? Plato { get; set; }
    }

    [Table("relevo_pedidos")]
    public class RelevoPedido
    {
        [Key, Column("id")] public int Id { get; set; }
        [Column("turno_saliente_id")] public int TurnoSalienteId { get; set; }
        [Column("turno_entrante_id")] public int TurnoEntranteId { get; set; }
        [Column("pedido_id")] public int PedidoId { get; set; }
        [Column("estado_al_transferir")] public EstadoPedido EstadoAlTransferir { get; set; }
        [Column("fecha_relevo")] public DateTime FechaRelevo { get; set; } = DateTime.UtcNow;
    }
}