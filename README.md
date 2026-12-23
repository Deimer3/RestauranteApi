# Sistema POS y KDS para Restaurantes

Sistema web full-stack de **Punto de Venta (POS)** y **Pantalla de Cocina (KDS - Kitchen Display System)** diseñado para gestionar la operación diaria de un restaurante en tiempo real: desde la toma de pedidos en mesa o para llevar, hasta la preparación por plato en cocina, el control de disponibilidad del menú y la facturación.

---

## Funcionalidades principales y propósito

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

## Arquitectura del sistema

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
```

### Stack tecnológico
* **Backend (`RestauranteApi/`):** ASP.NET Core (.NET), C#, Entity Framework Core, SignalR (`PedidosHub`) para sincronización bidireccional en tiempo real.
* **Base de Datos (`restaurante_db`):** PostgreSQL con modelado relacional normalizado, soporte híbrido con columnas `jsonb` (para listas dinámicas de ingredientes excluidos) y columnas calculadas en base de datos (`subtotal`). Las credenciales locales se protegen mediante `dotnet user-secrets`.
* **Frontend (`restaurante-web/`):** React.js con Vite, cliente oficial de SignalR (`@microsoft/signalr`) y CSS modular con variables para temas claro/oscuro.

### Estructura del repositorio
```text
ProyectosRestaurante/
├── RestauranteApi/          # API REST, modelos EF Core y Hub de SignalR
│   ├── Controllers/         # MesaController, PedidosController, PlatosController, TurnosController
│   ├── Data/                # RestauranteDbContext
│   ├── DTOs/                # Objetos de transferencia de datos
│   ├── Hubs/                # PedidosHub (eventos en tiempo real)
│   └── Models/              # Entidades de dominio (Pedido, PedidoDetalle, Plato, Mesa, Turno)
└── restaurante-web/         # Aplicación cliente en React
    └── src/
        ├── App.jsx          # Vistas POS, Activos, Menú, Relevo y modales
        ├── CocinaKds.jsx    # Vista dedicada de cocina (KDS)
        └── App.css          # Estilos y temas claro/oscuro
```

---

## Estrategia de versionamiento y flujo de trabajo (Git)

El proyecto sigue **Versionado Semántico (`vMAJOR.MINOR.PATCH`)** combinado con un flujo de **ramas por funcionalidad (*Feature Branch Workflow*)**:

1. **Rama `main` estable:** Solo contiene versiones probadas y compilando sin errores.
2. **Desarrollo aislado:** Cada módulo nuevo se construye en una rama temporal (`feat/<nombre-funcionalidad>`), por ejemplo `feat/pantalla-cocina` o `feat/cancelaciones-y-menu`.
3. **Integración y limpieza:** Una vez verificadas las pruebas funcionales (backend + frontend), la rama se fusiona en `main` mediante `git merge` y se elimina la rama temporal.
4. **Hitos etiquetados (*Tags*):** Cada entregable relevante se marca con una etiqueta anotada (`git tag -a vX.Y.Z -m "..."`) que preserva el historial exacto de cada versión en GitHub sin sobrescribir las anteriores.

---

## Historial de versiones (Changelog)

### `v0.5.0` — Cierre de turno y arqueo de caja (Corte Z)
* **Resumen y cierre de turno en backend:** Nuevos endpoints en `TurnosController` (`GET /api/turnos/{id}/resumen` y `POST /api/turnos/{id}/cerrar`) con validación que impide cerrar si existen pedidos activos sin cobrar o cancelar.
* **Arqueo financiero y de cocina:** Desglose de recaudo por método de pago (`Efectivo`, `Transferencia`, `Tarjeta`, `Mixto`), conteo de pedidos pagados, almuerzos del día, cancelaciones y tabla agrupada de platos vendidos (excluyendo ítems cancelados).
* **Impresión de corte y cierre de sesión:** Vista dedicada de **Cierre de Turno** con pre-corte y reporte final optimizados para impresión/PDF en tema claro, observaciones de cierre y salida limpia para iniciar el siguiente turno.

### `v0.4.0` — Cancelaciones operativas y gestión de menú en tiempo real
* **Cancelación por plato y por cuenta:** Nuevos endpoints en `PedidosController` (`PATCH /api/Pedidos/detalles/{detalleId}/estado` con estado `Cancelado` y `PATCH /api/Pedidos/{id}/cancelar`) con recálculo automático del total y liberación de mesa cuando no quedan platos activos.
* **Regla de negocio para platos entregados:** Bloqueo en backend y frontend para impedir cancelar una cuenta completa si ya tiene al menos un plato en estado `Entregado`.
* **Modales propios de confirmación:** Reemplazo de alertas nativas del navegador por modales integrados al tema de la app, con advertencia especial al cancelar el último plato activo de una mesa.
* **Factura limpia:** Filtrado automático de ítems cancelados en la vista previa y recibo de facturación.
* **Control de disponibilidad del menú:** Endpoint `PATCH /api/Platos/{id}/disponibilidad`, vista **Menú** y evento SignalR `MenuActualizado` para bloquear platos agotados al instante en la toma de pedidos.

### `v0.3.0` — Pantalla de Cocina (KDS) y seguimiento individual por plato
* **Vista de Cocina (`CocinaKds.jsx`):** Tablero en tiempo real para visualizar comandas activas con alerta sonora al recibir nuevos pedidos vía SignalR (`PedidosHub`).
* **Estado individual por plato:** Incorporación del campo `Estado` en `PedidoDetalle` (`EnPreparacion`, `Listo`, `Entregado`) para despachar platos de forma independiente y actualizar automáticamente el estado global del pedido.
* **Cuenta unificada por mesa:** Consolidación de múltiples rondas de pedidos en la misma cuenta activa de la mesa.

### `v0.2.0` — Facturación, pedidos para llevar, relevos y accesibilidad
* **Facturación y pagos:** Modal de factura con cálculo de totales, soporte para impresión y selección de método de pago (`Efectivo`, `Transferencia`, `Tarjeta`).
* **Pedidos para llevar:** Flujo diferenciado sin asignación de mesa con registro de nombre de cliente.
* **Gestión y relevo de turnos:** Control de mesero activo y transferencia de turno sin interrumpir el servicio.
* **Mejoras de interfaz:** Implementación de modo claro y oscuro con contraste W3C y flujo optimizado con teclado.

### `v0.1.0` — Arquitectura base y núcleo del POS
* **Modelado de base de datos:** Esquema inicial en PostgreSQL (`mesas`, `platos`, `pedidos`, `pedido_detalles`, `turnos`) conectado con Entity Framework Core.
* **API y cliente inicial:** Endpoints base de consulta de mesas, platos y creación de pedidos con personalización de ingredientes excluidos (`jsonb`) y observaciones.

---

## ⚙️ Ejecución en entorno local

### Requisitos previos
* [.NET SDK](https://dotnet.microsoft.com/) (8.0 o superior)
* [Node.js](https://nodejs.org/) (18 o superior)
* [PostgreSQL](https://www.postgresql.org/)

### 1. Configurar y levantar el Backend
```powershell
cd RestauranteApi

# Configurar la cadena de conexión de forma segura (sin exponer credenciales en appsettings.json)
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=restaurante_db;Username=TU_USUARIO;Password=TU_PASSWORD"

# Ejecutar la API
dotnet run
```

### 2. Levantar el Frontend
```powershell
cd restaurante-web
npm install
npm run dev
```
La aplicación estará disponible por defecto en `http://localhost:5173`.
