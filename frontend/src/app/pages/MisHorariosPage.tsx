import { useCallback, useId, useState } from "react";
import { CalendarDays, Eye } from "lucide-react";
import { ApiError } from "../../api/errors";
import { listarAsignacionesDeEstudiante, obtenerMiHorario } from "../../api/asignaciones";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { formatearFechaHora } from "../format";
import { useSesionActual } from "../useSesionActual";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./EstudianteRedesign.css";

const PAGE_SIZE = 20;

function Asignaciones({ estudianteId }: { estudianteId: string }) {
  const [page, setPage] = useState(1);
  const [horarioId, setHorarioId] = useState<string | null>(null);
  const cargar = useCallback(
    (signal: AbortSignal) =>
      listarAsignacionesDeEstudiante(estudianteId, {}, { page, pageSize: PAGE_SIZE }, signal),
    [estudianteId, page],
  );
  const asignaciones = useApiQuery(cargar);

  return (
    <QueryContent
      query={asignaciones}
      onRetry={asignaciones.reload}
      loadingLabel="Cargando tus horarios…"
      emptyMessage="Todavía no tienes horarios asignados."
    >
      {(pagina) => (
        <div className="module-panel">
          <p className="table-scroll-hint">Desliza la tabla para ver todas las columnas.</p>
          <div className="card">
            <div className="estudiante-panel-heading">
              <h2>Horarios asignados</h2>
              <p>Consulta tus asignaciones vigentes y anteriores.</p>
            </div>
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Programa</th>
                  <th scope="col">Periodo académico</th>
                  <th scope="col">Asignado</th>
                  <th scope="col">Fin</th>
                  <th scope="col">Estado</th>
                  <th scope="col">Detalle</th>
                </tr>
              </thead>
              <tbody>
                {pagina.items.map((a) => (
                  <tr key={`${a.horarioId}-${a.fechaAsignacion}`}>
                    <td>{a.programaNombre ?? a.programaId}</td>
                    <td>{a.periodoAcademico}</td>
                    <td>{formatearFechaHora(a.fechaAsignacion)}</td>
                    <td>{a.fechaFinAsignacion ? formatearFechaHora(a.fechaFinAsignacion) : "—"}</td>
                    <td>{a.vigente ? "Vigente" : "Cerrada"}</td>
                    <td>
                      <button
                        type="button"
                        className="btn-icon table-action"
                        title="Ver horario"
                        aria-label="Ver horario"
                        aria-pressed={horarioId === a.horarioId}
                        onClick={() => setHorarioId(a.horarioId)}
                      >
                        <Eye aria-hidden="true" />
                      </button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            <Pagination
              label="Paginación de mis horarios"
              page={pagina.page}
              pageSize={pagina.pageSize}
              totalItems={pagina.totalItems}
              onPageChange={setPage}
            />
          </div>
          {horarioId && <Detalle horarioId={horarioId} />}
        </div>
      )}
    </QueryContent>
  );
}

function Detalle({ horarioId }: { horarioId: string }) {
  const cargar = useCallback(
    (signal: AbortSignal) => obtenerMiHorario(horarioId, signal),
    [horarioId],
  );
  const horario = useApiQuery(cargar);
  return (
    <QueryContent query={horario} onRetry={horario.reload} loadingLabel="Cargando horario…">
      {(detalle) => (
        <section className="module-panel" aria-label="Detalle de mi horario">
          <h2>
            {detalle.programaNombre} · {detalle.periodoAcademico}
          </h2>
          {detalle.clases.length === 0 ? (
            <p>No hay clases programadas.</p>
          ) : (
            <div className="card">
              <table className="table">
                <thead>
                  <tr>
                    <th>Asignatura</th>
                    <th>Bloque</th>
                    <th>Fecha</th>
                    <th>Hora</th>
                    <th>Aula</th>
                  </tr>
                </thead>
                <tbody>
                  {detalle.clases.map((clase, indice) => (
                    <tr key={`${clase.fecha}-${indice}`}>
                      <td>{clase.asignatura}</td>
                      <td>{clase.bloque}</td>
                      <td>{clase.fecha}</td>
                      <td>
                        {clase.horaInicio && clase.horaFin
                          ? `${clase.horaInicio}–${clase.horaFin}`
                          : "—"}
                      </td>
                      <td>
                        {clase.aulaId
                          ? [clase.edificio, clase.aulaId].filter(Boolean).join(" · ")
                          : "—"}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}
    </QueryContent>
  );
}

/** Horarios asignados al estudiante de la sesión, con su vigencia. */
export function MisHorariosPage() {
  const headingId = useId();
  const sesion = useSesionActual();

  return (
    <section className="module estudiante-redesign" aria-labelledby={headingId}>
      <header className="page-header">
        <span className="estudiante-header-icon" aria-hidden="true">
          <CalendarDays size={24} />
        </span>
        <div>
          <h1 id={headingId}>Mis horarios</h1>
          <p>Horarios que tus coordinadores te han asignado.</p>
        </div>
      </header>

      {sesion.status === "loading" && <LoadingIndicator label="Comprobando permisos…" />}
      {sesion.status === "error" && <ErrorMessage error={sesion.error} onRetry={sesion.reload} />}
      {sesion.status === "success" && sesion.data.rol !== "estudiante" && (
        <ErrorMessage error={new ApiError(403)} />
      )}
      {sesion.status === "success" && sesion.data.rol === "estudiante" && sesion.data.personaId && (
        <Asignaciones estudianteId={sesion.data.personaId} />
      )}
    </section>
  );
}
