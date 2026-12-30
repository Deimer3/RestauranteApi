# Sistema POS y KDS para Restaurantes

Aplicación web de **Punto de Venta (POS)** y **Pantalla de Cocina (KDS)** pensada para llevar el control diario de un restaurante en tiempo real: desde que el mesero toma el pedido en la mesa o para llevar, hasta que cocina lo prepara plato por plato, se maneja la disponibilidad del menú, se cobra, se cierra el turno y se revisa el historial de caja según el rol de cada persona.

---

## ¿Qué hace cada módulo y para qué sirve?

| Módulo | ¿Qué hace? | ¿Por qué es útil en el día a día? |
| :--- | :--- | :--- |
| **Roles y seguridad con JWT** | Al entrar con el PIN se genera un token JWT con el rol de la persona (`Administrador`, `Cajero`, `Mesero`, `Cocinero`) y se guarda la sesión en `localStorage`. | Cada quien ve solo lo que necesita y no pierde la sesión si recarga la página con `F5`: cocina entra directo a sus comandas y al menú, los meseros toman y entregan pedidos sin tocar caja, y solo Cajero o Administrador cobran, cierran turno y consultan el historial. |
| **Toma de Pedidos (POS)** | Registra pedidos por mesa o para llevar (con nombre del cliente), deja quitar ingredientes y agregar notas para cocina. | Agiliza el servicio, evita errores de comandas a mano y junta los pedidos adicionales en una sola cuenta por mesa. |
| **Pantalla de Cocina (KDS)** | Muestra los pedidos apenas entran, con alerta sonora y resaltando qué ingredientes quitar (`Sin: ...`) y las observaciones. | Quita el papel de la cocina, ahorra tiempo y mantiene coordinados a los cocineros con el salón. |
| **Seguimiento por plato** | Cada plato tiene su propio estado (`EnPreparacion` → `Listo` → `Entregado` / `Cancelado`). | Permite ir sacando los platos a medida que están listos sin frenar toda la mesa; el estado general del pedido se actualiza solo. |
| **Cancelaciones controladas** | Permite cancelar platos sueltos o pedidos completos usando modales propios de confirmación. | Cuida la caja: si un plato ya fue marcado como `Entregado`, no deja cancelar toda la cuenta para obligar a cobrar lo que ya se sirvió. Si se cancela el último plato activo, la mesa vuelve a quedar libre sola. |
| **Disponibilidad del menú** | Permite marcar platos como **Agotados** o **Disponibles** con un clic. | Si se acaba algo en cocina, se bloquea al instante en la pantalla de todos los meseros sin tener que recargar. |
| **Facturación y cobro** | Arma la factura quitando automáticamente los platos cancelados, deja escoger cómo pagan (`Efectivo`, `Transferencia`, `Tarjeta`) e imprimir el comprobante. | Lo que ve el cliente coincide exacto con lo que se cobra y la mesa se libera apenas se confirma el pago. |
| **Turnos y relevo de meseros** | Pasa las mesas abiertas al mesero que entra, verificando que el PIN saliente sí sea el de quien tiene la sesión abierta y evitando pasar turnos de salón a cocina. | Permite cambiar de turno sin perder cuentas activas y evita relevos al revés o por error. |
| **Cierre de turno (Corte Z)** | Revisa que no queden pedidos pendientes, muestra cuánto entró por cada método de pago, cuántos almuerzos se vendieron, las cancelaciones y los platos vendidos, listo para imprimir o guardar en PDF. | Facilita cuadrar caja al final del turno sin dejar cuentas colgadas. |
| **Historial de turnos cerrados** | Deja buscar cortes anteriores por fecha o por mesero/cajero, ver acumulados **por día y por semana** y volver a imprimir cualquier cierre pasado. | Sirve para revisar cómo estuvieron las ventas de días o semanas anteriores sin tener que entrar a la base de datos. |
| **Interfaz y accesibilidad** | Tiene modo claro y oscuro con buen contraste, avisos claros en pantalla, cierre de modales con `Escape` y vista limpia para imprimir. | Cansa menos la vista en jornadas largas y hace que las facturas y reportes salgan en negro sobre blanco al imprimir, incluso si usas modo oscuro. |

---

## Arquitectura del sistema

El sistema separa el frontend del backend y trabaja con actualizaciones en tiempo real:

```text
┌──────────────────────────────────────────────────────────┐
│              Frontend SPA (React + Vite)                 │
│ [Nuevo] [Activos] [Cocina] [Menú] [Cierre] [Historial]   │
└──────────────────┬───────────────────────▲───────────────┘
                   │ HTTP / REST + JWT     │ WebSockets (SignalR + JWT)
                   │ (JSON)                │ NuevoPedido / EstadoActualizado / MenuActualizado
┌──────────────────▼───────────────────────┴───────────────┐
│            Backend API (ASP.NET Core / C#)               │
│  Controllers │ JwtService │ PedidosHub │ EF Core         │
└──────────────────────────────┬───────────────────────────┘
                               │ Npgsql / SQL
┌──────────────────────────────▼───────────────────────────┐
│               Base de Datos (PostgreSQL)                 │
│       Tablas relacionales + ENUM + JSONB + Computed      │
└──────────────────────────────────────────────────────────┘
```

### ¿Qué tecnologías se usaron y por qué?

* **ASP.NET Core (.NET 8) y Entity Framework Core (Backend):** Se escogió porque C# es fuerte en tipado, rinde muy bien cuando hay varias peticiones al tiempo y ya trae todo integrado para hacer la API, manejar permisos por rol, correr transacciones (por ejemplo, que el relevo transfiera pedidos y cierre el turno en un solo paso seguro) y levantar SignalR en el mismo servidor.
* **PostgreSQL con `ENUM`, `JSONB` y columnas calculadas:** Como aquí se maneja plata, turnos y cuentas, hacía falta una base relacional confiable. Se usaron `ENUM` para que los estados en la base coincidan exacto con los del código (`Enums.cs`), `JSONB` para guardar ingredientes incluidos/excluidos sin llenar la base de tablas extra, y `subtotal` calculado directo en PostgreSQL para evitar descuadres.
* **SignalR (`PedidosHub`):** En un restaurante no sirve que cocina o los meseros tengan que darle `F5` a cada rato. Con SignalR la app avisa al instante cuando entra un pedido, cuando sale un plato o cuando se agota algo del menú.
* **JWT (`JwtService`) + permisos en backend y frontend:** Se usó JWT para autenticar cada petición de la API y la conexión de SignalR sin guardar sesiones en memoria del servidor. Además, los permisos no se quedaron solo en ocultar botones en React: el backend también revisa el rol con `[Authorize(Roles = "...")]` y valida el usuario real del token (por ejemplo, para que nadie pueda hacer un relevo usando el PIN de otro compañero).
* **`dotnet user-secrets`:** Se usó para guardar la conexión a PostgreSQL y la clave `Jwt:Key` de forma local y no subir contraseñas ni claves a GitHub.
* **React + Vite y `localStorage` (Frontend):** React facilita manejar pantallas que cambian todo el tiempo (carrito, pedidos activos, modales y vistas según el rol), Vite hace que el desarrollo sea rápido y `localStorage` evita que el usuario pierda su sesión si recarga la página por accidente.
* **CSS nativo con `@media print`:** Mantiene la app liviana sin meter librerías pesadas y permite ajustar el diseño al imprimir para que los PDFs de facturas y cierres salgan limpios sobre fondo blanco.

### Estructura del repositorio
```text
ProyectosRestaurante/
├── RestauranteApi/               # API REST, modelos EF Core, JWT y Hub de SignalR
│   ├── Controllers/              # MesaController, PedidosController, TurnosController
│   ├── Data/                     # RestauranteDbContext
│   ├── DTOs/                     # Objetos de transferencia de datos
│   ├── Hubs/                     # PedidosHub (eventos en tiempo real)
│   ├── Models/                   # Entidades.cs y Enums.cs
│   ├── Services/                 # JwtService.cs (generación de tokens JWT)
│   └── Program.cs                # Configuración de Npgsql, JWT, CORS y SignalR
└── restaurante-web/              # Aplicación cliente en React
    └── src/
        ├── components/
        │   └── CocinaKds.jsx     # Vista dedicada de cocina (KDS)
        ├── App.jsx               # Vistas POS, Activos, Menú, Relevo, Cierre, Historial y modales
        └── App.css               # Estilos, temas claro/oscuro e impresión
```

---

## Cómo se manejan las versiones (Git)

Se trabaja con **Versionado Semántico (`vMAJOR.MINOR.PATCH`)** y ramas por módulo:

1. **`main` siempre estable:** Solo se sube código que ya se probó y compila bien.
2. **Una rama por funcionalidad:** Cada módulo se hace aparte (`feat/pantalla-cocina`, `feat/cancelaciones-y-menu`, `feat/cierre-de-turno`, `feat/roles-jwt-historial`).
3. **Merge y limpieza:** Cuando todo funciona en backend y frontend, se une a `main` con `git merge` y se borra la rama temporal.
4. **Tags por versión:** Cada entrega queda guardada con `git tag -a vX.Y.Z -m "..."` para tener el historial claro en GitHub.

---

## Historial de versiones (Changelog)

### `v0.6.0` — Roles, login con JWT e historial de turnos cerrados
* **Se agregaron roles de acceso para ordenar quién puede hacer qué:** Ahora el sistema distingue entre `Administrador`, `Cajero`, `Mesero` y `Cocinero`, tanto en los endpoints del backend como en las pestañas del frontend. Por ejemplo, el cocinero entra directo a Cocina y Menú, el mesero no puede cobrar ni cerrar caja, y solo Cajero o Admin ven cierre e historial.
* **Se sumó autenticación con JWT y sesión persistente:** Al abrir turno o hacer relevo se genera un token JWT (que también autentica SignalR) y se guarda en `localStorage` para que al darle `F5` no te saque al login.
* **Se blindó el relevo de turno:** Ahora se valida que el PIN saliente sí pertenezca a la persona que tiene la sesión abierta, no deja pasar un turno de salón a un cocinero y limpia las casillas automáticamente si hay un error.
* **Se agregó el historial de turnos cerrados:** Nueva vista y endpoint `GET /api/Turnos/historial` para filtrar cierres pasados por fecha o usuario, ver totales agrupados por día y por semana (en hora de Colombia, UTC-5) y reimprimir cualquier reporte anterior en PDF.

### `v0.5.0` — Cierre de turno y arqueo de caja (Corte Z)
* **Resumen y cierre de turno en backend:** Se crearon los endpoints `GET /api/turnos/{id}/resumen` y `POST /api/turnos/{id}/cerrar` validando que no existan pedidos activos sin cobrar o cancelar.
* **Arqueo de caja y cocina:** Muestra el total por método de pago (`Efectivo`, `Transferencia`, `Tarjeta`, `Mixto`), pedidos pagados, almuerzos del día, cancelaciones y tabla de platos vendidos (sin contar los cancelados).
* **Impresión del corte:** Vista de **Cierre de Turno** con pre-corte y reporte final listos para imprimir en PDF con fondo claro, observaciones de cierre y salida limpia para el siguiente turno.

### `v0.4.0` — Cancelaciones y menú en tiempo real
* **Cancelación por plato y por pedido:** Endpoints en `PedidosController` que recalculan el total automáticamente y liberan la mesa si no quedan platos activos.
* **Protección para platos entregados:** No deja cancelar una cuenta completa si al menos un plato ya fue marcado como `Entregado`.
* **Modales propios y factura limpia:** Se cambiaron las alertas del navegador por modales propios del sistema y se filtraron los platos cancelados en la factura.
* **Disponibilidad del menú:** Endpoint `PATCH /api/Platos/{id}/disponibilidad`, vista **Menú** y evento SignalR `MenuActualizado` para marcar platos agotados en vivo.

### `v0.3.0` — Pantalla de Cocina (KDS) y estado por plato
* **Vista de Cocina (`CocinaKds.jsx`):** Tablero en tiempo real con sonido de alerta cuando llegan pedidos nuevos por SignalR.
* **Estado por cada plato:** Se agregó `Estado` en `PedidoDetalle` (`EnPreparacion`, `Listo`, `Entregado`) para despachar platos uno por uno y actualizar solos el estado del pedido.
* **Cuenta unificada por mesa:** Si una mesa pide algo más, se suma a la misma cuenta activa.

### `v0.2.0` — Facturación, pedidos para llevar, relevos y accesibilidad
* **Facturación y pagos:** Modal de factura con total, impresión y selección de método de pago (`Efectivo`, `Transferencia`, `Tarjeta`).
* **Pedidos para llevar:** Flujo sin mesa registrando el nombre del cliente.
* **Turnos y relevo:** Transferencia de mesas activas entre meseros sin frenar el servicio.
* **Mejoras de interfaz:** Modo claro y oscuro con contraste W3C y soporte para teclado.

### `v0.1.0` — Base del proyecto y núcleo del POS
* **Base de datos inicial:** Tablas en PostgreSQL (`mesas`, `platos`, `pedidos`, `pedido_detalles`, `turnos`) conectadas con Entity Framework Core.
* **API y frontend base:** Consulta de mesas y platos, y toma de pedidos con personalización de ingredientes (`jsonb`) y observaciones.

---

## ⚙️ Cómo correr el proyecto en local

### Requisitos
* [.NET SDK](https://dotnet.microsoft.com/) (8.0 o superior)
* [Node.js](https://nodejs.org/) (18 o superior)
* [PostgreSQL](https://www.postgresql.org/)

### 1. Configurar y levantar el Backend
```powershell
cd RestauranteApi

# Guardar secretos locales (no se suben a GitHub)
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=restaurante_db;Username=TU_USUARIO;Password=TU_PASSWORD"
dotnet user-secrets set "Jwt:Key" "TU_CLAVE_SECRETA_DE_MINIMO_32_CARACTERES"
dotnet user-secrets set "Jwt:Issuer" "RestauranteApi"
dotnet user-secrets set "Jwt:Audience" "RestauranteWeb"

# Correr la API
dotnet run
```

### 2. Levantar el Frontend
```powershell
cd restaurante-web
npm install
npm run dev
```
Con eso ya queda corriendo en `http://localhost:5173`.
