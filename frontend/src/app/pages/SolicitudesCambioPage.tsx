import { useCallback, useState } from "react";
import { ClipboardList, Eye, Plus } from "lucide-react";
import { Link } from "react-router-dom";
import {
  ESTADOS_SOLICITUD_CAMBIO,
  listarMisSolicitudes,
  obtenerSolicitudCambio,
  type EstadoSolicitudCambio,
  type SolicitudCambioResponse,
} from "../../api/solicitudesCambio";
import { useApiQuery } from "../../api/useApiQuery";
import { obtenerMiHorario } from "../../api/asignaciones";
import { ErrorMessage } from "../components/ErrorMessage";
import { GestionSolicitudCambio } from "../components/GestionSolicitudCambio";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { useSesionActual } from "../useSesionActual";
import "./SolicitudesCambioPage.css";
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

function DetalleSolicitud({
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
  const cargarHorario = useCallback(
    (signal: AbortSignal) => obtenerMiHorario(solicitud.horarioOriginalId, signal),
    [solicitud.horarioOriginalId],
  );
  const horario = useApiQuery(cargarHorario);
  return (
    <section className="solicitud-detalle" aria-label="Detalle de la solicitud">
      <div className="solicitud-detalle__heading">
        <div>
          <p>DETALLE DE SOLICITUD</p>
          <h3>Seguimiento y resultado</h3>
        </div>
        <EstadoSolicitud estado={solicitud.estado} />
      </div>
      <dl className="solicitud-detalle__grid">
        <div>
          <dt>Fecha de solicitud</dt>
          <dd>{fechaLegible(solicitud.fechaSolicitud)}</dd>
        </div>
        <div>
          <dt>Período académico</dt>
          <dd>{solicitud.periodoAcademico}</dd>
        </div>
        <div>
          <dt>Programa</dt>
          <dd>
            {horario.status === "success" ? horario.data.programaNombre : solicitud.programaId}
          </dd>
        </div>
        <div>
          <dt>Horario original</dt>
          <dd>{solicitud.horarioOriginalId}</dd>
        </div>
        <div>
          <dt>Coordinador de apoyo</dt>
          <dd>{solicitud.coordinadorApoyo?.nombre ?? "No seleccionado"}</dd>
        </div>
        <div>
          <dt>Fecha de resolución</dt>
          <dd>
            {solicitud.fechaResolucion
              ? fechaLegible(solicitud.fechaResolucion)
              : "Pendiente de resolución"}
          </dd>
        </div>
        {solicitud.horarioNuevoId && (
          <div>
            <dt>Horario asignado</dt>
            <dd>{solicitud.horarioNuevoId}</dd>
          </div>
        )}
      </dl>
      <div className="solicitud-detalle__texto">
        <h4>Motivo presentado</h4>
        <p>{solicitud.motivo}</p>
      </div>
      {solicitud.resultado && (
        <div className="solicitud-detalle__resultado">
          <h4>Respuesta del coordinador</h4>
          <p>{solicitud.resultado}</p>
        </div>
      )}
      {!solicitud.resultado &&
        (solicitud.estado === "pendiente" || solicitud.estado === "enRevision") && (
          <p className="solicitud-detalle__pendiente">
            Tu solicitud todavía no tiene una resolución. Puedes consultar aquí las actualizaciones.
          </p>
        )}
      <GestionSolicitudCambio solicitud={solicitud} modo="estudiante" onUpdated={onUpdated} />
    </section>
  );
}

export function SolicitudesCambioPage() {
  const sesion = useSesionActual();
  const [estado, setEstado] = useState<EstadoSolicitudCambio | "">("");
  const [page, setPage] = useState(1);
  const [solicitudSeleccionada, setSolicitudSeleccionada] = useState<string | null>(null);
  const [versionDetalle, setVersionDetalle] = useState(0);

  const esEstudiante = sesion.status === "success" && sesion.data.rol === "estudiante";
  const cargar = useCallback(
    (signal: AbortSignal) =>
      esEstudiante
        ? listarMisSolicitudes({ ...(estado ? { estado } : {}), page, pageSize: PAGE_SIZE }, signal)
        : Promise.resolve({ items: [], page, pageSize: PAGE_SIZE, totalItems: 0 }),
    [esEstudiante, estado, page],
  );
  const solicitudes = useApiQuery(cargar);

  if (sesion.status === "loading")
    return <p className="solicitudes-cargando">Comprobando sesión…</p>;
  if (sesion.status === "error")
    return (
      <section className="module">
        <ErrorMessage error={sesion.error} />
      </section>
    );
  if (sesion.data.rol !== "estudiante") {
    return (
      <section className="module">
        <div className="solicitudes-denegado" role="alert">
          <h1>Acceso no disponible</h1>
          <p>Esta pantalla está disponible únicamente para estudiantes.</p>
        </div>
      </section>
    );
  }

  return (
    <section
      className="module solicitudes-page estudiante-redesign"
      aria-labelledby="solicitudes-titulo"
    >
      <header className="page-header">
        <span className="estudiante-header-icon" aria-hidden="true">
          <ClipboardList size={24} />
        </span>
        <div>
          <p className="solicitudes-eyebrow">GESTIÓN ACADÉMICA</p>
          <h1 id="solicitudes-titulo">Mis solicitudes de cambio</h1>
          <p>Consulta el estado de tus solicitudes y revisa las respuestas de los coordinadores.</p>
        </div>
        <Link className="btn btn-primary" to="/solicitudes-cambio/nueva">
          <Plus size={18} aria-hidden="true" /> Nueva solicitud
        </Link>
      </header>

      <section className="solicitudes-listado">
        <div className="solicitudes-listado__heading">
          <div>
            <h2>Historial de solicitudes</h2>
            <p>Las más recientes aparecen primero.</p>
          </div>
          <label className="solicitudes-filtro">
            Filtrar por estado
            <select
              value={estado}
              onChange={(event) => {
                setEstado(event.target.value as EstadoSolicitudCambio | "");
                setPage(1);
                setSolicitudSeleccionada(null);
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
          loadingLabel="Cargando tus solicitudes…"
          emptyMessage={
            estado
              ? "No tienes solicitudes con ese estado."
              : "Todavía no has presentado solicitudes de cambio de horario."
          }
        >
          {(pagina) => (
            <>
              <div className="solicitudes-tabla-scroll">
                <table className="solicitudes-tabla">
                  <thead>
                    <tr>
                      <th>Fecha</th>
                      <th>Período</th>
                      <th>Motivo</th>
                      <th>Estado</th>
                      <th>Seguimiento</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagina.items.map((solicitud) => (
                      <tr
                        key={solicitud.id}
                        className={
                          solicitudSeleccionada === solicitud.id
                            ? "solicitudes-fila--activa"
                            : undefined
                        }
                      >
                        <td>{fechaLegible(solicitud.fechaSolicitud)}</td>
                        <td>{solicitud.periodoAcademico}</td>
                        <td className="solicitudes-motivo">{solicitud.motivo}</td>
                        <td>
                          <EstadoSolicitud estado={solicitud.estado} />
                        </td>
                        <td>
                          <button
                            type="button"
                            className="btn-icon table-action"
                            title={
                              solicitudSeleccionada === solicitud.id
                                ? "Cerrar detalle"
                                : "Ver detalle →"
                            }
                            aria-label={
                              solicitudSeleccionada === solicitud.id
                                ? "Cerrar detalle"
                                : "Ver detalle →"
                            }
                            aria-expanded={solicitudSeleccionada === solicitud.id}
                            onClick={() =>
                              setSolicitudSeleccionada((actual) =>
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
              {solicitudSeleccionada &&
                pagina.items.some((item) => item.id === solicitudSeleccionada) && (
                  <DetalleSolicitud
                    key={versionDetalle}
                    solicitudId={solicitudSeleccionada}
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
                  setSolicitudSeleccionada(null);
                }}
                label="Paginación de mis solicitudes"
              />
            </>
          )}
        </QueryContent>
      </section>
    </section>
  );
}
