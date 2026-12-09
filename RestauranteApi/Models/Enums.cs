namespace RestauranteApi.Models
{
    public enum RolUsuario { Mesero, Cajero, Cocinero, Administrador }
    public enum EstadoMesa { Disponible, Ocupada }
    public enum EstadoTurno { Abierto, Cerrado }
    public enum CategoriaPlato { AlmuerzoDia, Carta, Adicion, Bebida }
    public enum EstadoPedido { EnPreparacion, Listo, Entregado, Pagado, Cancelado }
    public enum MetodoPago { Efectivo, Transferencia, Tarjeta, Mixto }
}