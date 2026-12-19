# 🍽️ Sistema POS y KDS para Restaurantes

Sistema web full-stack de **Punto de Venta (POS)** y **Pantalla de Cocina (KDS - Kitchen Display System)** diseñado para gestionar la operación diaria de un restaurante en tiempo real: desde la toma de pedidos en mesa o para llevar, hasta la preparación por plato en cocina, el control de disponibilidad del menú y la facturación.

---

## 🚀 Funcionalidades principales y propósito

| Módulo | ¿Qué hace? | ¿Para qué sirve en la operación? |
| :--- | :--- | :--- |
| **Toma de Pedidos (POS)** | Permite registrar pedidos por mesa o para llevar (con nombre del cliente), personalizar platos excluyendo ingredientes y agregar notas para cocina. | Agiliza el trabajo de los meseros, evita errores en comandas escritas a mano y consolida consumos adicionales en una sola cuenta por mesa. |
| **Pantalla de Cocina (KDS)** | Muestra los pedidos entrantes en tiempo real con alertas sonoras, resaltando exclusiones (`Sin: ...`) y observaciones de cada plato. | Elimina las comandas en papel, reduce tiempos muertos y coordina la salida de platos entre cocina y salón. |
| **Seguimiento Individual por Plato** | Cada plato dentro de un pedido maneja su propio ciclo de vida (`EnPreparacion` → `Listo` → `Entregado` / `Cancelado`). | Permite entregar platos conforme van saliendo sin bloquear toda la mesa; el estado general del pedido se recalcula automáticamente. |
| **Cancelaciones con Validación Operativa** | Permite cancelar platos individuales o cuentas completas mediante modales de confirmación propios. | Evita pérdidas de caja: si al menos un plato ya fue marcado como `Entregado`, el sistema bloquea la cancelación total de la cuenta y obliga a facturar lo entregado. Si se cancelan todos los platos activos, libera la mesa automáticamente. |
| **Disponibilidad del Menú en Tiempo Real** | Vista dedicada para activar o marcar platos como **Agotados** con un clic. | Cuando se acaba un insumo en cocina, el plato se bloquea al instante en la pantalla de todos los meseros sin recargar la página. |
| **Facturación y Cobro** | Genera la factura filtrando automáticamente los platos cancelados, permite elegir método de pago (`Efectivo`, `Transferencia`, `Tarjeta`) e imprimir recibo. | Garantiza transparencia al cliente (el detalle coincide exacto con el total) y libera la mesa al confirmar el pago. |
| **Turnos y Relevo de Meseros** | Controla el turno activo y permite realizar relevos entre meseros manteniendo trazabilidad de quién atiende cada pedido. | Facilita el control administrativo entre cambios de jornada sin perder cuentas abiertas. |
| **Accesibilidad y UX** | Interfaz adaptable con modo claro y oscuro bajo estándares de contraste W3C, avisos en pantalla y atajos rápidos. | Reduce la fatiga visual en jornadas largas y mantiene legibilidad tanto en salones iluminados como en cocinas con poca luz. |

---

## 🏗️ Arquitectura del sistema

El proyecto utiliza una **arquitectura Cliente-Servidor desacoplada orientada a eventos en tiempo real**:

```text
┌─────────────────────────────────────────────┐
│        Frontend SPA (React + Vite)          │
│  [Nuevo Pedido] [Activos] [Cocina] [Menú]   │
└──────────────┬─────────────────▲────────────┘
               │ HTTP / REST     │ WebSockets (SignalR)
               │ (JSON)          │ NuevoPedido / EstadoActualizado / MenuActualizado
┌──────────────▼─────────────────┴────────────┐
│       Backend API (ASP.NET Core / C#)       │
│  Controllers  │  PedidosHub  │  EF Core     │
└──────────────────────┬──────────────────────┘
                       │ Npgsql / SQL
┌──────────────────────▼──────────────────────┐
│           Base de Datos (PostgreSQL)        │
│   Tablas relacionales + JSONB + Computed    │
└─────────────────────────────────────────────┘
