import { useEffect, useState, useCallback, useRef } from "react";
import * as signalR from "@microsoft/signalr";
import CocinaKds from "./components/CocinaKds";
import "./App.css";

const API_URL = "http://localhost:5041";

export default function App() {
  const [pin, setPin] = useState("");
  const [sesion, setSesion] = useState(null);
  const [vista, setVista] = useState("nuevo");
  const [mensaje, setMensaje] = useState("");

  const [mesas, setMesas] = useState([]);
  const [platos, setPlatos] = useState([]);
  const [pedidosActivos, setPedidosActivos] = useState([]);

  const [esParaLlevar, setEsParaLlevar] = useState(false);
  const [mesaId, setMesaId] = useState("");
  const [nombreCliente, setNombreCliente] = useState("");
  const [carrito, setCarrito] = useState([]);
  const [platoEditando, setPlatoEditando] = useState(null);
  const [excluidosTemp, setExcluidosTemp] = useState([]);
  const [obsTemp, setObsTemp] = useState("");

  // Estado para el modal de Factura / Pago
  const [pedidoFacturando, setPedidoFacturando] = useState(null);
  const [metodoPago, setMetodoPago] = useState("Efectivo");
  const [confirmacion, setConfirmacion] = useState(null);

  const [sonidoCocina, setSonidoCocina] = useState(true);
const sonidoRef = useRef(sonidoCocina);

useEffect(() => {
  sonidoRef.current = sonidoCocina;
}, [sonidoCocina]);

const reproducirAlertaCocina = () => {
  try {
    const AudioCtx = window.AudioContext || window.webkitAudioContext;
    const ctx = new AudioCtx();
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.type = "sine";
    osc.frequency.setValueAtTime(880, ctx.currentTime);
    gain.gain.setValueAtTime(0.15, ctx.currentTime);
    osc.connect(gain);
    gain.connect(ctx.destination);
    osc.start();
    osc.stop(ctx.currentTime + 0.25);
  } catch {
    // El navegador puede bloquear audio si no hubo interacción previa
  }
};

  const [pinSaliente, setPinSaliente] = useState("");
  const [pinEntrante, setPinEntrante] = useState("");
  const [obsCierre, setObsCierre] = useState("");

  const cargarDatos = useCallback(async () => {
    try {
      const [resMesas, resPlatos, resPedidos] = await Promise.all([
        fetch(`${API_URL}/api/Mesas`),
        fetch(`${API_URL}/api/Platos`),
        fetch(`${API_URL}/api/Pedidos/activos`),
      ]);
      if (resMesas.ok) setMesas(await resMesas.json());
      if (resPlatos.ok) setPlatos(await resPlatos.json());
      if (resPedidos.ok) setPedidosActivos(await resPedidos.json());
    } catch (err) {
      console.error("Error cargando datos:", err);
    }
  }, []);

  useEffect(() => {
    if (!sesion) return;
    cargarDatos();

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(`${API_URL}/hubs/pedidos`)
      .withAutomaticReconnect()
      .build();

    connection.on("NuevoPedido", () => {
      cargarDatos();
      if (sonidoRef.current) {
        reproducirAlertaCocina();
      }
    });
    connection.on("EstadoActualizado", () => cargarDatos());
    
    connection.on("MenuActualizado", () => {
      cargarDatos();
    });

    connection.start().catch((err) => console.error("Error SignalR:", err));

    return () => {
      connection.stop();
    };
  }, [sesion, cargarDatos]);

  // Cerrar modales con tecla Escape (WCAG 2.1.1)
  useEffect(() => {
    const handleKeyDown = (e) => {
      if (e.key === "Escape") {
        if (platoEditando) setPlatoEditando(null);
        if (pedidoFacturando) setPedidoFacturando(null);
      }
    };
    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, [platoEditando, pedidoFacturando]);

  // El aviso permanece hasta que el usuario lo cierre manualmente
  const mostrarAviso = (texto) => {
    setMensaje(texto);
  };

  const handleLogin = async (e) => {
    e.preventDefault();
    try {
      const res = await fetch(`${API_URL}/api/Turnos/abrir`, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ pinAcceso: pin }),
      });
      if (!res.ok) {
        mostrarAviso(await res.text());
        return;
      }
      const data = await res.json();
      setSesion({
        turnoId: data.turno.id,
        usuarioId: data.turno.usuarioId,
        nombre: data.turno.usuario?.nombre || `Mesero #${data.turno.usuarioId}`,
      });
      setPin("");
      mostrarAviso(data.mensaje);
    } catch {
      mostrarAviso("No se pudo conectar con la API en el puerto 5041.");
    }
  };

  const abrirPersonalizacion = (plato) => {
    setPlatoEditando(plato);
    setExcluidosTemp([]);
    setObsTemp("");
  };

  const toggleIngrediente = (ingrediente) => {
    setExcluidosTemp((prev) =>
      prev.includes(ingrediente)
        ? prev.filter((i) => i !== ingrediente)
        : [...prev, ingrediente]
    );
  };

  const agregarAlCarrito = () => {
    setCarrito((prev) => [
      ...prev,
      {
        platoId: platoEditando.id,
        nombre: platoEditando.nombre,
        valor: platoEditando.valor,
        cantidad: 1,
        componentesExcluidos: excluidosTemp,
        observaciones: obsTemp.trim(),
      },
    ]);
    setPlatoEditando(null);
  };

  const eliminarDelCarrito = (index) => {
    setCarrito((prev) => prev.filter((_, i) => i !== index));
  };

  const enviarPedido = async () => {
    if (!esParaLlevar && !mesaId) {
      mostrarAviso("Selecciona una mesa o marca 'Es para llevar'.");
      return;
    }
    if (carrito.length === 0) {
      mostrarAviso("Agrega al menos un plato al pedido.");
      return;
    }

    const payload = {
      mesaId: esParaLlevar ? null : Number(mesaId),
      esParaLlevar,
      nombreCliente: esParaLlevar ? nombreCliente.trim() || null : null,
      turnoId: sesion.turnoId,
      meseroId: sesion.usuarioId,
      detalles: carrito.map((item) => ({
        platoId: item.platoId,
        cantidad: item.cantidad,
        componentesExcluidos: item.componentesExcluidos,
        observaciones: item.observaciones || null,
      })),
    };

    const res = await fetch(`${API_URL}/api/Pedidos`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload),
    });

    if (res.ok) {
      setCarrito([]);
      setMesaId("");
      setNombreCliente("");
      setEsParaLlevar(false);
      mostrarAviso("Pedido enviado a cocina correctamente.");
      setVista("activos");
      cargarDatos();
    } else {
      mostrarAviso(await res.text());
    }
  };

  const cambiarEstado = async (pedidoId, nuevoEstado, pago = null) => {
    const res = await fetch(`${API_URL}/api/Pedidos/${pedidoId}/estado`, {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ nuevoEstado, metodoPago: pago, motivoCancelacion: null }),
    });
    if (res.ok) {
      mostrarAviso(
        nuevoEstado === "Pagado"
          ? `Pedido #${pedidoId} pagado en ${pago}.`
          : `Pedido #${pedidoId} marcado como ${nuevoEstado}.`
      );
      cargarDatos();
      return true;
    } else {
      mostrarAviso(await res.text());
      return false;
    }
  };

  const cambiarEstadoDetalle = async (detalleId, nuevoEstado) => {
  const res = await fetch(`${API_URL}/api/Pedidos/detalles/${detalleId}/estado`, {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ nuevoEstado }),
    });
    if (res.ok) {
      cargarDatos();
    } else {
      mostrarAviso(await res.text());
    }
  };
  const cancelarPedido = async (pedidoId) => {
    const res = await fetch(`${API_URL}/api/Pedidos/${pedidoId}/cancelar`, {
      method: "PATCH",
    });
    if (res.ok) {
      mostrarAviso(`Pedido #${pedidoId} cancelado.`);
      cargarDatos();
    } else {
      mostrarAviso(await res.text());
    }
  };

  const solicitarCancelarPedido = (pedido) => {
    setConfirmacion({
      titulo: `Cancelar pedido #${pedido.id}`,
      mensaje: `¿Seguro que deseas cancelar toda la cuenta de ${
        pedido.esParaLlevar ? "Para llevar" : pedido.mesa
      }? La mesa quedará disponible.`,
      onConfirmar: async () => {
        setConfirmacion(null);
        await cancelarPedido(pedido.id);
      },
    });
  };

  const solicitarCancelarPlato = (pedido, detalle) => {
    const activosRestantes = pedido.detalles.filter(
      (item) => (item.estado || "EnPreparacion") !== "Cancelado"
    ).length;

    const esUltimoPlato = activosRestantes === 1;

    setConfirmacion({
      titulo: esUltimoPlato
        ? `Cancelar último plato (#${pedido.id})`
        : "Cancelar plato",
      mensaje: esUltimoPlato
        ? `"${detalle.cantidad}x ${detalle.plato}" es el último plato activo. Si lo cancelas, se cancelará toda la cuenta y se liberará la mesa.`
        : `¿Seguro que deseas cancelar "${detalle.cantidad}x ${detalle.plato}" del pedido #${pedido.id}?`,
      onConfirmar: async () => {
        setConfirmacion(null);
        await cambiarEstadoDetalle(detalle.id, "Cancelado");
      },
    });
  };
  
  const cambiarDisponibilidadPlato = async (platoId, disponible) => {
    const res = await fetch(`${API_URL}/api/Platos/${platoId}/disponibilidad`, {
      method: "PATCH",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ disponible }),
    });
    if (res.ok) {
      cargarDatos();
    } else {
      mostrarAviso(await res.text());
    }
  };

  const abrirFactura = (pedido) => {
    setMetodoPago("Efectivo");
    setPedidoFacturando(pedido);
  };

  const confirmarPagoFactura = async () => {
    if (!pedidoFacturando) return;
    const ok = await cambiarEstado(pedidoFacturando.id, "Pagado", metodoPago);
    if (ok) {
      setPedidoFacturando(null);
    }
  };

  const handleRelevo = async (e) => {
    e.preventDefault();
    const res = await fetch(`${API_URL}/api/Turnos/relevo`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        pinSaliente,
        pinEntrante,
        observacionesCierre: obsCierre || null,
      }),
    });
    if (res.ok) {
      const data = await res.json();
      mostrarAviso(
        `${data.mensaje} Almuerzos vendidos: ${data.resumenSaliente.totalAlmuerzosVendidos} | Total recaudado: $${data.resumenSaliente.totalRecaudado.toLocaleString()}`
      );
      setPinSaliente("");
      setPinEntrante("");
      setObsCierre("");
      setSesion(null);
    } else {
      mostrarAviso(await res.text());
    }
  };

  if (!sesion) {
    return (
      <main className="login-container">
        <form className="card login-card" onSubmit={handleLogin}>
          <h1>Restaurante POS</h1>
          <div className="field-group">
            <label htmlFor="pin-login">PIN de acceso</label>
            <input
              id="pin-login"
              type="password"
              inputMode="numeric"
              autoComplete="current-password"
              placeholder="Ej. 1111"
              value={pin}
              onChange={(e) => setPin(e.target.value)}
              autoFocus
              required
            />
          </div>
          <button type="submit" className="btn-primary">
            Entrar al turno
          </button>
          <div role="status" aria-live="polite">
            {mensaje && (
              <div className="aviso-banner">
                <span>{mensaje}</span>
                <button
                  type="button"
                  className="btn-cerrar-aviso"
                  aria-label="Cerrar aviso"
                  onClick={() => setMensaje("")}
                >
                  ✕
                </button>
              </div>
            )}
          </div>
        </form>
      </main>
    );
  }

  const totalCarrito = carrito.reduce((acc, item) => acc + item.valor * item.cantidad, 0);

  return (
    <div className="app-container">
      <header className="topbar">
        <div>
          <strong>Restaurante POS</strong> — {sesion.nombre} (Turno #{sesion.turnoId})
        </div>
        <nav className="nav-tabs" aria-label="Navegación principal">
          <button
            type="button"
            className={vista === "nuevo" ? "active" : ""}
            aria-current={vista === "nuevo" ? "page" : undefined}
            onClick={() => setVista("nuevo")}
          >
            Nuevo Pedido
          </button>
          <button
            type="button"
            className={vista === "activos" ? "active" : ""}
            aria-current={vista === "activos" ? "page" : undefined}
            onClick={() => setVista("activos")}
          >
            Activos ({pedidosActivos.length})
          </button>
          <button
            type="button"
            className={vista === "menu" ? "btn-primary" : "btn-outline"}
            onClick={() => setVista("menu")}
          >
          Menú
          </button>

          <button
            type="button"
            className={vista === "relevo" ? "active" : ""}
            aria-current={vista === "relevo" ? "page" : undefined}
            onClick={() => setVista("relevo")}
          >
          <button
            type="button"
            className={vista === "cocina" ? "active" : ""}
            aria-current={vista === "cocina" ? "page" : undefined}
            onClick={() => setVista("cocina")}
          >
            Cocina ({pedidosActivos.filter((p) => p.estado === "EnPreparacion").length})
          </button>
            Relevo de Turno
          </button>
          <button type="button" className="btn-outline" onClick={() => setSesion(null)}>
            Salir
          </button>
        </nav>
      </header>

      <div role="status" aria-live="polite">
        {mensaje && (
          <div className="aviso-banner">
            <span>{mensaje}</span>
            <button
              type="button"
              className="btn-cerrar-aviso"
              aria-label="Cerrar aviso"
              onClick={() => setMensaje("")}
            >
              ✕
            </button>
          </div>
        )}
      </div>

      <main>
        {vista === "nuevo" && (
          <div className="grid-nuevo">
            <section className="card" aria-labelledby="titulo-mesa">
              <h2 id="titulo-mesa">1. Mesa o Para llevar</h2>
              <label className="checkbox-row" htmlFor="chk-para-llevar">
                <input
                  id="chk-para-llevar"
                  type="checkbox"
                  checked={esParaLlevar}
                  onChange={(e) => setEsParaLlevar(e.target.checked)}
                />
                Es para llevar
              </label>

              {!esParaLlevar ? (
                <div className="mesas-grid" role="group" aria-label="Selección de mesa">
                  {mesas.map((m) => {
                    const seleccionada = String(mesaId) === String(m.id);
                    return (
                      <button
                        key={m.id}
                        type="button"
                        aria-pressed={seleccionada}
                        className={`mesa-btn ${m.estado === "Ocupada" ? "ocupada" : ""} ${
                          seleccionada ? "seleccionada" : ""
                        }`}
                        onClick={() => setMesaId(m.id)}
                      >
                        <strong>{m.numero}</strong>
                        <small>{m.estado}</small>
                      </button>
                    );
                  })}
                </div>
              ) : (
                <div className="field-group">
                  <label htmlFor="nombre-cliente">Nombre del cliente (para entregar y facturar)</label>
                  <input
                    id="nombre-cliente"
                    type="text"
                    placeholder="Nombre de quien recoge"
                    value={nombreCliente}
                    onChange={(e) => setNombreCliente(e.target.value)}
                  />
                </div>
              )}

              <h2 id="titulo-platos" style={{ marginTop: "1.5rem" }}>
                2. Selecciona los platos
              </h2>
              <div className="platos-grid">
                {platos.map((plato) => (
                  <article key={plato.id} className="plato-card">
                    <h3>{plato.nombre}</h3>
                    <p className="precio">${plato.valor.toLocaleString()}</p>
                    <small className="muted">Tiempo estimado: {plato.tiempoPreparacionMin} min</small>
                    <button
                      type="button"
                      className="btn-primary"
                      disabled={plato.disponible === false}
                      onClick={() => abrirPersonalizacion(plato)}
                    >
                      {plato.disponible === false ? "Agotado" : "Agregar / Editar"}
                    </button>

                  </article>
                ))}
              </div>
            </section>

            <aside className="card carrito" aria-labelledby="titulo-resumen">
              <h2 id="titulo-resumen">Resumen del Pedido</h2>
              {carrito.length === 0 ? (
                <p className="muted">Aún no has agregado platos.</p>
              ) : (
                <ul className="carrito-lista">
                  {carrito.map((item, idx) => (
                    <li key={idx}>
                      <div>
                        <strong>{item.nombre}</strong> — ${item.valor.toLocaleString()}
                        {item.componentesExcluidos.length > 0 && (
                          <div className="sin-tag">Sin: {item.componentesExcluidos.join(", ")}</div>
                        )}
                        {item.observaciones && <div className="muted">Nota: {item.observaciones}</div>}
                      </div>
                      <button
                        type="button"
                        className="btn-danger-sm"
                        aria-label={`Eliminar ${item.nombre} del pedido`}
                        onClick={() => eliminarDelCarrito(idx)}
                      >
                        ✕
                      </button>
                    </li>
                  ))}
                </ul>
              )}
              <div className="carrito-total">
                <strong>Total: ${totalCarrito.toLocaleString()}</strong>
                <button type="button" className="btn-success" onClick={enviarPedido}>
                  Enviar a Cocina
                </button>
              </div>
            </aside>
          </div>
        )}

        {/* MODAL: PERSONALIZAR PLATO */}
        {platoEditando && (
          <div
            className="modal-overlay"
            role="dialog"
            aria-modal="true"
            aria-labelledby="modal-titulo"
          >
            <form
              className="card modal-card"
              onSubmit={(e) => {
                e.preventDefault();
                agregarAlCarrito();
              }}
            >
              <h3 id="modal-titulo">Personalizar: {platoEditando.nombre}</h3>
              <fieldset>
                <legend>Desmarca los ingredientes que el cliente NO quiere</legend>
                {platoEditando.componentesIncluidos.map((ing) => {
                  const incluido = !excluidosTemp.includes(ing);
                  const chkId = `ing-${ing}`;
                  return (
                    <label key={ing} htmlFor={chkId} className="checkbox-row">
                      <input
                        id={chkId}
                        type="checkbox"
                        checked={incluido}
                        onChange={() => toggleIngrediente(ing)}
                      />
                      <span className={!incluido ? "tachado" : ""}>{ing}</span>
                    </label>
                  );
                })}
              </fieldset>
              {excluidosTemp.length > 0 && (
                <p className="sin-tag" style={{ margin: 0 }}>
                  Excluidos: {excluidosTemp.join(", ")}
                </p>
              )}
              <div className="field-group">
                <label htmlFor="obs-plato">Observaciones adicionales (opcional)</label>
                <input
                  id="obs-plato"
                  type="text"
                  placeholder="Ej. bien cocido, salsa aparte, poco hielo"
                  value={obsTemp}
                  onChange={(e) => setObsTemp(e.target.value)}
                />
              </div>
              <div className="modal-actions">
                <button
                  type="button"
                  className="btn-outline"
                  onClick={() => setPlatoEditando(null)}
                >
                  Cancelar
                </button>
                <button type="submit" className="btn-primary" autoFocus>
                  Agregar al pedido
                </button>
              </div>
            </form>
          </div>
        )}

        {/* VISTA: PEDIDOS ACTIVOS */}
        {vista === "activos" && (
          <section aria-label="Pedidos activos">
            <h1 className="sr-only">Pedidos activos</h1>
            <div className="pedidos-grid">
              {pedidosActivos.length === 0 ? (
                <p className="muted">No hay pedidos activos en este momento.</p>
              ) : (
                pedidosActivos.map((p) => (
                  <article key={p.id} className="card pedido-card">
                    <div className="pedido-header">
                      <strong>
                        #{p.id} —{" "}
                        {p.esParaLlevar
                          ? `Para llevar${p.nombreCliente ? ` (${p.nombreCliente})` : ""}`
                          : p.mesa}
                      </strong>
                      <span className={`badge ${p.estado.toLowerCase()}`}>{p.estado}</span>
                    </div>

                    <small className="muted">
                      Mesero: {p.meseroActual} | Total: ${p.total.toLocaleString()}
                    </small>

                    <ul className="pedido-detalles">
                      {p.detalles.map((d) => {
                        const estadoDetalle = d.estado || "EnPreparacion";
                        const esCancelado = estadoDetalle === "Cancelado";

                        return (
                          <li
                            key={d.id}
                            className={`detalle-item-row ${esCancelado ? "plato-cancelado" : ""}`}
                          >
                            <div>
                              <strong>
                                {d.cantidad}x {d.plato}
                              </strong>{" "}
                              <span className={`badge ${estadoDetalle.toLowerCase()}`}>
                                {estadoDetalle}
                              </span>
                              {d.componentesExcluidos.length > 0 && (
                                <div className="sin-tag">Sin: {d.componentesExcluidos.join(", ")}</div>
                              )}
                              {d.observaciones && <div className="muted">Nota: {d.observaciones}</div>}
                            </div>

                            <div className="detalle-acciones">
                              {estadoDetalle === "EnPreparacion" && (
                                <button
                                  type="button"
                                  className="btn-primary"
                                  onClick={() => cambiarEstadoDetalle(d.id, "Listo")}
                                >
                                  Listo
                                </button>
                              )}
                              {estadoDetalle === "Listo" && (
                                <button
                                  type="button"
                                  className="btn-success"
                                  onClick={() => cambiarEstadoDetalle(d.id, "Entregado")}
                                >
                                  Entregado
                                </button>
                              )}
                              {estadoDetalle !== "Entregado" && !esCancelado && (
                                <button
                                  type="button"
                                  className="btn-danger"
                                  title="Cancelar plato"
                                  onClick={() => solicitarCancelarPlato(p, d)}
                                >
                                  ✕
                                </button>
                              )}
                            </div>
                          </li>
                        );
                      })}
                    </ul>

                    <div className="pedido-acciones">
                      {p.estado === "Entregado" && (
                        <button
                          type="button"
                          className="btn-success"
                          onClick={() => abrirFactura(p)}
                        >
                          Cobrar / Ver Factura
                        </button>
                      )}
                      {!p.detalles.some((d) => d.estado === "Entregado") && (
                        <button
                          type="button"
                          className="btn-danger"
                          onClick={() => solicitarCancelarPedido(p)}
                        >
                          Cancelar Pedido
                        </button>
                      )}
                    </div>

                  </article>
                ))
              )}
            </div>
          </section>
        )}
        {vista === "cocina" && (
          <CocinaKds
            pedidosActivos={pedidosActivos}
            onMarcarPlatoListo={cambiarEstadoDetalle}
            sonidoActivo={sonidoCocina}
            onToggleSonido={() => setSonidoCocina((prev) => !prev)}
          />
        )}
        {vista === "menu" && (
          <section aria-labelledby="titulo-menu">
            <h1 id="titulo-menu">Disponibilidad del Menú</h1>
            <p className="muted">
              Desactiva los platos agotados para bloquearlos en tiempo real a los meseros.
            </p>
            <div className="grid">
              {platos.map((plato) => (
                <article key={plato.id} className="card detalle-item-row">
                  <div>
                    <strong>{plato.nombre}</strong>
                    <div className="muted">
                      ${(plato.precio ?? plato.precioBase ?? plato.precioVenta ?? 0).toLocaleString()}
                    </div>
                  </div>
                  <button
                    type="button"
                    className={plato.disponible ? "btn-success" : "btn-danger"}
                    onClick={() => cambiarDisponibilidadPlato(plato.id, !plato.disponible)}
                  >
                    {plato.disponible ? "Disponible" : "Agotado"}
                  </button>
                </article>
              ))}
            </div>
          </section>
        )}

        {/* MODAL: FACTURA / COMPROBANTE DE PAGO */}
        {pedidoFacturando && (
          <div
            className="modal-overlay"
            role="dialog"
            aria-modal="true"
            aria-labelledby="factura-titulo"
          >
            <form
              className="card modal-card factura-modal"
              onSubmit={(e) => {
                e.preventDefault();
                confirmarPagoFactura();
              }}
            >
              <div className="factura-encabezado">
                <h2 id="factura-titulo" style={{ marginBottom: "0.25rem" }}>
                  Factura de Venta #{pedidoFacturando.id}
                </h2>
                <small className="muted">
                  Fecha: {new Date(pedidoFacturando.horaCreacion).toLocaleString()}
                </small>
              </div> 

              <div className="factura-datos">
                <div>
                  <strong>Tipo:</strong>{" "}
                  {pedidoFacturando.esParaLlevar ? "Para llevar" : pedidoFacturando.mesa}
                </div>
                {pedidoFacturando.esParaLlevar && (
                  <div>
                    <strong>Cliente:</strong> {pedidoFacturando.nombreCliente || "Cliente general"}
                  </div>
                )}
                <div>
                  <strong>Atendido por:</strong> {pedidoFacturando.meseroActual}
                </div>
              </div>

              <table className="factura-tabla">
                <thead>
                  <tr>
                    <th scope="col">Cant.</th>
                    <th scope="col">Descripción</th>
                    <th scope="col" className="num">Subtotal</th>
                  </tr>
                </thead>
                <tbody>

                  {pedidoFacturando.detalles.filter((d) => d.estado !== "Cancelado")
                  .map((d) => (
                    <tr key={d.id}>
                      <td>{d.cantidad}</td>
                      <td>
                        <div>{d.plato}</div>
                        {d.componentesExcluidos.length > 0 && (
                          <div className="sin-tag">Sin: {d.componentesExcluidos.join(", ")}</div>
                        )}
                        {d.observaciones && <div className="muted">Nota: {d.observaciones}</div>}
                      </td>
                      <td className="num">
                        ${(d.subtotal || d.precioUnitario * d.cantidad).toLocaleString()}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>

              <div className="factura-total">
                <span>Total a pagar:</span>
                <strong>${pedidoFacturando.total.toLocaleString()}</strong>
              </div>

              <fieldset className="no-print">
                <legend>Método de pago</legend>
                <div className="pago-opciones">
                  {["Efectivo", "Transferencia", "Tarjeta"].map((metodo) => (
                    <label key={metodo} className="checkbox-row">
                      <input
                        type="radio"
                        name="metodoPago"
                        value={metodo}
                        checked={metodoPago === metodo}
                        onChange={(e) => setMetodoPago(e.target.value)}
                      />
                      {metodo}
                    </label>
                  ))}
                </div>
              </fieldset>

              <div className="modal-actions no-print">
                <button
                  type="button"
                  className="btn-outline"
                  onClick={() => setPedidoFacturando(null)}
                >
                  Cancelar
                </button>
                <button
                  type="button"
                  className="btn-outline"
                  onClick={() => window.print()}
                >
                  Imprimir
                </button>
                <button type="submit" className="btn-success" autoFocus>
                  Confirmar Pago
                </button>
              </div>
            </form>
          </div>
        )}

        {/* VISTA: RELEVO DE TURNO */}
        {vista === "relevo" && (
          <form className="card relevo-card" onSubmit={handleRelevo}>
            <h2>Relevo de Turno</h2>
            <p className="muted">
              Cierra el turno actual y transfiere automáticamente las mesas activas al mesero entrante.
            </p>
            <div className="field-group">
              <label htmlFor="pin-saliente">PIN mesero saliente</label>
              <input
                id="pin-saliente"
                type="password"
                inputMode="numeric"
                value={pinSaliente}
                onChange={(e) => setPinSaliente(e.target.value)}
                required
              />
            </div>
            <div className="field-group">
              <label htmlFor="pin-entrante">PIN mesero entrante</label>
              <input
                id="pin-entrante"
                type="password"
                inputMode="numeric"
                value={pinEntrante}
                onChange={(e) => setPinEntrante(e.target.value)}
                required
              />
            </div>
            <div className="field-group">
              <label htmlFor="obs-cierre">Observaciones de cierre (opcional)</label>
              <input
                id="obs-cierre"
                type="text"
                value={obsCierre}
                onChange={(e) => setObsCierre(e.target.value)}
              />
            </div>
            <button type="submit" className="btn-primary">
              Ejecutar Relevo
            </button>
          </form>
        )}
      </main>
      {confirmacion && (
        <div className="modal-backdrop" role="dialog" aria-modal="true">
          <div className="modal-card">
            <h2 style={{ marginTop: 0 }}>{confirmacion.titulo}</h2>
            <p className="muted">{confirmacion.mensaje}</p>
            <div className="modal-acciones">
              <button
                type="button"
                className="btn-outline"
                onClick={() => setConfirmacion(null)}
              >
                Volver
              </button>
              <button
                type="button"
                className="btn-danger"
                onClick={confirmacion.onConfirmar}
              >
                Sí, cancelar
              </button>
            </div>
          </div>
        </div>
      )}
    </div>    
  );
}