import { useCallback, useId, useState } from "react";
import { ApiError } from "../../api/errors";
import { listarAsignacionesDeEstudiante } from "../../api/asignaciones";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { LoadingIndicator } from "../components/LoadingIndicator";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { formatearFechaHora } from "../format";
import { useSesionActual } from "../useSesionActual";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";

const PAGE_SIZE = 20;

function Asignaciones({ estudianteId }: { estudianteId: string }) {
  const [page, setPage] = useState(1);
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
        <div className="card">
          <table className="table">
            <thead>
              <tr>
                <th scope="col">Periodo académico</th>
                <th scope="col">Asignado</th>
                <th scope="col">Fin</th>
                <th scope="col">Estado</th>
              </tr>
            </thead>
            <tbody>
              {pagina.items.map((a) => (
                <tr key={`${a.horarioId}-${a.fechaAsignacion}`}>
                  <td>{a.periodoAcademico}</td>
                  <td>{formatearFechaHora(a.fechaAsignacion)}</td>
                  <td>{a.fechaFinAsignacion ? formatearFechaHora(a.fechaFinAsignacion) : "—"}</td>
                  <td>{a.vigente ? "Vigente" : "Cerrada"}</td>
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
      )}
    </QueryContent>
  );
}

/** Horarios asignados al estudiante de la sesión, con su vigencia. */
export function MisHorariosPage() {
  const headingId = useId();
  const sesion = useSesionActual();

  return (
    <section className="module" aria-labelledby={headingId}>
      <header className="page-header">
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
