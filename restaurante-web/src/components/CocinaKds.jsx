import { useEffect, useState } from "react";

export default function CocinaKds({
  pedidosActivos,
  onMarcarPlatoListo,
  sonidoActivo,
  onToggleSonido,
}) {
  const [ahora, setAhora] = useState(Date.now());

  // Actualiza los minutos transcurridos cada 30 segundos
  useEffect(() => {
    const intervalo = setInterval(() => setAhora(Date.now()), 30000);
    return () => clearInterval(intervalo);
  }, []);

  // Solo pedidos que aún tienen al menos un plato EnPreparacion (orden FIFO)
  const pedidosCocina = pedidosActivos
    .filter((p) =>
      p.detalles.some((d) => (d.estado || "EnPreparacion") === "EnPreparacion")
    )
    .sort((a, b) => new Date(a.horaCreacion) - new Date(b.horaCreacion));

  const calcularMinutos = (fechaIso) => {
    const diffMs = ahora - new Date(fechaIso).getTime();
    return Math.max(0, Math.floor(diffMs / 60000));
  };

  return (
    <section aria-labelledby="titulo-kds">
      <div className="kds-header">
        <div>
          <h1 id="titulo-kds" style={{ marginBottom: "0.2rem" }}>
            Pantalla de Cocina (KDS)
          </h1>
          <p className="muted" style={{ margin: 0 }}>
            Pedidos pendientes en orden de llegada: {pedidosCocina.length}
          </p>
        </div>

        <button
          type="button"
          className={sonidoActivo ? "btn-primary" : "btn-outline"}
          aria-pressed={sonidoActivo}
          onClick={onToggleSonido}
        >
          {sonidoActivo ? "Alerta sonora: Activada" : "Alerta sonora: Silenciada"}
        </button>
      </div>

      {pedidosCocina.length === 0 ? (
        <div className="card">
          <p className="muted" style={{ margin: 0 }}>
            No hay comandas pendientes en cocina.
          </p>
        </div>
      ) : (
        <div className="kds-grid">
          {pedidosCocina.map((p) => {
            const minutos = calcularMinutos(p.horaCreacion);
            const esUrgente = minutos >= 15;

            return (
              <article
                key={p.id}
                className={`card kds-card ${esUrgente ? "kds-urgente" : ""}`}
                aria-label={`Comanda número ${p.id}, lleva ${minutos} minutos`}
              >
                <div className="pedido-header">
                  <strong className="kds-titulo-comanda">
                    #{p.id} —{" "}
                    {p.esParaLlevar
                      ? `Para llevar${p.nombreCliente ? ` (${p.nombreCliente})` : ""}`
                      : p.mesa}
                  </strong>
                  <span className={`badge ${esUrgente ? "urgente" : "enpreparacion"}`}>
                    {minutos} min
                  </span>
                </div>

                <small className="muted">
                  Mesero: {p.meseroActual} | Ingreso:{" "}
                  {new Date(p.horaCreacion).toLocaleTimeString([], {
                    hour: "2-digit",
                    minute: "2-digit",
                  })}
                </small>

                <ul className="kds-detalles">
                  {p.detalles
                    .filter((d) => (d.estado || "EnPreparacion") === "EnPreparacion")
                    .map((d) => (
                      <li key={d.id} className="kds-plato-item detalle-item-row">
                        <div>
                          <div className="kds-plato-nombre">
                            {d.cantidad}x {d.plato}
                          </div>
                          {d.componentesExcluidos.length > 0 && (
                            <div className="sin-tag">
                              SIN: {d.componentesExcluidos.join(", ")}
                            </div>
                          )}
                          {d.observaciones && (
                            <div className="kds-nota">Nota: {d.observaciones}</div>
                          )}
                        </div>
                        <button
                          type="button"
                          className="btn-success"
                          onClick={() => onMarcarPlatoListo(d.id, "Listo")}
                        >
                          Listo
                        </button>
                      </li>
                    ))}
                </ul>
              </article>
            );
          })}
        </div>
      )}
    </section>
  );
}