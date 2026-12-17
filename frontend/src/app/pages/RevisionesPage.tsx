import { useCallback, useId, useState } from "react";
import { ClipboardCheck, Eye, Settings } from "lucide-react";
import { Link } from "react-router-dom";
import { CATALOGOS_VACIOS, cargarCatalogos, nombreDe } from "../../api/catalogos";
import { listarRevisiones, type DecisionRevision } from "../../api/revisiones";
import { listarHorarios } from "../../api/horarios";
import type { Catalogos } from "../../api/catalogos";
import { useApiQuery } from "../../api/useApiQuery";
import { ErrorMessage } from "../components/ErrorMessage";
import { Pagination } from "../components/Pagination";
import { QueryContent } from "../components/QueryContent";
import { formatearFechaHora } from "../format";
import { useSesionActual } from "../useSesionActual";
import "./BloquesHorarios.css";
import "./ProgramasPage.css";
import "./CoordinacionRedesign.css";

const PAGE_SIZE = 20;

const DECISION_LABEL: Record<DecisionRevision, string> = {
  aprobado: "Aprobado",
  solicitarNuevaGeneracion: "Nueva generación",
};

/**
 * Bandeja de revisiones. El coordinador ve el trabajo pendiente de regenerar y el
 * jefe consulta sus revisiones. La API limita cada listado al alcance del usuario.
 */
export function RevisionesPage() {
  const headingId = useId();
  const sesion = useSesionActual();
  const esCoordinador = sesion.status === "success" && sesion.data.rol === "coordinador";

  const [filtroPendientes, setFiltroPendientes] = useState<boolean | null>(null);
  const soloPendientes =
    filtroPendientes ?? (sesion.status !== "success" || sesion.data.rol === "coordinador");
  const [page, setPage] = useState(1);

  const catalogosQuery = useApiQuery(cargarCatalogos);
  const catalogos = catalogosQuery.status === "success" ? catalogosQuery.data : CATALOGOS_VACIOS;

  const load = useCallback(
    (signal: AbortSignal) =>
      listarRevisiones(
        { pendienteRegeneracion: soloPendientes || undefined },
        { page, pageSize: PAGE_SIZE },
        signal,
      ),
    [soloPendientes, page],
  );
  const revisiones = useApiQuery(load);

  return (
    <section className="module coord-page" aria-labelledby={headingId}>
      <header className="page-header">
        <div className="coord-header-content">
          <span className="coord-header-icon">
            <ClipboardCheck aria-hidden="true" />
          </span>
          <div>
            <span className="coord-eyebrow">Planificación académica</span>
            <h1 id={headingId}>Revisiones</h1>
            <p>Revisiones de horarios y regeneraciones pendientes.</p>
          </div>
        </div>
      </header>

      {catalogosQuery.status === "error" && (
        <ErrorMessage error={catalogosQuery.error} onRetry={catalogosQuery.reload} />
      )}

      {sesion.status === "success" && sesion.data.rol === "jefeDepartamento" && (
        <PendientesRevision catalogos={catalogos} />
      )}
      <section className="coord-filter-panel" aria-label="Historial de revisiones">
        <div className="coord-panel-heading">
          <ClipboardCheck size={20} aria-hidden="true" />
          <div>
            <h2>Historial de revisiones</h2>
            <p>Consulta las decisiones y el seguimiento de sustituciones.</p>
          </div>
        </div>
        <label>
          <input
            type="checkbox"
            checked={soloPendientes}
            onChange={(e) => {
              setFiltroPendientes(e.target.checked);
              setPage(1);
            }}
          />{" "}
          Solo pendientes de regenerar
        </label>

        <QueryContent
          query={revisiones}
          onRetry={revisiones.reload}
          loadingLabel="Cargando revisiones…"
          emptyMessage={
            soloPendientes ? "No hay horarios pendientes de regenerar." : "No hay revisiones."
          }
        >
          {(pagina) => (
            <div className="card coord-table-card">
              <div
                className="coord-table-scroll"
                tabIndex={0}
                role="region"
                aria-label="Listado de revisiones"
              >
                <table className="table">
                  <thead>
                    <tr>
                      <th scope="col">Programa</th>
                      <th scope="col">Fecha</th>
                      <th scope="col">Decisión</th>
                      <th scope="col">Estado del horario</th>
                      <th scope="col">
                        <span className="visually-hidden">Acciones</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagina.items.map((revision) => {
                      const pendiente =
                        revision.decision === "solicitarNuevaGeneracion" &&
                        !revision.horarioSustitutoId;
                      return (
                        <tr key={revision.id}>
                          <td>{nombreDe(catalogos.programas, revision.programaId)}</td>
                          <td>{formatearFechaHora(revision.fechaRevision)}</td>
                          <td>{DECISION_LABEL[revision.decision]}</td>
                          <td>
                            <span className="badge">{revision.estadoHorario}</span>
                          </td>
                          <td className="cell-actions">
                            <Link
                              className="btn-icon table-action"
                              title="Ver horario"
                              aria-label="Ver horario"
                              to={`/horarios/${revision.horarioId}`}
                            >
                              <Eye aria-hidden="true" />
                            </Link>
                            {revision.horarioSustitutoId && (
                              <Link
                                className="btn-icon table-action"
                                title="Ver sustituto"
                                aria-label="Ver sustituto"
                                to={`/horarios/${revision.horarioSustitutoId}`}
                              >
                                <Eye aria-hidden="true" />
                              </Link>
                            )}
                            {esCoordinador && pendiente && (
                              <Link
                                className="btn-icon table-action"
                                title="Generar sustituto"
                                aria-label="Generar sustituto"
                                to={`/revisiones/${revision.id}/regenerar`}
                              >
                                <Settings aria-hidden="true" />
                              </Link>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              <Pagination
                label="Paginación de revisiones"
                page={pagina.page}
                pageSize={pagina.pageSize}
                totalItems={pagina.totalItems}
                onPageChange={setPage}
              />
            </div>
          )}
        </QueryContent>
      </section>
    </section>
  );
}

function PendientesRevision({ catalogos }: { catalogos: Catalogos }) {
  const [page, setPage] = useState(1);
  const cargar = useCallback(
    (signal: AbortSignal) =>
      listarHorarios({ estado: "enRevision" }, { page, pageSize: PAGE_SIZE }, signal),
    [page],
  );
  const horarios = useApiQuery(cargar);
  return (
    <section className="coord-filter-panel" aria-labelledby="pendientes-revision-titulo">
      <div className="coord-panel-heading">
        <ClipboardCheck size={20} aria-hidden="true" />
        <div>
          <h2 id="pendientes-revision-titulo">Pendientes de revisión</h2>
          <p>Horarios validados que esperan la decisión de jefatura.</p>
        </div>
      </div>
      <QueryContent
        query={horarios}
        onRetry={horarios.reload}
        loadingLabel="Cargando horarios pendientes de revisión…"
        emptyMessage="No hay horarios pendientes de revisión."
      >
        {(pagina) => (
          <div className="card coord-table-card">
            <div
              className="coord-table-scroll"
              tabIndex={0}
              role="region"
              aria-label="Horarios pendientes de revisión"
            >
              <table className="table">
                <thead>
                  <tr>
                    <th scope="col">Programa</th>
                    <th scope="col">Periodo</th>
                    <th scope="col">Coordinador</th>
                    <th scope="col">
                      <span className="visually-hidden">Acciones</span>
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {pagina.items.map((horario) => (
                    <tr key={horario.id}>
                      <td>{nombreDe(catalogos.programas, horario.programaId)}</td>
                      <td>{horario.periodoAcademico}</td>
                      <td>{nombreDe(catalogos.coordinadores, horario.coordinadorId)}</td>
                      <td className="cell-actions">
                        <Link
                          className="btn-icon table-action"
                          to={`/horarios/${horario.id}`}
                          aria-label={`Revisar horario ${horario.periodoAcademico} de ${nombreDe(catalogos.programas, horario.programaId)}`}
                          title="Revisar horario"
                        >
                          <Eye aria-hidden="true" />
                        </Link>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pagination
              label="Paginación de horarios pendientes"
              page={pagina.page}
              pageSize={pagina.pageSize}
              totalItems={pagina.totalItems}
              onPageChange={setPage}
            />
          </div>
        )}
      </QueryContent>
    </section>
  );
}
