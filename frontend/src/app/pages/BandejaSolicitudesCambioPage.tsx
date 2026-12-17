import { useCallback, useState } from "react";
import { ClipboardList, Clock3, Eye, Search } from "lucide-react";
import {
  ESTADOS_SOLICITUD_CAMBIO,
  listarBandejaSolicitudes,
  obtenerSolicitudCambio,
  type EstadoSolicitudCambio,
  type SolicitudCambioResponse,
} from "../../api/solicitudesCambio";
import { useApiQuery } from "../../api/useApiQuery";
import { obtenerPrograma } from "../../api/program";
import { ErrorMessage } from "../components/ErrorMessage";
import { GestionSolicitudCambio } from "../components/GestionSolicitudCambio";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { useSesionActual } from "../useSesionActual";
import "./BandejaSolicitudesCambioPage.css";
import "./EstudianteRedesign.css";

const PAGE_SIZE = 10;

const ETIQUETAS_ESTADO: Record<EstadoSolicitudCambio, string> = {
  pendiente: "Pendiente",
  enRevision: "En revisión",
  aprobada: "Aprobada",
  rechazada: "Rechazada",
  cancelada: "Cancelada",
};

function fechaLegible(valor: string): string {
  return new Intl.DateTimeFormat("es", {
    dateStyle: "medium",
    timeStyle: "short",
  }).format(new Date(valor));
}

function EstadoSolicitud({ estado }: { estado: EstadoSolicitudCambio }) {
  return (
    <span className={`solicitud-estado-badge solicitud-estado-badge--${estado}`}>
      {ETIQUETAS_ESTADO[estado]}
    </span>
  );
}

function DetalleBandeja({
  solicitudId,
  onUpdated,
}: {
  solicitudId: string;
  onUpdated: () => void;
}) {
  const cargar = useCallback(
    (signal: AbortSignal) => obtenerSolicitudCambio(solicitudId, signal),
    [solicitudId],
  );
  const detalle = useApiQuery(cargar);

  return (
    <QueryContent
      query={detalle}
      onRetry={detalle.reload}
      loadingLabel="Cargando detalle de la solicitud…"
    >
      {(solicitud) => <DetalleContenido solicitud={solicitud} onUpdated={onUpdated} />}
    </QueryContent>
  );
}

function DetalleContenido({
  solicitud,
  onUpdated,
}: {
  solicitud: SolicitudCambioResponse;
  onUpdated: () => void;
}) {
  const cargarPrograma = useCallback(
    (signal: AbortSignal) => obtenerPrograma(solicitud.programaId, signal),
    [solicitud.programaId],
  );
  const programa = useApiQuery(cargarPrograma);
  return (
    <section className="bandeja-detalle" aria-label="Detalle de la solicitud">
      <div className="bandeja-detalle__heading">
        <div>
          <p>EXPEDIENTE DE SOLICITUD</p>
          <h3>Información para revisión</h3>
        </div>
        <EstadoSolicitud estado={solicitud.estado} />
      </div>
      <dl className="bandeja-detalle__grid">
        <div>
          <dt>Estudiante</dt>
          <dd>{solicitud.nombreEstudiante}</dd>
        </div>
        <div>
          <dt>Fecha de solicitud</dt>
          <dd>{fechaLegible(solicitud.fechaSolicitud)}</dd>
        </div>
        <div>
          <dt>Programa</dt>
          <dd>{programa.status === "success" ? programa.data.nombre : solicitud.programaId}</dd>
        </div>
        <div>
          <dt>Período académico</dt>
          <dd>{solicitud.periodoAcademico}</dd>
        </div>
        <div>
          <dt>Horario original</dt>
          <dd>{solicitud.horarioOriginalId}</dd>
        </div>
        <div>
          <dt>Coordinador de apoyo</dt>
          <dd>{solicitud.coordinadorApoyo?.nombre ?? "Sin coordinador adicional"}</dd>
        </div>
        {solicitud.fechaResolucion && (
          <div>
            <dt>Fecha de resolución</dt>
            <dd>{fechaLegible(solicitud.fechaResolucion)}</dd>
          </div>
        )}
      </dl>
      <div className="bandeja-detalle__motivo">
        <h4>Motivo presentado por el estudiante</h4>
        <p>{solicitud.motivo}</p>
      </div>
      {solicitud.resultado && (
        <div className="bandeja-detalle__resultado">
          <h4>Resultado registrado</h4>
          <p>{solicitud.resultado}</p>
        </div>
      )}
      <GestionSolicitudCambio solicitud={solicitud} modo="coordinador" onUpdated={onUpdated} />
    </section>
  );
}

export function BandejaSolicitudesCambioPage() {
  const sesion = useSesionActual();
  const esCoordinador = sesion.status === "success" && sesion.data.rol === "coordinador";
  const [estado, setEstado] = useState<EstadoSolicitudCambio | "">("");
  const [page, setPage] = useState(1);
  const [seleccionada, setSeleccionada] = useState<string | null>(null);
  const [versionDetalle, setVersionDetalle] = useState(0);

  const cargar = useCallback(
    (signal: AbortSignal) =>
      esCoordinador
        ? listarBandejaSolicitudes(
            { ...(estado ? { estado } : {}), page, pageSize: PAGE_SIZE },
            signal,
          )
        : Promise.resolve({ items: [], page, pageSize: PAGE_SIZE, totalItems: 0 }),
    [esCoordinador, estado, page],
  );
  const solicitudes = useApiQuery(cargar);

  if (sesion.status === "loading") return <p className="bandeja-cargando">Comprobando sesión…</p>;
  if (sesion.status === "error")
    return (
      <section className="module">
        <ErrorMessage error={sesion.error} />
      </section>
    );
  if (!esCoordinador) {
    return (
      <section className="module">
        <div className="bandeja-denegado" role="alert">
          <h1>Acceso no disponible</h1>
          <p>La bandeja de solicitudes está disponible únicamente para coordinadores.</p>
        </div>
      </section>
    );
  }

  return (
    <section className="module bandeja-page estudiante-redesign" aria-labelledby="bandeja-titulo">
      <header className="page-header">
        <span className="estudiante-header-icon" aria-hidden="true">
          <ClipboardList size={24} />
        </span>
        <div>
          <p className="bandeja-eyebrow">GESTIÓN ACADÉMICA · COORDINACIÓN</p>
          <h1 id="bandeja-titulo">Bandeja de solicitudes</h1>
          <p>
            Consulta las solicitudes de los estudiantes que puedes gestionar y revisa la información
            de cada caso.
          </p>
        </div>
      </header>

      <section className="bandeja-resumen" aria-label="Alcance de la bandeja">
        <div>
          <span className="bandeja-resumen__icon" aria-hidden="true">
            <Search size={20} />
          </span>
          <div>
            <strong>Casos bajo tu responsabilidad</strong>
            <p>
              Incluye solicitudes de tus estudiantes asignados y aquellas en las que figuras como
              coordinador de apoyo.
            </p>
          </div>
        </div>
        <div>
          <span className="bandeja-resumen__icon" aria-hidden="true">
            <Clock3 size={20} />
          </span>
          <div>
            <strong>Información actualizada</strong>
            <p>La API limita los resultados a los programas que atiendes actualmente.</p>
          </div>
        </div>
      </section>

      <section className="bandeja-listado" aria-label="Solicitudes recibidas">
        <div className="bandeja-listado__heading">
          <div>
            <h2>Solicitudes recibidas</h2>
            <p>Ordenadas desde la más reciente.</p>
          </div>
          <label className="bandeja-filtro">
            Filtrar por estado
            <select
              value={estado}
              onChange={(event) => {
                setEstado(event.target.value as EstadoSolicitudCambio | "");
                setPage(1);
                setSeleccionada(null);
              }}
            >
              <option value="">Todos los estados</option>
              {ESTADOS_SOLICITUD_CAMBIO.map((item) => (
                <option key={item} value={item}>
                  {ETIQUETAS_ESTADO[item]}
                </option>
              ))}
            </select>
          </label>
        </div>
        <QueryContent
          query={solicitudes}
          onRetry={solicitudes.reload}
          loadingLabel="Cargando la bandeja de solicitudes…"
          emptyMessage={
            estado
              ? "No hay solicitudes con ese estado en tu bandeja."
              : "No tienes solicitudes disponibles para gestionar en este momento."
          }
        >
          {(pagina) => (
            <>
              <div className="bandeja-tabla-scroll">
                <table className="bandeja-tabla">
                  <thead>
                    <tr>
                      <th>Fecha</th>
                      <th>Estudiante</th>
                      <th>Período</th>
                      <th>Motivo</th>
                      <th>Estado</th>
                      <th>Acción</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagina.items.map((solicitud) => (
                      <tr
                        key={solicitud.id}
                        className={
                          seleccionada === solicitud.id ? "bandeja-fila--activa" : undefined
                        }
                      >
                        <td>{fechaLegible(solicitud.fechaSolicitud)}</td>
                        <td>
                          <strong>{solicitud.nombreEstudiante}</strong>
                        </td>
                        <td>{solicitud.periodoAcademico}</td>
                        <td className="bandeja-motivo">{solicitud.motivo}</td>
                        <td>
                          <EstadoSolicitud estado={solicitud.estado} />
                        </td>
                        <td>
                          <button
                            type="button"
                            className="btn-icon table-action"
                            title={seleccionada === solicitud.id ? "Cerrar" : "Revisar →"}
                            aria-label={seleccionada === solicitud.id ? "Cerrar" : "Revisar →"}
                            aria-expanded={seleccionada === solicitud.id}
                            onClick={() =>
                              setSeleccionada((actual) =>
                                actual === solicitud.id ? null : solicitud.id,
                              )
                            }
                          >
                            <Eye aria-hidden="true" />
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {seleccionada && pagina.items.some((item) => item.id === seleccionada) && (
                <DetalleBandeja
                  key={versionDetalle}
                  solicitudId={seleccionada}
                  onUpdated={() => {
                    setVersionDetalle((actual) => actual + 1);
                    solicitudes.reload();
                  }}
                />
              )}
              <Pagination
                page={pagina.page}
                pageSize={pagina.pageSize}
                totalItems={pagina.totalItems}
                onPageChange={(nueva) => {
                  setPage(nueva);
                  setSeleccionada(null);
                }}
                label="Paginación de la bandeja de solicitudes"
              />
            </>
          )}
        </QueryContent>
      </section>
    </section>
  );
}
